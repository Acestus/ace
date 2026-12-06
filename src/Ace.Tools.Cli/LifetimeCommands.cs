using System.Text.Json;
using Microsoft.Playwright;

namespace Ace.Tools.Cli;

internal static class LifetimeCommands
{
    public static async Task<int> RunAsync(
        string[] args, TextWriter stdout, TextWriter stderr, CancellationToken cancellationToken)
    {
        if (args.Length == 0 || CommandHelpers.HasOption(args, "--help", "-h"))
        {
            PrintHelp(stdout);
            return 0;
        }

        try
        {
            return args[0] switch
            {
                "availability" => await AvailabilityAsync(args[1..], stdout, cancellationToken),
                "book" => await BookAsync(args[1..], stdout, cancellationToken),
                "workout" => await WorkoutAsync(args[1..], stdout, cancellationToken),
                _ => Unknown(args[0], stderr)
            };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            stderr.WriteLine("❌ Life Time request timed out. Try again after checking network access.");
            return 1;
        }
        catch (Exception ex) when (ex is ArgumentException or HttpRequestException or InvalidOperationException or TimeoutException
            or JsonException or PlaywrightException)
        {
            stderr.WriteLine($"❌ Life Time operation failed: {ex.Message}");
            stderr.WriteLine("   Try:");
            stderr.WriteLine("     • Availability: use an official location route such as tx/flower-mound and install Playwright Chromium.");
            stderr.WriteLine("     • Booking: configure Life Time credentials and API subscription key in .env.");
            stderr.WriteLine("     • Set LIFE_TIME_PLAYWRIGHT_HEADLESS=false if booking requires interactive MFA.");
            return 1;
        }
    }

