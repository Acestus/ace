using System.Globalization;
using System.Text.RegularExpressions;

namespace Ace.Tools.Cli;

public sealed record LifetimeWorkoutCapture(DateOnly Date, string Title, IReadOnlyList<string> Lines)
{
    public static LifetimeWorkoutCapture FromAccessibilityNodes(
        DateOnly date, IReadOnlyList<AndroidNode> nodes)
    {
        var lines = nodes
            .SelectMany(node => new[] { node.Text, node.Description })
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .SelectMany(value => value.Replace("\r", string.Empty).Split('\n'))
            .Select(value => Regex.Replace(value, @"\s+", " ").Trim())
            .Where(value => value.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(value => !IsNavigationLabel(value))
            .ToArray();

        var title = lines.FirstOrDefault(line => Regex.IsMatch(line, @"\bW\d+D\d+\b", RegexOptions.IgnoreCase))
            ?? lines.FirstOrDefault(line => line.Contains("GTX", StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new InvalidOperationException("The Life Time workout screen did not expose a GTX workout title in accessibility text.");
        }

        var prescriptionCount = lines.Count(IsExercisePrescription);
        if (prescriptionCount < 5)
        {
            throw new InvalidOperationException(
                $"The Life Time screen exposed only {prescriptionCount} exercise/interval prescriptions; at least five are expected. " +
                "No OCR was attempted and the markdown log was not changed.");
        }

        var screenDate = lines.Select(ParseWorkoutDate).FirstOrDefault(value => value.HasValue);
        if (!screenDate.HasValue)
        {
            throw new InvalidOperationException(
                "The Life Time workout screen did not expose its date in accessibility text; no entry was written.");
        }

        if (screenDate.Value != date)
        {
            throw new InvalidOperationException(
                $"The app shows {screenDate.Value:yyyy-MM-dd}, while the requested log date is {date:yyyy-MM-dd}; no entry was written.");
        }

        return new LifetimeWorkoutCapture(date, title, lines);
    }

    private static bool IsNavigationLabel(string value) =>
        value.Equals("Home", StringComparison.OrdinalIgnoreCase)
        || value.Equals("Schedule", StringComparison.OrdinalIgnoreCase)
        || value.Equals("Card", StringComparison.OrdinalIgnoreCase)
        || value.Equals("Explore", StringComparison.OrdinalIgnoreCase)
        || value.Equals("Start", StringComparison.OrdinalIgnoreCase)
        || value.Equals("Overview", StringComparison.OrdinalIgnoreCase);

    private static bool IsExercisePrescription(string value) =>
        Regex.IsMatch(value, @"(?:\bx\s*\d+\b|\b\d+\s*(?:each|ea|total|ttl)\b|\b\d+:\d{2}\s*(?:min|minutes)?\b)", RegexOptions.IgnoreCase);

    private static DateOnly? ParseWorkoutDate(string value)
    {
        var match = Regex.Match(value, @"\b(?<month>\d{1,2})[./-](?<day>\d{1,2})[./-](?<year>\d{2}|\d{4})\b");
        if (!match.Success
            || !int.TryParse(match.Groups["month"].Value, out var month)
            || !int.TryParse(match.Groups["day"].Value, out var day)
            || !int.TryParse(match.Groups["year"].Value, out var year))
        {
            return null;
        }

        if (year < 100)
        {
            year += year >= 70 ? 1900 : 2000;
        }

        try
        {
            return new DateOnly(year, month, day);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}

public sealed class LifetimeAndroidWorkoutClient
{
    private const string PackageName = "com.lifetimefitness.interests.fitness";
    private readonly AdbRunner _adb;
    private readonly TimeSpan _timeout;

    public LifetimeAndroidWorkoutClient(AdbRunner? adb = null, TimeSpan? timeout = null)
    {
        _adb = adb ?? new AdbRunner();
        _timeout = timeout ?? TimeSpan.FromSeconds(45);
    }

    public async Task<LifetimeWorkoutCapture> GetWorkoutAsync(DateOnly date, CancellationToken cancellationToken)
    {
        if (!_adb.HasSelectedDevice)
        {
            throw new InvalidOperationException("Set LIFE_TIME_ANDROID_SERIAL to the authorized Android device or emulator before capturing workouts.");
        }

        await _adb.RunAsync(["get-state"], cancellationToken);
        await _adb.RunAsync(["shell", "monkey", "-p", PackageName, "1"], cancellationToken);

        var initial = await _adb.DumpAsync(cancellationToken);
        StopForUserRequiredPrompt(initial);
        if (IsWorkoutScreen(initial))
        {
            return LifetimeWorkoutCapture.FromAccessibilityNodes(date, initial);
        }

        var home = initial.FirstOrDefault(node => node.Matches("Home"));
        if (home is not null)
        {
            await TapNodeAsync(home, cancellationToken);
        }

        var card = await WaitForNodeAsync(nodes =>
        {
            var candidates = nodes.Where(node =>
                node.Matches("GTX") || Regex.IsMatch(node.Text, @"\bW\d+D\d+\b", RegexOptions.IgnoreCase)).ToArray();
            return candidates.FirstOrDefault(node => node.Clickable) ?? candidates.FirstOrDefault();
        }, cancellationToken);
        await TapNodeAsync(card, cancellationToken);

        var workoutNodes = await WaitForScreenAsync(nodes => IsWorkoutScreen(nodes), cancellationToken);
        StopForUserRequiredPrompt(workoutNodes);
        return LifetimeWorkoutCapture.FromAccessibilityNodes(date, workoutNodes);
    }

    private async Task<AndroidNode> WaitForNodeAsync(
        Func<IReadOnlyList<AndroidNode>, AndroidNode?> selector,
        CancellationToken cancellationToken)
    {
        var until = DateTimeOffset.UtcNow + _timeout;
        while (DateTimeOffset.UtcNow < until)
        {
            var nodes = await _adb.DumpAsync(cancellationToken);
            StopForUserRequiredPrompt(nodes);
            var node = selector(nodes);
            if (node is not null)
            {
                return node;
            }

            await Task.Delay(500, cancellationToken);
        }

        throw new TimeoutException("The Life Time app did not expose a GTX workout card in its accessibility tree.");
    }

    private async Task<IReadOnlyList<AndroidNode>> WaitForScreenAsync(
        Func<IReadOnlyList<AndroidNode>, bool> predicate,
        CancellationToken cancellationToken)
    {
        var until = DateTimeOffset.UtcNow + _timeout;
        while (DateTimeOffset.UtcNow < until)
        {
            var nodes = await _adb.DumpAsync(cancellationToken);
            if (predicate(nodes))
            {
                return nodes;
            }

            await Task.Delay(500, cancellationToken);
        }

        throw new TimeoutException("The Life Time app did not open the GTX workout detail screen.");
    }

    private async Task TapNodeAsync(AndroidNode node, CancellationToken cancellationToken)
    {
        var (x, y) = node.Center;
        await _adb.RunAsync(["shell", "input", "tap", x.ToString(CultureInfo.InvariantCulture), y.ToString(CultureInfo.InvariantCulture)], cancellationToken);
    }

    private static bool IsWorkoutScreen(IReadOnlyList<AndroidNode> nodes)
    {
        var text = string.Join(" ", nodes.SelectMany(node => new[] { node.Text, node.Description }));
        var hasProgramTitle = Regex.IsMatch(text, @"\bW\d+D\d+\b", RegexOptions.IgnoreCase)
            || text.Contains("GTX", StringComparison.OrdinalIgnoreCase);
        var hasWorkoutContent = Regex.IsMatch(text, @"\bx\s*\d+\b", RegexOptions.IgnoreCase)
            && (text.Contains("strength", StringComparison.OrdinalIgnoreCase)
                || text.Contains("cardio", StringComparison.OrdinalIgnoreCase));
        return hasProgramTitle && hasWorkoutContent;
    }

    private static void StopForUserRequiredPrompt(IReadOnlyList<AndroidNode> nodes)
    {
        var text = string.Join(" ", nodes.SelectMany(node => new[] { node.Text, node.Description }));
        var prompt = new[] { "sign in", "log in", "mfa", "verification code", "verify your", "two-factor", "captcha" }
            .FirstOrDefault(value => text.Contains(value, StringComparison.OrdinalIgnoreCase));
        if (prompt is not null)
        {
            throw new InvalidOperationException($"Life Time requires user action ({prompt}); no workout data was read.");
        }
    }
}

public static class LifetimeWorkoutMarkdown
{
    public static string Render(LifetimeWorkoutCapture workout)
    {
        var lines = string.Join(Environment.NewLine, workout.Lines.Select(line => $"- {line}"));
        return $"<!-- lifetime-gtx:{workout.Date:yyyy-MM-dd} -->{Environment.NewLine}" +
            $"## {workout.Date:yyyy-MM-dd} — {workout.Title}{Environment.NewLine}{Environment.NewLine}" +
            "Source: Life Time Android app accessibility text (UIAutomator; no OCR)." + Environment.NewLine + Environment.NewLine +
            "### Workout card text" + Environment.NewLine + Environment.NewLine + lines + Environment.NewLine;
    }

    public static bool Upsert(string path, LifetimeWorkoutCapture workout)
    {
        var current = File.Exists(path) ? File.ReadAllText(path) : "";
        var entry = Render(workout);
        var markerPattern = $"(?ms)^<!-- lifetime-gtx:{Regex.Escape(workout.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))} -->\\r?\\n.*?(?=^<!-- lifetime-gtx:|\\z)";
        var existing = Regex.Match(current, markerPattern);
        if (existing.Success && existing.Value == entry)
        {
            return false;
        }

        if (existing.Success)
        {
            current = current.Remove(existing.Index, existing.Length).Insert(existing.Index, entry + Environment.NewLine);
        }
        else
        {
            var templateIndex = current.IndexOf("## Daily entry template", StringComparison.Ordinal);
            if (templateIndex >= 0)
            {
                current = current.Insert(templateIndex, entry + Environment.NewLine + Environment.NewLine);
            }
            else
            {
                current = current.TrimEnd() + Environment.NewLine + Environment.NewLine + entry;
            }
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, current);
        return true;
    }
}
