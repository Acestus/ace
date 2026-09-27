using Microsoft.Playwright;

namespace Ace.Tools.Cli;

internal static class QeepsakeCommands
{
    private const string HomeUrl = "https://app.qeepsake.com/";

    public static async Task<int> RunAsync(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        CancellationToken cancellationToken)
    {
        if (args.Length == 0 || args[0] is "help" or "--help" or "-h" ||
            args.Skip(1).Any(arg => arg is "--help" or "-h"))
        {
            PrintHelp(stdout);
            return 0;
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            return args[0] switch
            {
                "login" => await LoginAsync(stdout),
                "status" => await InspectAsync(stdout, includeText: false),
                "inspect" => await InspectAsync(stdout, includeText: true),
                _ => UnknownCommand(args[0], stderr)
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await stderr.WriteLineAsync($"Qeepsake browser error: {ex.Message}");
            return 1;
        }
    }

    internal static void PrintHelp(TextWriter stdout)
    {
        stdout.WriteLine("qeepsake — Read Qeepsake through a private Playwright browser profile");
        stdout.WriteLine();
        stdout.WriteLine("SUBCOMMANDS");
        stdout.WriteLine("  login     Sign in using QEEPSAKE_EMAIL and QEEPSAKE_PASSWORD from ACE .env");
        stdout.WriteLine("  status    Show the current Qeepsake page and whether sign-in is needed");
        stdout.WriteLine("  inspect   Show visible page text and controls for the signed-in session");
        stdout.WriteLine();
        stdout.WriteLine("The browser profile is stored under ~/.ace/qeepsake-browser with owner-only access.");
        stdout.WriteLine("Set PLAYWRIGHT_BROWSERS_PATH if Chromium was installed outside Playwright's default cache.");
        stdout.WriteLine("No Qeepsake API is used. Entry read/write commands require inspection of a signed-in account.");
    }

    private static async Task<int> LoginAsync(TextWriter stdout)
    {
        var email = Environment.GetEnvironmentVariable("QEEPSAKE_EMAIL");
        var password = Environment.GetEnvironmentVariable("QEEPSAKE_PASSWORD");
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
        {
            await stdout.WriteLineAsync("Set QEEPSAKE_EMAIL and QEEPSAKE_PASSWORD in ACE .env first.");
            return 2;
        }

        using var playwright = await Playwright.CreateAsync();
        await using var context = await OpenContextAsync(playwright);
        var page = await OpenHomeAsync(context);
        if (!await page.GetByPlaceholder("Password").IsVisibleAsync())
        {
            await stdout.WriteLineAsync($"Qeepsake session is already past the login page: {page.Url}");
            return 0;
        }

        await page.GetByPlaceholder("Enter your email or phone number").FillAsync(email);
        await page.GetByPlaceholder("Password").FillAsync(password);
        await page.GetByTestId("loginButton").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
        await page.WaitForTimeoutAsync(1500);

        var text = await page.Locator("body").InnerTextAsync();
        if (text.Contains("email address or password you entered is incorrect", StringComparison.OrdinalIgnoreCase))
        {
            await stdout.WriteLineAsync("Qeepsake rejected the email or password. No entry was changed.");
            return 3;
        }

        await stdout.WriteLineAsync($"Qeepsake page after sign-in: {page.Url}");
        await stdout.WriteLineAsync($"Title: {await page.TitleAsync()}");
        if (await page.GetByPlaceholder("Password").IsVisibleAsync())
        {
            await stdout.WriteLineAsync("The login form is still visible; sign-in is not confirmed.");
            return 3;
        }

        await stdout.WriteLineAsync("Login form is gone. Run `qeepsake inspect` to verify account access.");
        return 0;
    }

    private static async Task<int> InspectAsync(TextWriter stdout, bool includeText)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var context = await OpenContextAsync(playwright);
        var page = await OpenHomeAsync(context);
        await stdout.WriteLineAsync($"Title: {await page.TitleAsync()}");
        await stdout.WriteLineAsync($"URL: {page.Url}");
        if (await page.GetByPlaceholder("Password").IsVisibleAsync())
        {
            await stdout.WriteLineAsync("Sign-in required.");
            return 3;
        }

        if (includeText)
        {
            var text = await page.Locator("body").InnerTextAsync();
            await stdout.WriteLineAsync(text[..Math.Min(text.Length, 6000)]);
            foreach (var link in await page.Locator("a[href]").AllAsync())
            {
                var label = (await link.InnerTextAsync()).Trim();
                var href = await link.GetAttributeAsync("href");
                if (!string.IsNullOrWhiteSpace(label) && !string.IsNullOrWhiteSpace(href))
                {
                    await stdout.WriteLineAsync($"LINK {label}: {href}");
                }
            }
        }

        return 0;
    }

    private static async Task<IBrowserContext> OpenContextAsync(IPlaywright playwright)
    {
        var profile = Environment.GetEnvironmentVariable("QEEPSAKE_PROFILE_PATH");
        if (string.IsNullOrWhiteSpace(profile))
        {
            profile = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".ace", "qeepsake-browser");
        }

        profile = Path.GetFullPath(profile);
        Directory.CreateDirectory(profile);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(profile, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return await playwright.Chromium.LaunchPersistentContextAsync(profile, new BrowserTypeLaunchPersistentContextOptions
        {
            Headless = true,
            Timeout = 20_000
        });
    }

    private static async Task<IPage> OpenHomeAsync(IBrowserContext context)
    {
        var page = context.Pages.FirstOrDefault() ?? await context.NewPageAsync();
        await page.GotoAsync(HomeUrl, new PageGotoOptions
        {
            WaitUntil = WaitUntilState.DOMContentLoaded,
            Timeout = 20_000
        });
        return page;
    }

    private static int UnknownCommand(string command, TextWriter stderr)
    {
        stderr.WriteLine($"Unknown qeepsake command: {command}");
        return 2;
    }
}
