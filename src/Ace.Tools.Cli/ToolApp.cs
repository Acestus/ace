namespace Ace.Tools.Cli;

public static class ToolApp
{
    public static async Task<int> RunAsync(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        CancellationToken cancellationToken)
    {
        DotEnvLoader.LoadIfPresent();

        if (args.Length == 0 || IsHelpRequest(args))
        {
            PrintHelp(stdout);
            return 0;
        }

        if (args.Length > 1 && IsHelpRequest(args.Skip(1).ToArray()))
        {
            PrintCommandHelp(args[0], stdout);
            return 0;
        }

        return args[0] switch
        {
            "linear" => await LinearCommands.RunAsync(args.Skip(1).ToArray(), stdout, stderr, cancellationToken),
            "rounds" => await RoundsCommands.RunAsync(args.Skip(1).ToArray(), stdout, stderr, cancellationToken),
            "transcript" => await TranscriptCommands.RunAsync(args.Skip(1).ToArray(), stdout, stderr, cancellationToken),
            "github" => await GitHubCommands.RunAsync(args.Skip(1).ToArray(), stdout, stderr, cancellationToken),
            "lorcana" => await LorcanaCommands.RunAsync(args.Skip(1).ToArray(), stdout, stderr, cancellationToken),
            "qeepsake" => await QeepsakeCommands.RunAsync(args.Skip(1).ToArray(), stdout, stderr, cancellationToken),
            "legacy" => await LegacyCommands.RunAsync(args.Skip(1).ToArray(), stdout, stderr, cancellationToken),
            "workflow" => await WorkflowHandler.RunAsync(args.Skip(1).ToArray(), stdout, stderr),
            "content" => await ContentCommands.RunAsync(args.Skip(1).ToArray(), stdout, stderr),
            "jellyfin" => await JellyfinCommands.RunAsync(args.Skip(1).ToArray(), stdout, stderr, cancellationToken),
            "glinet" => await GlInetCommands.RunAsync(args[1..], stdout, stderr, cancellationToken),
            "dnsimple" => await DnsimpleCommands.RunAsync(args[1..], stdout, stderr, cancellationToken),
            "lifetime" => await LifetimeCommands.RunAsync(args[1..], stdout, stderr, cancellationToken),
            "nextcloud" => await NextcloudCommands.RunAsync(args[1..], stdout, stderr, cancellationToken),
            "backup" => await BackupCommands.RunAsync(args[1..], stdout, stderr, cancellationToken),
            _ => UnknownCommand(args[0], stderr)
        };
    }

    private static bool IsHelpRequest(string[] args) => args.Length > 0 && args[0] is "help" or "--help" or "-h";

