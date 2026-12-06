using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace Ace.Tools.Cli;

public sealed record LifetimeBookingRequest(
    string Club,
    DateOnly Date,
    TimeOnly StartTime,
    string Activity,
    string Participant);

public sealed record LifetimeBookingPreview(
    string Club,
    DateOnly Date,
    TimeOnly StartTime,
    string Activity,
    string Participant,
    string ClassName,
    int DurationMinutes,
    bool WaitlistOnly,
    string? DisplayedFee,
    string? WaiverText);

public sealed record LifetimeBookingResult(
    string Status,
    LifetimeBookingPreview Preview,
    string? Message = null);

public static class LifetimeBookingMatcher
{
    public static bool IsExact(LifetimeScheduledClass scheduled, DateOnly date, TimeOnly time, string activity) =>
        scheduled.Date == date
        && TimeOnly.TryParse(scheduled.StartTime, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
        && parsed == time
        && scheduled.Name.Contains(activity, StringComparison.OrdinalIgnoreCase);

    public static LifetimeBookingPreview RequireExact(
        IEnumerable<LifetimeBookingPreview> matches,
        LifetimeBookingRequest request)
    {
        var exact = matches.Where(match =>
            match.Club.Equals(request.Club, StringComparison.OrdinalIgnoreCase)
            && match.Date == request.Date
            && match.StartTime == request.StartTime
            && match.Activity.Contains(request.Activity, StringComparison.OrdinalIgnoreCase)
            && match.Participant.Equals(request.Participant, StringComparison.OrdinalIgnoreCase)).ToArray();
        return exact.Length switch
        {
            1 => exact[0],
            0 => throw new InvalidOperationException("No exact Life Time class match was found after verifying club, date, time, activity, and participant."),
            _ => throw new InvalidOperationException("More than one exact Life Time class match was found; booking stopped for safety.")
        };
    }
}

public sealed class LifetimeAndroidBookingClient
{
    private const string PackageName = "com.lifetimefitness.interests.fitness";
    private readonly AdbRunner _adb;
    private readonly TimeSpan _timeout;

    public LifetimeAndroidBookingClient(AdbRunner? adb = null, TimeSpan? timeout = null)
    {
        _adb = adb ?? new AdbRunner();
        _timeout = timeout ?? TimeSpan.FromSeconds(45);
    }

