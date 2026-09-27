using Microsoft.Playwright;
using System.Globalization;
using System.Text.RegularExpressions;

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
                "status" => await InspectAsync(stdout, includeText: false, journal: null, questions: false),
                "inspect" => await InspectAsync(
                    stdout,
                    includeText: true,
                    journal: CommandHelpers.GetOptionValue(args, "--journal"),
                    questions: CommandHelpers.HasOption(args, "--questions"),
                    debugDom: CommandHelpers.HasOption(args, "--debug-dom"),
                    openFirst: CommandHelpers.HasOption(args, "--open-first"),
                    editFirst: CommandHelpers.HasOption(args, "--edit-first")),
                "next" => await NextAsync(args.Skip(1).ToArray(), stdout),
                "questions" => await QuestionsAsync(args.Skip(1).ToArray(), stdout),
                "entries" => await EntriesAsync(args.Skip(1).ToArray(), stdout),
                "answer" => await AnswerAsync(args.Skip(1).ToArray(), stdout),
                "edit-answer" => await EditAnswerAsync(args.Skip(1).ToArray(), stdout),
                "markdown" => await MarkdownAsync(args.Skip(1).ToArray(), stdout),
                "attach-photo" => await AttachPhotoAsync(args.Skip(1).ToArray(), stdout),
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
        stdout.WriteLine("  inspect   Show visible page text and controls; add --journal <name> and --questions");
        stdout.WriteLine("  next     Show one newest unanswered prompt across all child journals [--journal <name>] [--skip-question-id <id> ...]");
        stdout.WriteLine("  questions List unanswered prompts: --journal <name> [--limit <count>]");
        stdout.WriteLine("  entries   List saved entry IDs: --journal <name> [--limit <count>]");
        stdout.WriteLine("  answer    Save an unanswered prompt: --journal <name> --question-id <id> --response-file <path> [--markdown-root <path>] [--title <text>] [--photo <path>] [--dry-run]");
        stdout.WriteLine("  edit-answer  Update one saved answer and its Markdown copy: --journal <name> --entry-id <id> --question-id <id> --old-response-file <path> --response-file <path> [--dry-run]");
        stdout.WriteLine("  attach-photo  Add a photo to a saved entry: --journal <name> --entry-id <id> --photo <path>");
        stdout.WriteLine("  markdown  Recover a Markdown copy after a verified Qeepsake save: --journal <name> --question-id <id> --question-file <path> --question-date <date> --entry-date <YYYY-MM-DD> --response-file <path> [--markdown-root <path>] [--photo <path>] [--dry-run]");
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

    private static async Task<int> InspectAsync(TextWriter stdout, bool includeText, string? journal, bool questions, bool debugDom = false, bool openFirst = false, bool editFirst = false)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var context = await OpenContextAsync(playwright);
        var page = await OpenHomeAsync(context);
        if (!string.IsNullOrWhiteSpace(journal) && !await page.GetByPlaceholder("Password").IsVisibleAsync())
        {
            var href = await page.GetByRole(AriaRole.Link, new() { Name = journal, Exact = true })
                .GetAttributeAsync("href");
            if (string.IsNullOrWhiteSpace(href))
            {
                throw new InvalidOperationException($"No journal link found for {journal}.");
            }
            await page.GotoAsync(new Uri(new Uri(page.Url), href).ToString());
            await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
            await page.WaitForTimeoutAsync(1200);
        }
        if (questions)
        {
            if (string.IsNullOrWhiteSpace(journal))
            {
                throw new InvalidOperationException("--questions requires --journal <name>.");
            }
            var href = await page.GetByRole(AriaRole.Link, new() { Name = "Unanswered Questions" })
                .GetAttributeAsync("href");
            if (string.IsNullOrWhiteSpace(href))
            {
                throw new InvalidOperationException("Unanswered Questions link was not found.");
            }
            await page.GotoAsync(new Uri(new Uri(page.Url), href).ToString());
            await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
            await page.WaitForTimeoutAsync(1200);
        }
        if (editFirst)
        {
            if (questions)
            {
                throw new InvalidOperationException("--edit-first requires a journal dashboard, not --questions.");
            }
            await page.Locator("[data-testid^='journalEntry-']").First.GetByTestId("editEntryLink").ClickAsync();
            await page.WaitForTimeoutAsync(500);
        }
        if (openFirst)
        {
            if (!questions)
            {
                throw new InvalidOperationException("--open-first requires --questions.");
            }
            await page.GetByAltText("Answer Question").First.ClickAsync();
            await page.WaitForTimeoutAsync(500);
        }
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
            foreach (var button in await page.Locator("button").AllAsync())
            {
                var label = (await button.InnerTextAsync()).Trim();
                if (!string.IsNullOrWhiteSpace(label))
                {
                    await stdout.WriteLineAsync($"BUTTON {label}");
                }
            }
            foreach (var input in await page.Locator("input,textarea").AllAsync())
            {
                var placeholder = await input.GetAttributeAsync("placeholder");
                if (!string.IsNullOrWhiteSpace(placeholder))
                {
                    await stdout.WriteLineAsync($"INPUT {placeholder}");
                }
            }
            if (openFirst || editFirst)
            {
                foreach (var editor in await page.Locator("input,textarea,[contenteditable='true']").AllAsync())
                {
                    var html = await editor.EvaluateAsync<string>("el => el.outerHTML");
                    await stdout.WriteLineAsync($"EDITOR {html[..Math.Min(html.Length, 1500)]}");
                }
            }
            if (debugDom && questions)
            {
                var html = await page.GetByText("Remove Question").First.EvaluateAsync<string>(
                    "el => el.parentElement?.parentElement?.parentElement?.outerHTML ?? ''");
                await stdout.WriteLineAsync($"FIRST QUESTION DOM: {html[..Math.Min(html.Length, 7000)]}");
            }
        }

        return 0;
    }

    private sealed record Prompt(string Journal, string Id, string Date, string Text, DateTime ParsedDate);

    private static async Task<int> NextAsync(string[] args, TextWriter stdout)
    {
        var requestedJournal = CommandHelpers.GetOptionValue(args, "--journal");
        var skippedIds = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] != "--skip-question-id")
            {
                continue;
            }
            if (i + 1 >= args.Length || !long.TryParse(args[i + 1], out var parsedId) || parsedId <= 0)
            {
                throw new InvalidOperationException("--skip-question-id requires a positive question ID.");
            }
            skippedIds.Add(args[++i]);
        }
        IReadOnlyList<string> journals = string.IsNullOrWhiteSpace(requestedJournal)
            ? QeepsakeMarkdownWriter.ChildNames
            : [requestedJournal];

        using var playwright = await Playwright.CreateAsync();
        await using var context = await OpenContextAsync(playwright);
        var page = await OpenHomeAsync(context);
        if (await page.GetByPlaceholder("Password").IsVisibleAsync())
        {
            await stdout.WriteLineAsync("Sign-in required.");
            return 3;
        }

        Prompt? newest = null;
        foreach (var journal in journals)
        {
            await page.GotoAsync(HomeUrl);
            var journalHref = await page.GetByRole(AriaRole.Link, new() { Name = journal, Exact = true })
                .GetAttributeAsync("href");
            if (string.IsNullOrWhiteSpace(journalHref))
            {
                throw new InvalidOperationException($"Journal not found: {journal}.");
            }
            await page.GotoAsync(new Uri(new Uri(page.Url), journalHref).ToString());
            await page.WaitForTimeoutAsync(500);

            var questionsHref = await page.GetByRole(AriaRole.Link, new() { Name = "Unanswered Questions" })
                .GetAttributeAsync("href");
            if (string.IsNullOrWhiteSpace(questionsHref))
            {
                continue;
            }
            await page.GotoAsync(new Uri(new Uri(page.Url), questionsHref).ToString());
            await page.WaitForTimeoutAsync(500);

            var cards = page.Locator("[data-testid^='unansweredQuestion-']");
            var count = await cards.CountAsync();
            ILocator? card = null;
            for (var i = 0; i < count; i++)
            {
                var candidate = cards.Nth(i);
                var candidateTestId = await candidate.GetAttributeAsync("data-testid");
                var candidateId = candidateTestId?["unansweredQuestion-".Length..] ?? "unknown";
                if (!skippedIds.Contains(candidateId))
                {
                    card = candidate;
                    break;
                }
            }
            if (card is null)
            {
                continue;
            }
            var testId = await card.GetAttributeAsync("data-testid");
            var id = testId?["unansweredQuestion-".Length..] ?? "unknown";
            var date = (await card.GetByTestId("unansweredQuestionDate").InnerTextAsync()).Trim();
            var question = (await card.GetByTestId("unansweredQuestionText").InnerTextAsync()).Trim();
            var parsedDate = DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
                ? value : DateTime.MinValue;
            if (newest is null || parsedDate > newest.ParsedDate)
            {
                newest = new Prompt(journal, id, date, question, parsedDate);
            }
        }

        if (newest is null)
        {
            await stdout.WriteLineAsync("No unanswered questions were found.");
            return 0;
        }
        await stdout.WriteLineAsync($"{newest.Journal} | {newest.Id} | {newest.Date} | {newest.Text}");
        return 0;
    }

    private static async Task<int> QuestionsAsync(string[] args, TextWriter stdout)
    {
        var journal = CommandHelpers.GetRequiredOptionValue(args, "--journal");
        var limitValue = CommandHelpers.GetOptionValue(args, "--limit");
        var limit = 10;
        if (limitValue is not null && (!int.TryParse(limitValue, out limit) || limit is < 1 or > 100))
        {
            throw new InvalidOperationException("--limit must be between 1 and 100.");
        }

        using var playwright = await Playwright.CreateAsync();
        await using var context = await OpenContextAsync(playwright);
        var page = await OpenHomeAsync(context);
        if (await page.GetByPlaceholder("Password").IsVisibleAsync())
        {
            await stdout.WriteLineAsync("Sign-in required.");
            return 3;
        }

        var journalHref = await page.GetByRole(AriaRole.Link, new() { Name = journal, Exact = true })
            .GetAttributeAsync("href");
        if (string.IsNullOrWhiteSpace(journalHref))
        {
            throw new InvalidOperationException($"Journal not found: {journal}.");
        }
        await page.GotoAsync(new Uri(new Uri(page.Url), journalHref).ToString());
        await page.WaitForTimeoutAsync(1000);

        var questionsHref = await page.GetByRole(AriaRole.Link, new() { Name = "Unanswered Questions" })
            .GetAttributeAsync("href");
        if (string.IsNullOrWhiteSpace(questionsHref))
        {
            throw new InvalidOperationException("Unanswered Questions link was not found.");
        }
        await page.GotoAsync(new Uri(new Uri(page.Url), questionsHref).ToString());
        await page.WaitForTimeoutAsync(1000);

        var cards = page.Locator("[data-testid^='unansweredQuestion-']");
        var count = Math.Min(await cards.CountAsync(), limit);
        await stdout.WriteLineAsync($"Unanswered questions for {journal} (showing {count}):");
        for (var i = 0; i < count; i++)
        {
            var card = cards.Nth(i);
            var testId = await card.GetAttributeAsync("data-testid");
            var id = testId?["unansweredQuestion-".Length..] ?? "unknown";
            var date = (await card.GetByTestId("unansweredQuestionDate").InnerTextAsync()).Trim();
            var question = (await card.GetByTestId("unansweredQuestionText").InnerTextAsync()).Trim();
            await stdout.WriteLineAsync($"{id} | {date} | {question}");
        }
        return 0;
    }

    private static async Task<int> EntriesAsync(string[] args, TextWriter stdout)
    {
        var journal = CommandHelpers.GetRequiredOptionValue(args, "--journal");
        var limitValue = CommandHelpers.GetOptionValue(args, "--limit");
        var limit = 10;
        if (limitValue is not null && (!int.TryParse(limitValue, out limit) || limit is < 1 or > 100))
        {
            throw new InvalidOperationException("--limit must be between 1 and 100.");
        }
        using var playwright = await Playwright.CreateAsync();
        await using var context = await OpenContextAsync(playwright);
        var page = await OpenHomeAsync(context);
        if (await page.GetByPlaceholder("Password").IsVisibleAsync())
        {
            await stdout.WriteLineAsync("Sign-in required.");
            return 3;
        }
        var href = await page.GetByRole(AriaRole.Link, new() { Name = journal, Exact = true }).GetAttributeAsync("href");
        if (string.IsNullOrWhiteSpace(href))
        {
            throw new InvalidOperationException($"Journal not found: {journal}.");
        }
        await page.GotoAsync(new Uri(new Uri(page.Url), href).ToString());
        await page.WaitForTimeoutAsync(1000);
        var cards = page.Locator("[data-testid^='journalEntry-']");
        var count = Math.Min(await cards.CountAsync(), limit);
        await stdout.WriteLineAsync($"Saved entries for {journal} (showing {count}):");
        for (var i = 0; i < count; i++)
        {
            var card = cards.Nth(i);
            var id = await card.GetAttributeAsync("id") ?? "unknown";
            var date = (await card.GetByTestId("journalEntryDate").InnerTextAsync()).Trim();
            var questionLocator = card.GetByTestId("journalEntryQuestion");
            var question = await questionLocator.CountAsync() == 0
                ? "(no prompt)" : (await questionLocator.InnerTextAsync()).Trim();
            var hasPhoto = await card.GetByTestId("journalEntryImage").CountAsync() > 0;
            await stdout.WriteLineAsync($"{id} | {date} | photo: {(hasPhoto ? "yes" : "no")} | {question}");
        }
        return 0;
    }

    private static async Task<int> AnswerAsync(string[] args, TextWriter stdout)
    {
        var journal = CommandHelpers.GetRequiredOptionValue(args, "--journal");
        var questionId = CommandHelpers.GetRequiredOptionValue(args, "--question-id");
        var responseFile = CommandHelpers.GetRequiredOptionValue(args, "--response-file");
        var markdownRoot = CommandHelpers.GetOptionValue(args, "--markdown-root")
            ?? Environment.GetEnvironmentVariable("QEEPSAKE_MARKDOWN_ROOT")
            ?? throw new InvalidOperationException("Set --markdown-root or QEEPSAKE_MARKDOWN_ROOT so the answer is saved in both places.");
        var title = CommandHelpers.GetOptionValue(args, "--title");
        var photoPath = CommandHelpers.GetOptionValue(args, "--photo");
        if (!long.TryParse(questionId, out var parsedId) || parsedId <= 0)
        {
            throw new InvalidOperationException("--question-id must be a positive number.");
        }
        if (!File.Exists(responseFile))
        {
            throw new FileNotFoundException("Response file not found.", responseFile);
        }
        var response = (await File.ReadAllTextAsync(responseFile)).Trim();
        if (response.Length == 0)
        {
            throw new InvalidOperationException("Response file is empty.");
        }

        using var playwright = await Playwright.CreateAsync();
        await using var context = await OpenContextAsync(playwright);
        var page = await OpenHomeAsync(context);
        if (await page.GetByPlaceholder("Password").IsVisibleAsync())
        {
            await stdout.WriteLineAsync("Sign-in required. No entry was changed.");
            return 3;
        }

        var journalHref = await page.GetByRole(AriaRole.Link, new() { Name = journal, Exact = true })
            .GetAttributeAsync("href");
        if (string.IsNullOrWhiteSpace(journalHref))
        {
            throw new InvalidOperationException($"Journal not found: {journal}.");
        }
        await page.GotoAsync(new Uri(new Uri(page.Url), journalHref).ToString());
        var journalUrl = page.Url;
        await page.WaitForTimeoutAsync(1000);

        var questionsHref = await page.GetByRole(AriaRole.Link, new() { Name = "Unanswered Questions" })
            .GetAttributeAsync("href");
        if (string.IsNullOrWhiteSpace(questionsHref))
        {
            throw new InvalidOperationException("Unanswered Questions link was not found.");
        }
        await page.GotoAsync(new Uri(new Uri(page.Url), questionsHref).ToString());
        await page.WaitForTimeoutAsync(1000);

        var card = page.GetByTestId($"unansweredQuestion-{parsedId}");
        if (await card.CountAsync() != 1)
        {
            await stdout.WriteLineAsync("Question is not in this journal's unanswered list. No entry was changed.");
            return 3;
        }
        var question = (await card.GetByTestId("unansweredQuestionText").InnerTextAsync()).Trim();
        var questionDate = (await card.GetByTestId("unansweredQuestionDate").InnerTextAsync()).Trim();
        await stdout.WriteLineAsync($"Target: {journal} | {questionDate} | {question}");
        await stdout.WriteLineAsync($"Response length: {response.Length} characters");

        await card.GetByAltText("Answer Question").ClickAsync();
        var editor = page.GetByTestId("responseInput");
        await editor.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        if (!(await page.Locator("body").InnerTextAsync()).Contains(question, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Question text changed before saving. No entry was changed.");
        }
        var entryDateValue = await page.Locator("#entryDateInput").InputValueAsync();
        var entryDate = DateOnly.ParseExact(entryDateValue[..10], "MM/dd/yyyy", CultureInfo.InvariantCulture);
        var markdownPlan = QeepsakeMarkdownWriter.Prepare(
            markdownRoot, journal, questionId, questionDate, question, response, entryDate, title, photoPath);
        await stdout.WriteLineAsync($"Markdown target: {markdownPlan.Path}");
        if (CommandHelpers.HasOption(args, "--dry-run"))
        {
            await stdout.WriteLineAsync("Dry run: no entry changed.");
            return 0;
        }

        await editor.FillAsync(response);
        var saveButton = page.GetByTestId("saveButton");
        if (await saveButton.CountAsync() != 1)
        {
            throw new InvalidOperationException("Journal entry save button was not found. No entry was changed.");
        }
        await saveButton.ClickAsync();
        await page.WaitForTimeoutAsync(1200);

        await page.GotoAsync(journalUrl);
        await page.WaitForTimeoutAsync(1200);
        var prefix = Regex.Replace(response[..Math.Min(response.Length, 70)], @"\s+", " ");
        var matchingEntryIds = new List<string>();
        foreach (var savedCard in await page.Locator("[data-testid^='journalEntry-']").AllAsync())
        {
            var savedQuestionLocator = savedCard.GetByTestId("journalEntryQuestion");
            if (await savedQuestionLocator.CountAsync() != 1)
            {
                continue;
            }
            var savedQuestion = (await savedQuestionLocator.InnerTextAsync()).Trim();
            if (savedQuestion != question)
            {
                continue;
            }
            var savedResponseLocator = savedCard.GetByTestId("response");
            if (await savedResponseLocator.CountAsync() != 1)
            {
                continue;
            }
            var savedResponse = Regex.Replace(await savedResponseLocator.InnerTextAsync(), @"\s+", " ");
            var savedDateText = (await savedCard.GetByTestId("journalEntryDate").InnerTextAsync()).Trim();
            var sameDate = DateOnly.TryParse(savedDateText, CultureInfo.InvariantCulture, DateTimeStyles.None, out var savedDate)
                && savedDate == entryDate;
            if (savedResponse.Contains(prefix, StringComparison.Ordinal) && sameDate)
            {
                var id = await savedCard.GetAttributeAsync("id");
                if (!string.IsNullOrWhiteSpace(id))
                {
                    matchingEntryIds.Add(id);
                }
            }
        }
        if (matchingEntryIds.Count != 1)
        {
            await stdout.WriteLineAsync($"Save was submitted, but {matchingEntryIds.Count} matching entries were found; the new entry was not verified. Do not retry blindly.");
            return 4;
        }
        var savedEntryId = matchingEntryIds[0];
        var verifiedCard = page.GetByTestId($"journalEntry-{savedEntryId}");
        await verifiedCard.GetByTestId("editEntryLink").ClickAsync();
        var savedEditor = page.GetByTestId("responseInput");
        await savedEditor.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        if ((await savedEditor.InputValueAsync()).Trim() != response)
        {
            await stdout.WriteLineAsync($"Entry {savedEntryId} exists, but its full saved answer differs. Inspect before retrying.");
            return 4;
        }
        await page.GotoAsync(journalUrl);
        await page.WaitForTimeoutAsync(1000);
        await stdout.WriteLineAsync($"Saved and verified in {journal}'s Qeepsake journal (entry {savedEntryId}).");
        if (!string.IsNullOrWhiteSpace(photoPath))
        {
            try
            {
                if (!await AttachPhotoToEntryAsync(page, journalUrl, savedEntryId, photoPath, stdout))
                {
                    await stdout.WriteLineAsync("Text saved, but the photo was not verified. Use attach-photo on this entry after inspecting it.");
                    return 6;
                }
            }
            catch (Exception ex)
            {
                await stdout.WriteLineAsync($"Text saved, but photo attachment failed: {ex.Message}. Inspect entry {savedEntryId} before retrying.");
                return 6;
            }
        }
        try
        {
            QeepsakeMarkdownWriter.Save(markdownPlan);
        }
        catch (Exception ex)
        {
            await stdout.WriteLineAsync($"Qeepsake was saved, but the Markdown copy failed: {ex.Message}. Do not retry the Qeepsake submission.");
            return 5;
        }
        await stdout.WriteLineAsync($"Markdown copy saved: {markdownPlan.Path}");
        return 0;
    }

    private static async Task<int> EditAnswerAsync(string[] args, TextWriter stdout)
    {
        var journal = CommandHelpers.GetRequiredOptionValue(args, "--journal");
        var entryId = CommandHelpers.GetRequiredOptionValue(args, "--entry-id");
        var questionId = CommandHelpers.GetRequiredOptionValue(args, "--question-id");
        var oldFile = CommandHelpers.GetRequiredOptionValue(args, "--old-response-file");
        var responseFile = CommandHelpers.GetRequiredOptionValue(args, "--response-file");
        var markdownRoot = CommandHelpers.GetOptionValue(args, "--markdown-root")
            ?? Environment.GetEnvironmentVariable("QEEPSAKE_MARKDOWN_ROOT")
            ?? throw new InvalidOperationException("Set --markdown-root or QEEPSAKE_MARKDOWN_ROOT.");
        if (!long.TryParse(entryId, out var parsedEntryId) || parsedEntryId <= 0 ||
            !long.TryParse(questionId, out var parsedQuestionId) || parsedQuestionId <= 0)
        {
            throw new InvalidOperationException("--entry-id and --question-id must be positive numbers.");
        }
        var oldResponse = (await File.ReadAllTextAsync(oldFile)).Trim();
        var newResponse = (await File.ReadAllTextAsync(responseFile)).Trim();
        var markdownPlan = QeepsakeMarkdownWriter.PrepareReplacement(
            markdownRoot, journal, questionId, oldResponse, newResponse);

        using var playwright = await Playwright.CreateAsync();
        await using var context = await OpenContextAsync(playwright);
        var page = await OpenHomeAsync(context);
        if (await page.GetByPlaceholder("Password").IsVisibleAsync())
        {
            await stdout.WriteLineAsync("Sign-in required. No entry changed.");
            return 3;
        }
        var journalHref = await page.GetByRole(AriaRole.Link, new() { Name = journal, Exact = true })
            .GetAttributeAsync("href");
        if (string.IsNullOrWhiteSpace(journalHref))
        {
            throw new InvalidOperationException($"Journal not found: {journal}.");
        }
        await page.GotoAsync(new Uri(new Uri(page.Url), journalHref).ToString());
        var journalUrl = page.Url;
        await page.WaitForTimeoutAsync(1000);
        var card = page.GetByTestId($"journalEntry-{entryId}");
        if (await card.CountAsync() != 1)
        {
            throw new InvalidOperationException("Entry was not found in the requested journal.");
        }
        var question = (await card.GetByTestId("journalEntryQuestion").InnerTextAsync()).Trim();
        var hadPhoto = await card.GetByTestId("journalEntryImage").CountAsync() > 0;
        await card.GetByTestId("editEntryLink").ClickAsync();
        var editor = page.GetByTestId("responseInput");
        await editor.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        if ((await editor.InputValueAsync()).Trim() != oldResponse ||
            (await page.GetByTestId("questionText").InputValueAsync()).Trim() != question)
        {
            await stdout.WriteLineAsync("Saved answer or question differs from the expected text. No entry changed.");
            return 3;
        }
        await stdout.WriteLineAsync($"Target: {journal} | entry {entryId} | question {questionId} | {question}");
        await stdout.WriteLineAsync($"Markdown target: {markdownPlan.Path}");
        if (CommandHelpers.HasOption(args, "--dry-run"))
        {
            await stdout.WriteLineAsync("Dry run: no entry changed.");
            return 0;
        }
        await editor.FillAsync(newResponse);
        var doneButton = page.Locator("button").Filter(new LocatorFilterOptions { HasText = "DONE" });
        if (await doneButton.CountAsync() != 1)
        {
            throw new InvalidOperationException("Could not identify one DONE button. No entry changed.");
        }
        await doneButton.ClickAsync();
        await page.WaitForTimeoutAsync(1500);
        await page.GotoAsync(journalUrl);
        await page.WaitForTimeoutAsync(1000);
        card = page.GetByTestId($"journalEntry-{entryId}");
        if (await card.CountAsync() != 1 ||
            (hadPhoto && !await VerifyEntryImageAsync(card)))
        {
            await stdout.WriteLineAsync("Edit was submitted, but the entry or existing photo was not verified. Inspect before retrying.");
            return 4;
        }
        await card.GetByTestId("editEntryLink").ClickAsync();
        await page.GetByTestId("responseInput").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        if ((await page.GetByTestId("responseInput").InputValueAsync()).Trim() != newResponse)
        {
            await stdout.WriteLineAsync("Edit was submitted, but the full saved answer did not match. Inspect before retrying.");
            return 4;
        }
        await stdout.WriteLineAsync(hadPhoto
            ? "Updated answer verified in Qeepsake; existing photo is intact."
            : "Updated answer verified in Qeepsake.");
        try
        {
            QeepsakeMarkdownWriter.Save(markdownPlan);
        }
        catch (Exception ex)
        {
            await stdout.WriteLineAsync($"Qeepsake edit succeeded, but Markdown update failed: {ex.Message}. Do not repeat the Qeepsake edit blindly.");
            return 5;
        }
        await stdout.WriteLineAsync($"Markdown answer updated: {markdownPlan.Path}");
        return 0;
    }

    private static async Task<int> AttachPhotoAsync(string[] args, TextWriter stdout)
    {
        var journal = CommandHelpers.GetRequiredOptionValue(args, "--journal");
        var entryId = CommandHelpers.GetRequiredOptionValue(args, "--entry-id");
        var photo = CommandHelpers.GetRequiredOptionValue(args, "--photo");
        if (!long.TryParse(entryId, out var parsedId) || parsedId <= 0 || !File.Exists(photo))
        {
            throw new InvalidOperationException("A valid --entry-id and existing --photo are required.");
        }
        using var playwright = await Playwright.CreateAsync();
        await using var context = await OpenContextAsync(playwright);
        var page = await OpenHomeAsync(context);
        if (await page.GetByPlaceholder("Password").IsVisibleAsync())
        {
            await stdout.WriteLineAsync("Sign-in required. No entry changed.");
            return 3;
        }
        var journalHref = await page.GetByRole(AriaRole.Link, new() { Name = journal, Exact = true }).GetAttributeAsync("href");
        if (string.IsNullOrWhiteSpace(journalHref))
        {
            throw new InvalidOperationException($"Journal not found: {journal}.");
        }
        await page.GotoAsync(new Uri(new Uri(page.Url), journalHref).ToString());
        var journalUrl = page.Url;
        await page.WaitForTimeoutAsync(1000);
        if (!await AttachPhotoToEntryAsync(page, journalUrl, entryId, photo, stdout))
        {
            await stdout.WriteLineAsync("The photo was not verified on the saved entry. Inspect it before retrying.");
            return 4;
        }
        return 0;
    }

    private static async Task<bool> AttachPhotoToEntryAsync(
        IPage page, string journalUrl, string entryId, string photo, TextWriter stdout)
    {
        var card = page.GetByTestId($"journalEntry-{entryId}");
        if (await card.CountAsync() != 1)
        {
            throw new InvalidOperationException("Entry was not found in the requested journal.");
        }
        if (await card.GetByTestId("journalEntryImage").CountAsync() > 0)
        {
            var alreadyVerified = await VerifyEntryImageAsync(card);
            await stdout.WriteLineAsync(alreadyVerified
                ? $"Photo already visible on entry {entryId}; no duplicate attachment made."
                : $"Entry {entryId} has an image element, but the remote photo did not load.");
            return alreadyVerified;
        }

        await card.GetByTestId("editEntryLink").ClickAsync();
        await page.GetByTestId("responseInput").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        await page.Locator("#upload-media").SetInputFilesAsync(Path.GetFullPath(photo));
        var photoEditorSave = page.Locator("button[data-test='MainBarButtonExport']");
        await photoEditorSave.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        await photoEditorSave.ClickAsync();
        await photoEditorSave.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden });
        await page.Locator("img[src^='data:image/']").First.WaitForAsync(
            new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        await page.WaitForTimeoutAsync(3000);
        var doneButton = page.Locator("button").Filter(new LocatorFilterOptions { HasText = "DONE" });
        if (await doneButton.CountAsync() != 1)
        {
            throw new InvalidOperationException("Could not identify one DONE button; entry was not saved.");
        }
        await doneButton.ClickAsync();
        await page.WaitForTimeoutAsync(1500);
        await page.GotoAsync(journalUrl);
        await page.WaitForTimeoutAsync(1000);
        card = page.GetByTestId($"journalEntry-{entryId}");
        if (await card.CountAsync() != 1 || !await VerifyEntryImageAsync(card))
        {
            return false;
        }
        await stdout.WriteLineAsync($"Photo verified on saved Qeepsake entry {entryId}.");
        return true;
    }

    private static async Task<bool> VerifyEntryImageAsync(ILocator card)
    {
        var image = card.GetByTestId("journalEntryImage");
        if (await image.CountAsync() != 1)
        {
            return false;
        }
        await image.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        var src = await image.GetAttributeAsync("src");
        if (src?.StartsWith("https://", StringComparison.Ordinal) != true)
        {
            return false;
        }
        await image.Page.WaitForTimeoutAsync(1000);
        return await image.EvaluateAsync<bool>("el => el.complete && el.naturalWidth > 0");
    }

    private static async Task<int> MarkdownAsync(string[] args, TextWriter stdout)
    {
        var journal = CommandHelpers.GetRequiredOptionValue(args, "--journal");
        var questionId = CommandHelpers.GetRequiredOptionValue(args, "--question-id");
        var questionFile = CommandHelpers.GetRequiredOptionValue(args, "--question-file");
        var questionDate = CommandHelpers.GetRequiredOptionValue(args, "--question-date");
        var entryDateValue = CommandHelpers.GetRequiredOptionValue(args, "--entry-date");
        var responseFile = CommandHelpers.GetRequiredOptionValue(args, "--response-file");
        var markdownRoot = CommandHelpers.GetOptionValue(args, "--markdown-root")
            ?? Environment.GetEnvironmentVariable("QEEPSAKE_MARKDOWN_ROOT")
            ?? throw new InvalidOperationException("Set --markdown-root or QEEPSAKE_MARKDOWN_ROOT.");
        if (!long.TryParse(questionId, out var parsedId) || parsedId <= 0)
        {
            throw new InvalidOperationException("--question-id must be a positive number.");
        }
        var entryDate = DateOnly.ParseExact(entryDateValue, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var question = (await File.ReadAllTextAsync(questionFile)).Trim();
        var response = (await File.ReadAllTextAsync(responseFile)).Trim();
        if (question.Length == 0 || response.Length == 0)
        {
            throw new InvalidOperationException("Question and response files must not be empty.");
        }
        var plan = QeepsakeMarkdownWriter.Prepare(
            markdownRoot, journal, questionId, questionDate, question, response, entryDate,
            CommandHelpers.GetOptionValue(args, "--title"), CommandHelpers.GetOptionValue(args, "--photo"));
        await stdout.WriteLineAsync($"Markdown target: {plan.Path}");
        if (CommandHelpers.HasOption(args, "--dry-run"))
        {
            await stdout.WriteLineAsync("Dry run: no file changed.");
            return 0;
        }
        QeepsakeMarkdownWriter.Save(plan);
        await stdout.WriteLineAsync("Markdown copy saved. This command did not change Qeepsake.");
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
