using System.Globalization;
using System.Text.RegularExpressions;

namespace Ace.Tools.Cli;

public sealed record LifetimeScheduledClass(
    DateOnly Date,
    string StartTime,
    int DurationMinutes,
    string Name);

public static class LifetimeScheduleLocation
{
    private const string OfficialHost = "www.lifetime.life";
    private static readonly Regex LocationRoutePattern = new(
        "^[a-z]{2}/[a-z0-9]+(?:-[a-z0-9]+)*$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static Uri BuildScheduleUri(string clubLocation)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clubLocation);
        var path = GetLocationPath(clubLocation.Trim());
        var route = NormalizeLocationRoute(path);
        return new Uri($"https://{OfficialHost}/locations/{route}/schedules.html");
    }

    private static string GetLocationPath(string clubLocation)
    {
        if (!Uri.TryCreate(clubLocation, UriKind.Absolute, out var uri))
        {
            return clubLocation;
        }

        if (uri.Scheme != Uri.UriSchemeHttps
            || !uri.Host.Equals(OfficialHost, StringComparison.OrdinalIgnoreCase)
            || !uri.IsDefaultPort
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new ArgumentException("Pass an official Life Time location URL or route.", nameof(clubLocation));
        }

        return uri.AbsolutePath;
    }

    private static string NormalizeLocationRoute(string path)
    {
        var route = Uri.UnescapeDataString(path).Trim('/');
        if (route.StartsWith("locations/", StringComparison.OrdinalIgnoreCase))
        {
            route = route["locations/".Length..];
        }

        if (route.EndsWith("/schedules.html", StringComparison.OrdinalIgnoreCase))
        {
            route = route[..^"/schedules.html".Length];
        }
        else if (route.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
        {
            route = route[..^".html".Length];
        }

        if (!LocationRoutePattern.IsMatch(route))
        {
            throw new ArgumentException(
                "Use a location route like 'tx/flower-mound' or its official Life Time URL.",
                nameof(path));
        }

        return route.ToLowerInvariant();
    }
}

public static class LifetimeScheduleParser
{
    private const string DetailsLabel = "TOGGLE CLASS DETAILS";
    private static readonly Regex ScheduleCardPattern = new(
        @"^(?<time>\d{1,2}:\d{2}\s+(?:AM|PM))\s+(?<duration>\d+)\s+MIN\s+(?<name>.+?)\s+TOGGLE CLASS DETAILS$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string BuildDateButtonLabel(DateOnly date) =>
        date.ToDateTime(TimeOnly.MinValue)
            .ToString("dddd MMMM d", CultureInfo.InvariantCulture)
            .ToUpperInvariant();

    public static int FindDateButtonIndex(IEnumerable<string> labels, DateOnly date)
    {
        var expected = BuildDateButtonLabel(date);
        var index = Array.FindIndex(labels.ToArray(), label =>
            label.Contains(expected, StringComparison.OrdinalIgnoreCase));
        return index >= 0
            ? index
            : throw new InvalidOperationException(
                $"Life Time schedule does not include {date:yyyy-MM-dd} in its date selector.");
    }

    public static IReadOnlyList<LifetimeScheduledClass> ParseScheduleCards(
        IEnumerable<string> buttonLabels,
        DateOnly date,
        string? activityName)
    {
        var entries = new List<LifetimeScheduledClass>();
        foreach (var label in buttonLabels)
        {
            var match = ScheduleCardPattern.Match(NormalizeWhitespace(label));
            if (!match.Success
                || !TimeOnly.TryParseExact(match.Groups["time"].Value, "h:mm tt", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out _)
                || !int.TryParse(match.Groups["duration"].Value, NumberStyles.None,
                    CultureInfo.InvariantCulture, out var duration)
                || duration <= 0)
            {
                continue;
            }

            var name = match.Groups["name"].Value.Trim();
            if (activityName is not null
                && !name.Contains(activityName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            entries.Add(new LifetimeScheduledClass(date, match.Groups["time"].Value, duration, name));
        }

        return entries;
    }

    public static bool HasScheduleCardMarker(string label) =>
        NormalizeWhitespace(label).Contains(DetailsLabel, StringComparison.OrdinalIgnoreCase);

    private static string NormalizeWhitespace(string value) =>
        string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