    public async Task<LifetimeBookingPreview> PreviewAsync(LifetimeBookingRequest request, CancellationToken cancellationToken)
    {
        await _adb.RunAsync(["shell", "monkey", "-p", PackageName, "1"], cancellationToken);
        await ClickWhenAvailableAsync(["Schedule"], cancellationToken);
        await ClickWhenAvailableAsync(["View all classes"], cancellationToken);
        await ClickWhenAvailableAsync(["Filters"], cancellationToken);
        await ClickWhenAvailableAsync(["Club Location"], cancellationToken);
        await ClickWhenAvailableAsync(["Add Club Location"], cancellationToken);
        await ClickWhenAvailableAsync([request.Club], cancellationToken);

        var screen = await WaitForScreenAsync(
            nodes => nodes.Any(n => n.Text.Contains(request.Club, StringComparison.OrdinalIgnoreCase)
                || n.Description.Contains(request.Club, StringComparison.OrdinalIgnoreCase)),
            cancellationToken);
        RequireClub(screen, request.Club);

        await SelectDateAsync(request.Date, cancellationToken);
        var classNode = await WaitForClassAsync(request, cancellationToken);
        await ClickNodeAsync(classNode, cancellationToken);
        var details = await WaitForScreenAsync(
            nodes => nodes.Any(n => n.Text.Contains("Reserve", StringComparison.OrdinalIgnoreCase)
                || n.Text.Contains("Waitlist", StringComparison.OrdinalIgnoreCase)),
            cancellationToken);

        var text = string.Join(" ", details.SelectMany(n => new[] { n.Text, n.Description }));
        StopForUserRequiredPrompt(text);
        if (text.Contains("participant", StringComparison.OrdinalIgnoreCase)
            && !text.Contains(request.Participant, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"The app did not verify participant '{request.Participant}'.");
        var waitlist = text.Contains("waitlist", StringComparison.OrdinalIgnoreCase)
            && !text.Contains("reserve a spot", StringComparison.OrdinalIgnoreCase);
        var fee = ExtractFee(text);
        var waiver = ExtractWaiver(text);
        var duration = ExtractDuration(text) ?? 60;
        return new LifetimeBookingPreview(request.Club, request.Date, request.StartTime, request.Activity,
            request.Participant, classNode.Text, duration, waitlist, fee, waiver);
    }

    public async Task<LifetimeBookingResult> BookAsync(LifetimeBookingRequest request, bool confirmed, CancellationToken cancellationToken)
    {
        var preview = await PreviewAsync(request, cancellationToken);
        if (preview.WaitlistOnly)
            throw new InvalidOperationException("This class is waitlist-only; booking stopped before submission.");
        if (!string.IsNullOrWhiteSpace(preview.DisplayedFee))
            throw new InvalidOperationException($"Life Time displayed a fee ({preview.DisplayedFee}); booking stopped before submission.");
        if (!confirmed)
            return new LifetimeBookingResult("preview", preview, "Re-run with --confirm to submit after reviewing the exact match.");

        await ClickWhenAvailableAsync(["Reserve a Spot", "Reserve"], cancellationToken);
        var afterReserve = await WaitForScreenAsync(
            nodes => nodes.Any(n => n.Text.Contains("confirm", StringComparison.OrdinalIgnoreCase)
                || n.Text.Contains("waiver", StringComparison.OrdinalIgnoreCase)
                || n.Text.Contains("reservation is complete", StringComparison.OrdinalIgnoreCase)), cancellationToken);
        var afterText = string.Join(" ", afterReserve.SelectMany(n => new[] { n.Text, n.Description }));
        StopForUserRequiredPrompt(afterText);
        if (afterText.Contains("waiver", StringComparison.OrdinalIgnoreCase))
        {
            if (!confirmed)
                throw new InvalidOperationException("A reservation waiver requires explicit confirmation.");
            await ClickWhenAvailableAsync(["Agree", "Accept", "Continue", "Confirm"], cancellationToken);
        }
        if (afterText.Contains("charge", StringComparison.OrdinalIgnoreCase)
            || afterText.Contains("$", StringComparison.Ordinal))
            throw new InvalidOperationException("A charge was displayed; booking stopped before submission.");

        var completed = await WaitForScreenAsync(
            nodes => nodes.Any(n => n.Text.Contains("reservation is complete", StringComparison.OrdinalIgnoreCase)
                || n.Text.Contains("reservation complete", StringComparison.OrdinalIgnoreCase)), cancellationToken);
        if (!completed.Any(n => n.Text.Contains("reservation", StringComparison.OrdinalIgnoreCase)
            && n.Text.Contains("complete", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Life Time did not confirm the reservation.");
        return new LifetimeBookingResult("booked", preview, "Life Time confirmed the reservation.");
    }

    private async Task SelectDateAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var labels = new[]
        {
            date.ToString("ddd MMM d", CultureInfo.InvariantCulture),
            date.ToString("MMMM d", CultureInfo.InvariantCulture),
            date.ToString("M/d/yyyy", CultureInfo.InvariantCulture)
        };
        await ClickWhenAvailableAsync(labels, cancellationToken);
    }

    private async Task<AndroidNode> WaitForClassAsync(LifetimeBookingRequest request, CancellationToken cancellationToken)
    {
        var until = DateTimeOffset.UtcNow + _timeout;
        while (DateTimeOffset.UtcNow < until)
        {
            var nodes = await _adb.DumpAsync(cancellationToken);
            var matches = nodes.Where(node =>
                node.Text.Contains(request.Activity, StringComparison.OrdinalIgnoreCase)
                && ContainsStartTime(node.Text, request.StartTime)).ToArray();
            if (matches.Length == 1) return matches[0];
            if (matches.Length > 1)
                throw new InvalidOperationException("More than one Life Time class matched the requested activity and time; booking stopped.");
            StopForUserRequiredPrompt(string.Join(" ", nodes.SelectMany(n => new[] { n.Text, n.Description })));
            await Task.Delay(500, cancellationToken);
        }
        throw new TimeoutException("Life Time did not expose the requested class in time.");
    }

    private async Task ClickWhenAvailableAsync(IEnumerable<string> labels, CancellationToken cancellationToken)
    {
        var wanted = labels.ToArray();
        await ClickNodeAsync(await WaitForNodeAsync(nodes => nodes.FirstOrDefault(node =>
            wanted.Any(label => node.Matches(label))), cancellationToken), cancellationToken);
    }

    private async Task<AndroidNode> WaitForNodeAsync(Func<IReadOnlyList<AndroidNode>, AndroidNode?> selector, CancellationToken cancellationToken)
    {
        var until = DateTimeOffset.UtcNow + _timeout;
        while (DateTimeOffset.UtcNow < until)
        {
            var nodes = await _adb.DumpAsync(cancellationToken);
            var match = selector(nodes);
            if (match is not null) return match;
            await Task.Delay(500, cancellationToken);
        }
        throw new TimeoutException("Life Time app did not expose the expected accessible control in time.");
    }

    private async Task<IReadOnlyList<AndroidNode>> WaitForScreenAsync(Func<IReadOnlyList<AndroidNode>, bool> predicate, CancellationToken cancellationToken) =>
        await WaitForNodeAsync(nodes => predicate(nodes) ? nodes[0] : null, cancellationToken) is not null
            ? await _adb.DumpAsync(cancellationToken)
            : throw new InvalidOperationException();

    private async Task ClickNodeAsync(AndroidNode node, CancellationToken cancellationToken)
    {
        var (x, y) = node.Center;
        await _adb.RunAsync(["shell", "input", "tap", x.ToString(CultureInfo.InvariantCulture), y.ToString(CultureInfo.InvariantCulture)], cancellationToken);
    }

    private static void RequireClub(IReadOnlyList<AndroidNode> nodes, string club)
    {
        if (!nodes.Any(n => n.Text.Contains(club, StringComparison.OrdinalIgnoreCase)
            || n.Description.Contains(club, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"The app did not verify the selected club as '{club}'.");
    }

    private static bool ContainsStartTime(string value, TimeOnly time) =>
        value.Contains(time.ToString("h:mm", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
        && value.Contains(time.ToString("tt", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);

    private static string? ExtractFee(string text) =>
        text.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(token => token.StartsWith('$'));

    private static string? ExtractWaiver(string text) => text.Contains("waiver", StringComparison.OrdinalIgnoreCase) ? text : null;

    private static void StopForUserRequiredPrompt(string text)
    {
        var prompts = new[] { "sign in", "log in", "mfa", "verification code", "verify your", "two-factor", "captcha" };
        var prompt = prompts.FirstOrDefault(candidate => text.Contains(candidate, StringComparison.OrdinalIgnoreCase));
        if (prompt is not null)
            throw new InvalidOperationException($"Life Time requires user action ({prompt}); booking stopped before submission.");
    }

    private static int? ExtractDuration(string text)
    {
        var match = System.Text.RegularExpressions.Regex.Match(text, @"(?<minutes>\d{2,3})\s*(?:min|minutes)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return match.Success && int.TryParse(match.Groups["minutes"].Value, out var minutes) ? minutes : null;
    }
}

public sealed record AndroidNode(string Text, string Description, string ResourceId, bool Clickable, string Bounds)
{
    public bool Matches(string value) => Text.Equals(value, StringComparison.OrdinalIgnoreCase)
        || Description.Equals(value, StringComparison.OrdinalIgnoreCase)
        || Text.Contains(value, StringComparison.OrdinalIgnoreCase);

    public (int X, int Y) Center
    {
        get
        {
            var match = System.Text.RegularExpressions.Regex.Match(Bounds, @"\[(\d+),(\d+)\]\[(\d+),(\d+)\]");
            if (!match.Success) throw new InvalidOperationException($"Could not determine accessible bounds for '{Text}'.");
            return ((int.Parse(match.Groups[1].Value) + int.Parse(match.Groups[3].Value)) / 2,
                (int.Parse(match.Groups[2].Value) + int.Parse(match.Groups[4].Value)) / 2);
        }
    }
}

public sealed class AdbRunner
{
    private readonly string _adbPath = Environment.GetEnvironmentVariable("LIFE_TIME_ADB_PATH") ?? "adb";
    private readonly string? _serial = Environment.GetEnvironmentVariable("LIFE_TIME_ANDROID_SERIAL");

    public async Task<ProcessResult> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var info = new ProcessStartInfo { FileName = _adbPath, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        if (!string.IsNullOrWhiteSpace(_serial))
        {
            info.ArgumentList.Add("-s");
            info.ArgumentList.Add(_serial);
        }
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Could not start adb. Set LIFE_TIME_ADB_PATH if adb is not on PATH.");
        var stdout = await process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderr = await process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        if (process.ExitCode != 0) throw new InvalidOperationException($"adb failed: {stderr.Trim()}");
        return new ProcessResult(process.ExitCode, stdout, stderr);
    }

    public bool HasSelectedDevice => !string.IsNullOrWhiteSpace(_serial);

    public async Task<IReadOnlyList<AndroidNode>> DumpAsync(CancellationToken cancellationToken)
    {
        await RunAsync(["shell", "uiautomator", "dump", "/sdcard/window.xml"], cancellationToken);
        var xml = (await RunAsync(["exec-out", "cat", "/sdcard/window.xml"], cancellationToken)).Stdout;
        var document = XDocument.Parse(xml);
        return document.Descendants("node").Select(node => new AndroidNode(
            (string?)node.Attribute("text") ?? string.Empty,
            (string?)node.Attribute("content-desc") ?? string.Empty,
            (string?)node.Attribute("resource-id") ?? string.Empty,
            string.Equals((string?)node.Attribute("clickable"), "true", StringComparison.OrdinalIgnoreCase),
            (string?)node.Attribute("bounds") ?? string.Empty)).ToArray();
    }
}

public sealed record ProcessResult(int ExitCode, string Stdout, string Stderr);
