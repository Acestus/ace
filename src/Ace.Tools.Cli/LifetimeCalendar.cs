using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Ace.Tools.Cli;

public sealed record LifetimeCalendarResult(bool Added, bool AlreadyPresent, string Message);

public static class LifetimeCalendarWriter
{
    public static async Task<LifetimeCalendarResult> AddVerifiedAsync(
        LifetimeBookingPreview booking, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsMacOS())
            throw new InvalidOperationException("--calendar-home is supported only on macOS.");

        var start = booking.Date.ToDateTime(booking.StartTime);
        var end = start.AddMinutes(booking.DurationMinutes);
        var title = booking.Activity;
        var location = booking.Club;
        var script = """
            on run argv
                set eventTitle to item 1 of argv
                set eventLocation to item 2 of argv
                set startDate to date (item 3 of argv)
                set endDate to date (item 4 of argv)
                tell application "Calendar"
                    tell calendar "Home"
                        set existingEvents to (every event whose summary is eventTitle and start date is startDate)
                        if (count of existingEvents) > 0 then return "already-present"
                        make new event with properties {summary:eventTitle, location:eventLocation, start date:startDate, end date:endDate}
                        set matches to (every event whose summary is eventTitle and start date is startDate)
                        if (count of matches) is 1 then return "added"
                        error "Calendar event could not be verified"
                    end tell
                end tell
            end run
            """;
        var args = new[]
        {
            "-e", script, "--", title, location,
            start.ToString("ddd MMM d HH:mm:ss yyyy", CultureInfo.InvariantCulture),
            end.ToString("ddd MMM d HH:mm:ss yyyy", CultureInfo.InvariantCulture)
        };
        var result = await RunAsync("osascript", args, cancellationToken);
        if (result.ExitCode != 0)
        {
            if (result.Stderr.Contains("-1743", StringComparison.OrdinalIgnoreCase)
                || result.Stderr.Contains("not authorised", StringComparison.OrdinalIgnoreCase)
                || result.Stderr.Contains("not authorized", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Apple Calendar access is blocked. Allow Ace.Tools.Cli (or your terminal) in System Settings → Privacy & Security → Automation → Calendar, then retry --calendar-home. No booking was retried.");
            throw new InvalidOperationException($"Calendar insertion failed: {result.Stderr.Trim()}");
        }

        return result.Stdout.Trim() switch
        {
            "added" => new LifetimeCalendarResult(true, false, "Added and verified the reservation in the Home calendar."),
            "already-present" => new LifetimeCalendarResult(false, true, "The matching reservation already exists in the Home calendar; no duplicate was created."),
            _ => throw new InvalidOperationException("Calendar insertion returned an unrecognized result; verify Home before retrying.")
        };
    }

    private static async Task<CalendarProcessResult> RunAsync(string fileName, IReadOnlyList<string> args, CancellationToken cancellationToken)
    {
        var info = new ProcessStartInfo { FileName = fileName, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Could not start osascript.");
        var stdout = await process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderr = await process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        return new CalendarProcessResult(process.ExitCode, stdout, stderr);
    }

    private sealed record CalendarProcessResult(int ExitCode, string Stdout, string Stderr);
}
