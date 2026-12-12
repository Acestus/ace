#!/usr/bin/env -S dotnet --

using System.Diagnostics;
using System.Globalization;

var repoRoot = FindRepoRoot();
var workflowDb = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".acestus", "workflow.db");
var catalogDir = Path.Combine(repoRoot, ".catalog");
var catalogDb = Path.Combine(catalogDir, "assigned-work.db");

if (args.Contains("--help") || args.Contains("-h"))
{
    Console.WriteLine("Usage: planner-dayend.cs");
    Console.WriteLine("Publishes workflow changes, snapshots the local database, and prepares standup summary.");
    return;
}

Console.WriteLine("🌙 Planner Day-End Flow\n");
Console.WriteLine("🔵 Step 1: Publishing changes to Linear/Notion/GitHub...");
var publish = await RunAsync("dotnet", ["run", "--project", Path.Combine(repoRoot, "src", "Ace.Tools.Cli"), "--", "workflow", "end-my-day"], repoRoot);
if (publish != 0) { Console.Error.WriteLine("❌ Workflow end-my-day failed"); Environment.Exit(publish); }
Console.WriteLine("✅ Workflow end-my-day completed\n");

Console.WriteLine($"🔵 Step 2: Creating local snapshot at {catalogDb}...");
Directory.CreateDirectory(catalogDir);
if (File.Exists(workflowDb))
{
    File.Copy(workflowDb, catalogDb, true);
    Console.WriteLine($"✅ Snapshot created: {FormatSize(new FileInfo(catalogDb).Length)}");
}
else Console.WriteLine("⚠️  Could not create catalog snapshot (workflow DB may not exist yet)");
Console.WriteLine();

Console.WriteLine("🔵 Step 3: Preparing standup summary from local snapshot...");
var generated = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss UTC", CultureInfo.InvariantCulture);
var standup = string.Join(Environment.NewLine, [
    "# Standup Summary (from local snapshot)",
    $"Generated: {generated}",
    "",
    "## Work Completed Today",
    "- Pulling from local SQLite snapshot (.catalog/assigned-work.db)",
    "- Standup summary uses local data for deterministic results",
    "- No re-querying of live systems during day-end flow",
    "",
    "## Pending Actions",
    "- Linear comments: querying snapshot...",
    "- Notion pages: querying snapshot...",
    "- CRM syncs: querying snapshot...",
    "",
    "## Ready for Standup",
    "Use 'planner standup' to generate final summary from this snapshot",
    ""
]);
await File.WriteAllTextAsync(Path.Combine(catalogDir, "standup-summary.txt"), standup);
Console.WriteLine("✅ Standup summary template created\n");

Console.WriteLine("🔵 Step 4: Day-End Summary");
Console.WriteLine($"   🗄️  Workflow DB: {workflowDb} ({(File.Exists(workflowDb) ? FormatSize(new FileInfo(workflowDb).Length) : "N/A")})");
Console.WriteLine($"   📸 Catalog DB: {catalogDb} ({(File.Exists(catalogDb) ? FormatSize(new FileInfo(catalogDb).Length) : "N/A")})");
Console.WriteLine($"   📋 Standup summary: {Path.Combine(catalogDir, "standup-summary.txt")}\n");
Console.WriteLine("✅ Day-end flow complete!\n\nNext steps:");
Console.WriteLine($"   1. Review work in planner: {Path.Combine(repoRoot, "planner", $"{DateTime.Now:MM-dd}.org")}");
Console.WriteLine("   2. Run 'planner standup' to generate final summary");
Console.WriteLine("   3. Commit: git add -A && git commit -m 'Daily standup summary'");
Console.WriteLine("   4. Push: git push");

static string FindRepoRoot()
{
    var current = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (current is not null)
    {
        if (Directory.Exists(Path.Combine(current.FullName, "src", "Ace.Tools.Cli"))) return current.FullName;
        current = current.Parent;
    }
    throw new DirectoryNotFoundException("Could not locate repository root.");
}
static string FormatSize(long bytes) => bytes >= 1024 * 1024 ? $"{bytes / 1024d / 1024d:0.##} MB" : $"{bytes / 1024d:0.##} KB";
static async Task<int> RunAsync(string command, IEnumerable<string> arguments, string workingDirectory)
{
    using var process = new Process { StartInfo = new ProcessStartInfo { FileName = command, WorkingDirectory = workingDirectory, UseShellExecute = false } };
    foreach (var argument in arguments) process.StartInfo.ArgumentList.Add(argument);
    if (!process.Start()) return 1;
    await process.WaitForExitAsync();
    return process.ExitCode;
}