    private static void PrintHelp(TextWriter stdout)
    {
        stdout.WriteLine("Ace.Tools.Cli");
        stdout.WriteLine();
        stdout.WriteLine("USAGE");
        stdout.WriteLine("  linear get-issue --key <KEY>");
        stdout.WriteLine("  linear search [--state <state>] [--label <label>] [--max <n>]");
        stdout.WriteLine("  linear set-flow --key <KEY> --flow <queue|active|waiting|done> [--transition]");
        stdout.WriteLine("  linear comment --key <KEY> --comment <text>");
        stdout.WriteLine("  linear create-issue --team <TEAM> --title <title> [--label <label>] [--priority <1-4>]");
        stdout.WriteLine("  linear dispatch-next [--activate] [--json]");
        stdout.WriteLine("  rounds start --lane <1-5> [--key <KEY>]");
        stdout.WriteLine("  rounds transition --lane <1-5> --flow <done|waiting|blocked|park>");
        stdout.WriteLine("  rounds clear-lane --lane <1-5>");
        stdout.WriteLine("  rounds status");
        stdout.WriteLine("  transcript sync [--since <YYYY-MM-DD>] [--db <path>] [--session-store <path>]");
        stdout.WriteLine("  transcript show-ticket --key <KEY> [--limit <n>] [--db <path>]");
        stdout.WriteLine("  transcript save (--key <KEY>|--lane <1-5>) [--date <YYYY-MM-DD>] [--dry-run]");
        stdout.WriteLine("  github issues [gh issue args...]");
        stdout.WriteLine("  github prs [gh pr args...]");
        stdout.WriteLine("  github review-pr [args...]");
        stdout.WriteLine("  github daily-summary [args...]");
        stdout.WriteLine("  lorcana scrape <lorcanaplayer-url> [--set <name>] [--output <path>]");
        stdout.WriteLine("  qeepsake login|status|inspect|next|questions|entries|answer|edit-answer|attach-photo|markdown");
        stdout.WriteLine("  content init|health|idea|icahn|draft|distribute|self-test");
        stdout.WriteLine("  jellyfin status|libraries|scan|search|tag|collection");
        stdout.WriteLine("  glinet status");
        stdout.WriteLine("  dnsimple whoami|accounts|zones|records");
        stdout.WriteLine("  lifetime availability|book|workout");
        stdout.WriteLine("  nextcloud status|maintenance|snapshot");
        stdout.WriteLine("  backup mac-sd|snapshot-sd|nextcloud|upload|list|show|rehydrate|download");
        stdout.WriteLine("  legacy invoke --command <exe> -- [args...]");
        stdout.WriteLine("  workflow init-db|start-my-day|end-my-day|dispatch|standup|status");
        stdout.WriteLine();
        stdout.WriteLine("NOTES");
        stdout.WriteLine("  SQLite state:  ~/.ace/rounds.db  (survives reboots)");
        stdout.WriteLine("  Config:        .env in repo root  (auto-loaded)");
    }