    private static async Task<int> WorkoutAsync(
        string[] args, TextWriter stdout, CancellationToken cancellationToken)
    {
        var dateText = CommandHelpers.GetOptionValue(args, "--date");
        var date = string.IsNullOrWhiteSpace(dateText)
            ? DateOnly.FromDateTime(DateTime.Today)
            : DateOnly.TryParseExact(dateText, "yyyy-MM-dd", out var parsedDate)
                ? parsedDate
                : throw new InvalidOperationException("Pass --date as yyyy-MM-dd.");

        var outputPath = CommandHelpers.GetOptionValue(args, "--output")
            ?? Path.Combine(RepoPaths.FindRepoRoot(), "content", "references", "gtx-daily-workouts.md");
        outputPath = Path.GetFullPath(outputPath);

        var client = new LifetimeAndroidWorkoutClient();
        var workout = await client.GetWorkoutAsync(date, cancellationToken);
        var changed = LifetimeWorkoutMarkdown.Upsert(outputPath, workout);

        if (CommandHelpers.HasOption(args, "--json"))
        {
            stdout.WriteLine(JsonSerializer.Serialize(new { workout, updated = changed, outputPath },
                new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }

        stdout.WriteLine(changed
            ? $"Saved {workout.Title} for {workout.Date:yyyy-MM-dd} to {outputPath}."
            : $"{workout.Title} for {workout.Date:yyyy-MM-dd} is already up to date in {outputPath}.");
        return 0;
    }

    private static async Task<int> AvailabilityAsync(
        string[] args, TextWriter stdout, CancellationToken cancellationToken)
    {
        var club = CommandHelpers.GetRequiredOptionValue(args, "--club");
        var activity = CommandHelpers.GetRequiredOptionValue(args, "--activity");
        var dateText = CommandHelpers.GetRequiredOptionValue(args, "--date");
        if (!DateOnly.TryParse(dateText, out var date))
        {
            throw new InvalidOperationException("Pass --date as yyyy-MM-dd.");
        }

        var client = new LifetimeScheduleBrowserClient();
        var classes = await client.GetScheduleAsync(club, activity, date, cancellationToken);
        if (CommandHelpers.HasOption(args, "--json"))
        {
            stdout.WriteLine(JsonSerializer.Serialize(classes, new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }

        if (classes.Count == 0)
        {
            stdout.WriteLine($"No {activity} classes are scheduled for {date:yyyy-MM-dd}.");
            return 0;
        }

        foreach (var scheduledClass in classes)
        {
            stdout.WriteLine(
                $"{scheduledClass.Date:yyyy-MM-dd}  {scheduledClass.StartTime}  " +
                $"{scheduledClass.DurationMinutes} min  {scheduledClass.Name}");
        }

        return 0;
    }

    private static async Task<int> BookAsync(
        string[] args, TextWriter stdout, CancellationToken cancellationToken)
    {
        var club = CommandHelpers.GetRequiredOptionValue(args, "--club");
        var dateText = CommandHelpers.GetRequiredOptionValue(args, "--date");
        var timeText = CommandHelpers.GetRequiredOptionValue(args, "--time");
        var activity = CommandHelpers.GetRequiredOptionValue(args, "--activity");
        var participant = CommandHelpers.GetRequiredOptionValue(args, "--participant");
        if (!DateOnly.TryParseExact(dateText, "yyyy-MM-dd", out var date)
            || !TimeOnly.TryParse(timeText, out var time))
        {
            throw new InvalidOperationException("Pass --date as yyyy-MM-dd and --time as a local time such as 08:00 or 8:00 AM.");
        }

        var request = new LifetimeBookingRequest(club, date, time, activity, participant);
        var client = new LifetimeAndroidBookingClient();
        var confirmed = CommandHelpers.HasOption(args, "--confirm");
        var result = await client.BookAsync(request, confirmed, cancellationToken);
        if (CommandHelpers.HasOption(args, "--json"))
        {
            stdout.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }

        stdout.WriteLine(result.Status == "preview" ? "Preview only; nothing was submitted." : "Reservation confirmed by the Life Time app.");
        stdout.WriteLine($"{result.Preview.Date:yyyy-MM-dd} {result.Preview.StartTime:HH:mm} — {result.Preview.Activity} at {result.Preview.Club} ({result.Preview.Participant})");
        if (result.Status == "preview")
            stdout.WriteLine("Re-run with --confirm to submit after reviewing the exact match.");

        if (result.Status == "booked" && CommandHelpers.HasOption(args, "--calendar-home"))
        {
            var calendar = await LifetimeCalendarWriter.AddVerifiedAsync(result.Preview, cancellationToken);
            stdout.WriteLine(calendar.Message);
        }
        return 0;
    }

    private static string ResolveParticipantId(string value, IReadOnlyList<LifetimeParticipant> participants)
    {
        var matches = participants.Where(participant =>
            string.Equals(participant.Id, value, StringComparison.OrdinalIgnoreCase)
            || string.Equals(participant.Name, value, StringComparison.OrdinalIgnoreCase)).ToArray();
        return matches.Length == 1
            ? matches[0].Id
            : throw new InvalidOperationException(
                $"Participant '{value}' was not uniquely resolved. Use the member ID or an exact name.");
    }

    private static HttpClient CreateHttpClient() => new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(30)
    };

    private static Uri GetApiBase() => new(
        Environment.GetEnvironmentVariable("LIFE_TIME_API_BASE_URL")
        ?? "https://api.lifetimefitness.com/");

    private static int Unknown(string command, TextWriter stderr)
    {
        stderr.WriteLine($"Unknown lifetime command: {command}");
        return 2;
    }

    public static void PrintHelp(TextWriter stdout)
    {
        stdout.WriteLine("lifetime availability --club <tx/slug-or-official-url> --activity <name> --date <yyyy-MM-dd> [--json]");
        stdout.WriteLine("lifetime book --club <name> --date <yyyy-MM-dd> --time <local-time> --activity <name> --participant <name> [--confirm] [--calendar-home] [--json]");
        stdout.WriteLine("lifetime workout [--date <yyyy-MM-dd>] [--output <markdown-path>] [--json]");
        stdout.WriteLine("Availability reads the public Life Time schedule; times are local to the club.");
        stdout.WriteLine("Booking uses the selected Android device; set LIFE_TIME_ANDROID_SERIAL and optionally LIFE_TIME_ADB_PATH.");
        stdout.WriteLine("Workout reads the selected Android app's accessibility text and updates the GTX daily markdown log; no OCR is used.");
        stdout.WriteLine("Preview is the default. --confirm is required before submission; --calendar-home adds only a confirmed reservation.");
    }
}
