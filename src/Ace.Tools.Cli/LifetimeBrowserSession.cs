using System.Text.Json;
using Microsoft.Playwright;

namespace Ace.Tools.Cli;

internal static class LifetimeBrowserSession
{
    public static async Task<LifetimeSession> CreateAsync(CancellationToken cancellationToken)
    {
        var username = Required("LIFE_TIME_USERNAME");
        var password = Required("LIFE_TIME_PASSWORD");
        var loginUrl = Environment.GetEnvironmentVariable("LIFE_TIME_LOGIN_URL")
            ?? "https://my.lifetime.life/login.html?resource=%2Faccount.html";
        var apiKey = Environment.GetEnvironmentVariable("LIFE_TIME_APIM_SUBSCRIPTION_KEY");

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = !string.Equals(
                Environment.GetEnvironmentVariable("LIFE_TIME_PLAYWRIGHT_HEADLESS"), "false",
                StringComparison.OrdinalIgnoreCase)
        });
        var page = await browser.NewPageAsync();
        await page.GotoAsync(loginUrl, new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle });
        await FillFirstAsync(page, ["#signInName", "input[name='signInName']", "input[type='email']", "input[name='email']"], username);
        await FillFirstAsync(page, ["#password", "input[name='password']", "input[type='password']"], password);
        await ClickFirstAsync(
            page,
            ["button[type='submit']", "input[type='submit']", "button:has-text('LOG IN')", "button:has-text('Sign in')"]);
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        if (await page.Locator(
            "input[autocomplete='one-time-code'], input[name='otp'], input[name='verificationCode']").CountAsync() > 0)
        {
            throw new InvalidOperationException(
                "Life Time login requires MFA. Set LIFE_TIME_PLAYWRIGHT_HEADLESS=false and complete MFA manually, " +
                "or provide a supported session bootstrap.");
        }

        var values = await page.EvaluateAsync<Dictionary<string, string?>>("""
            () => {
              const get = (name) => {
                const selector = `[data-${name.replaceAll('.', '-')}]`;
                return document.querySelector(selector)?.getAttribute(`data-${name.replaceAll('.', '-')}`) ?? null;
              };
              return {
                sso: get("profile.sso"),
                profile: get("profile.token"),
                client: get("profile.authToken"),
                apiKey: window.ef?.APIM_KEY ?? null,
                members: get("profile.members")
              };
            }
            """);
        apiKey ??= values.GetValueOrDefault("apiKey");
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException(
                "Life Time API subscription key was not discovered. Set LIFE_TIME_APIM_SUBSCRIPTION_KEY in .env.");
        }

        var cookies = await page.Context.CookiesAsync();
        var jwe = cookies.FirstOrDefault(cookie => cookie.Name == "lt-authentication")?.Value;
        return new LifetimeSession(
            apiKey,
            values.GetValueOrDefault("sso"),
            values.GetValueOrDefault("profile"),
            values.GetValueOrDefault("client"),
            jwe,
            ParseParticipants(values.GetValueOrDefault("members")));
    }

    private static async Task FillFirstAsync(IPage page, string[] selectors, string value)
    {
        foreach (var selector in selectors)
        {
            if (await page.Locator(selector).CountAsync() > 0)
            {
                await page.Locator(selector).First.FillAsync(value);
                return;
            }
        }

        throw new InvalidOperationException("Life Time login form did not expose a recognized username or password field.");
    }

    private static async Task ClickFirstAsync(IPage page, string[] selectors)
    {
        foreach (var selector in selectors)
        {
            if (await page.Locator(selector).CountAsync() > 0)
            {
                await page.Locator(selector).First.ClickAsync();
                return;
            }
        }

        throw new InvalidOperationException("Life Time login form did not expose a recognized submit button.");
    }

    private static IReadOnlyList<LifetimeParticipant> ParseParticipants(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(raw);
            return document.RootElement.EnumerateArray()
                .Select(item => new LifetimeParticipant(
                    item.GetProperty("memberId").ToString(),
                    item.GetProperty("name").GetString() ?? item.GetProperty("memberId").ToString()))
                .ToArray();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string Required(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException($"Set {name} in .env before using the Life Time commands.")
            : value;
    }
}