    private static void PrintCommandHelp(string command, TextWriter stdout)
    {
        switch (command)
        {
            case "linear":
                stdout.WriteLine("linear — Linear issue management");
                stdout.WriteLine();
                stdout.WriteLine("SUBCOMMANDS");
                stdout.WriteLine("  get-issue       Fetch a single issue by key");
                stdout.WriteLine("  search          Search issues by state, label, or text");
                stdout.WriteLine("  set-flow        Transition issue to a flow state");
                stdout.WriteLine("  comment         Post a comment to an issue");
                stdout.WriteLine("  create-issue    Create a new Linear issue");
                stdout.WriteLine("  plan-issue      Draft a local user story + plan (no ticket created yet)");
                stdout.WriteLine("  create-issue-from-draft  Promote a plan-issue draft into a real Linear issue");
                stdout.WriteLine("  create-stub     Create the local issue stub file for an existing Linear key");
                stdout.WriteLine("  create-project  Create a new Linear project");
                stdout.WriteLine("  dispatch-next   Claim and activate the next unclaimed issue");
                stdout.WriteLine();
                stdout.WriteLine("EXAMPLES");
                stdout.WriteLine("  linear get-issue --key ACE-42");
                stdout.WriteLine("  linear search --state \"In Progress\"");
                stdout.WriteLine("  linear set-flow --key ACE-42 --flow done");
                stdout.WriteLine("  linear dispatch-next --activate --json");
                stdout.WriteLine("  linear create-issue-from-draft --draft issues/_drafts/my-idea.md");
                return;
            case "rounds":
                stdout.WriteLine("rounds — Work session lane management");
                stdout.WriteLine();
                stdout.WriteLine("SUBCOMMANDS");
                stdout.WriteLine("  start           Claim a lane and begin working a ticket");
                stdout.WriteLine("  transition      Move a ticket to done, waiting, blocked, or park");
                stdout.WriteLine("  clear-lane      Release a lane without transitioning the ticket");
                stdout.WriteLine("  status          Show all active lane claims");
                stdout.WriteLine();
                stdout.WriteLine("EXAMPLES");
                stdout.WriteLine("  rounds start --lane 1");
                stdout.WriteLine("  rounds start --lane 2 --key ACE-42");
                stdout.WriteLine("  rounds transition --lane 1 --flow done");
                stdout.WriteLine("  rounds status");
                stdout.WriteLine();
                stdout.WriteLine("NOTES");
                stdout.WriteLine("  Claims persist in ~/.ace/rounds.db. Stale claims (>4h) are auto-expired.");
                stdout.WriteLine("  WIP limit: 5 (one active ticket per lane).");
                return;
            case "github":
                stdout.WriteLine("github — GitHub operations via gh CLI");
                stdout.WriteLine();
                stdout.WriteLine("SUBCOMMANDS");
                stdout.WriteLine("  issues          List or view issues");
                stdout.WriteLine("  prs             List or view pull requests");
                stdout.WriteLine("  review-pr       Review a PR with automated checklist");
                stdout.WriteLine("  daily-summary   Generate yesterday's merged/opened PR digest");
                stdout.WriteLine();
                stdout.WriteLine("EXAMPLES");
                stdout.WriteLine("  github issues list --repo owner/repo");
                stdout.WriteLine("  github prs view 42 --repo owner/repo");
                stdout.WriteLine("  github review-pr --pr 42 --repo owner/repo");
                return;
            case "transcript":
                TranscriptCommands.PrintHelp(stdout);
                return;
            case "lorcana":
                LorcanaCommands.PrintHelp(stdout);
                return;
            case "qeepsake":
                QeepsakeCommands.PrintHelp(stdout);
                return;
            case "legacy":
                stdout.WriteLine("legacy — Run legacy scripts");
                stdout.WriteLine();
                stdout.WriteLine("EXAMPLES");
                stdout.WriteLine("  legacy invoke --command python3 -- scripts/my_script.py --key ACE-42");
                return;
            case "workflow":
                stdout.WriteLine("workflow — Local SQLite-backed daily workflow (~/.acestus/workflow.db)");
                stdout.WriteLine();
                stdout.WriteLine("SUBCOMMANDS");
                stdout.WriteLine("  init-db         Initialize the workflow database");
                stdout.WriteLine("  start-my-day    Refresh dashboard from local database");
                stdout.WriteLine("  end-my-day      Sync pending changes, show close-out summary");
                stdout.WriteLine("  dispatch        Assign next ticket to a lane");
                stdout.WriteLine("  standup         Generate a standup summary");
                stdout.WriteLine("  status          Show workflow database status");
                stdout.WriteLine();
                stdout.WriteLine("EXAMPLES");
                stdout.WriteLine("  workflow end-my-day");
                stdout.WriteLine("  workflow standup");
                return;
            case "jellyfin":
                JellyfinCommands.PrintHelp(stdout);
                return;
            case "glinet":
                GlInetCommands.PrintHelp(stdout);
                return;
            case "dnsimple":
                DnsimpleCommands.PrintHelp(stdout);
                return;
            case "lifetime":
                LifetimeCommands.PrintHelp(stdout);
                return;
            case "nextcloud":
                NextcloudCommands.PrintHelp(stdout);
                return;
            case "backup":
                BackupCommands.PrintHelp(stdout);
                return;
            case "content":
                stdout.WriteLine("Practical Cloud Systems Content Commands");
                stdout.WriteLine("Initialize file-driven content workspace:");
                stdout.WriteLine("  content init");
                stdout.WriteLine("Capture content ideas:");
                stdout.WriteLine("  content idea add --title <title> [--pillar <pillar>] [--viewer <viewer>]");
                stdout.WriteLine("Score ideas using Shane Hummus-style Icahn validation signals:");
                stdout.WriteLine("  content icahn score --id <pcs-001> --views <n> --subs <n> --demand 1-10 --pain 1-10 --content-signal 1-10 --packaging-upside 1-10 --monetization 1-10 --repurposing 1-10");
                stdout.WriteLine("Create article/video/newsletter/social drafts:");
                stdout.WriteLine("  content draft --id <pcs-001>");
                stdout.WriteLine("Record distribution activity:");
                stdout.WriteLine("  content distribute --id <pcs-001> --channel <channel>");
                return;
            default:
                PrintHelp(stdout);
                return;
        }
    }

    private static int UnknownCommand(string command, TextWriter stderr)
    {
        stderr.WriteLine($"❌ Unknown command: {command}");
        return 2;
    }

}
