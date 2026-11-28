using Microsoft.Playwright;

namespace Ace.Tools.Cli;

internal sealed class LifetimeScheduleBrowserClient
{
    private const int NavigationTimeoutMilliseconds = 30_000;
    private const int UiSettleDelayMilliseconds = 250;

    public async Task<IReadOnlyList<LifetimeScheduledClass>> GetScheduleAsync(
        string clubLocation,
        string activityName,
        DateOnly date,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(activityName);
        var scheduleUri = LifetimeScheduleLocation.BuildScheduleUri(clubLocation);
        cancellationToken.ThrowIfCancellationRequested();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true
        });
        var page = await OpenSchedulePageAsync(browser, scheduleUri, cancellationToken);

        var weekStart = date.AddDays(-(int)date.DayOfWeek);
        if (weekStart != date)
        {
            await SelectDateAsync(page, weekStart);
            await Task.Delay(UiSettleDelayMilliseconds, cancellationToken);
        }

        await SelectDateAsync(page, date);
        await Task.Delay(UiSettleDelayMilliseconds, cancellationToken);

        var buttonLabels = await GetButtonLabelsAsync(page);
        return ParseScheduleCards(buttonLabels, activityName, date);
    }

    private static async Task<IPage> OpenSchedulePageAsync(
        IBrowser browser, Uri scheduleUri, CancellationToken cancellationToken)
    {
        var page = await browser.NewPageAsync();
        var scheduleResponse = page.WaitForResponseAsync(
            IsScheduleResponse,
            new PageWaitForResponseOptions { Timeout = NavigationTimeoutMilliseconds });
        await page.GotoAsync(scheduleUri.AbsoluteUri, new PageGotoOptions
        {
            WaitUntil = WaitUntilState.DOMContentLoaded,
            Timeout = NavigationTimeoutMilliseconds
        });
        var response = await scheduleResponse;
        if (!response.Ok)
        {
            throw new InvalidOperationException(
                $"Life Time schedule data request failed with HTTP {response.Status}.");
        }

        EnsureOfficialSchedulePage(page.Url);
        cancellationToken.ThrowIfCancellationRequested();
        return page;
    }

    private static bool IsScheduleResponse(IResponse response)
    {
        if (!Uri.TryCreate(response.Url, UriKind.Absolute, out var uri))
        {
            return false;
        }

        return uri.Host.Equals("api.lifetimefitness.com", StringComparison.OrdinalIgnoreCase)
            && uri.AbsolutePath.Equals(
                "/ux/web-schedules/v2/prospect/schedules",
                StringComparison.OrdinalIgnoreCase);
    }

    private static async Task SelectDateAsync(IPage page, DateOnly date)
    {
        var labels = await GetButtonLabelsAsync(page);
        var buttonIndex = LifetimeScheduleParser.FindDateButtonIndex(labels, date);
        await page.Locator("button").Nth(buttonIndex).ClickAsync();
    }

    private static async Task<string[]> GetButtonLabelsAsync(IPage page) =>
        await page.Locator("button").EvaluateAllAsync<string[]>(
            "elements => elements.map(element => element.innerText.trim().replace(/\\s+/g, ' '))");

    private static IReadOnlyList<LifetimeScheduledClass> ParseScheduleCards(
        IEnumerable<string> buttonLabels,
        string activityName,
        DateOnly date)
    {
        var scheduleCards = buttonLabels
            .Where(LifetimeScheduleParser.HasScheduleCardMarker)
            .ToArray();
        var allClasses = LifetimeScheduleParser.ParseScheduleCards(scheduleCards, date, null);
        if (scheduleCards.Length > 0 && allClasses.Count == 0)
        {
            throw new InvalidOperationException("Life Time schedule card markup was not recognized.");
        }

        return allClasses
            .Where(item => item.Name.Contains(activityName, StringComparison.OrdinalIgnoreCase))
            .ToArray();
    }

    private static void EnsureOfficialSchedulePage(string pageUrl)
    {
        var uri = new Uri(pageUrl);
        if (uri.Scheme != Uri.UriSchemeHttps
            || !uri.Host.Equals("www.lifetime.life", StringComparison.OrdinalIgnoreCase)
            || !uri.AbsolutePath.StartsWith("/locations/", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Life Time redirected away from its official location schedule page.");
        }
    }
}
