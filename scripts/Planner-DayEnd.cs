#!/usr/bin/env -S dotnet --

using System.Diagnostics;
using System.Globalization;

var noPublish = false;
var verbose = false;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--help": case "-h":
            Console.WriteLine("Usage: Planner-DayEnd.cs [-NoPublish] [-Verbose]");
            return;
        case "-NoPublish": case "--no-publish": noPublish = true; break;
        case "-Verbose": case "--verbose": verbose = true; break;
        default: throw new ArgumentException($"Unknown argument: {args[i]}");
    }
}

var repoRoot = FindRepoRoot();
var workflowDb = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".acestus", "workflow.db");
var catalogDir = Path.Combine(repoRoot, ".catalog");
var catalogDb = Path.Combine(catalogDir, "assigned-work.db");
Console.WriteLine("🌙 Planner Day-End Flow\n");
Console.WriteLine("🔵 Step 1: Publishing changes to Linear/Notion/GitHub...");
if (!noPublish)
{
    var result = await RunAsync("dotnet", ["run", "--project", Path.Combine(repoRoot, "src", "Ace.Tools.Cli"), "--", "workflow", "end-my-day"], repoRoot);
    if (result != 0) { Console.Error.WriteLine("❌ Workflow end-my-day failed"); Environment.Exit(result); }
    Console.WriteLine("✅ Workflow end-my-day completed");
}
else Console.WriteLine("⚠️  Skipping workflow end-my-day (--NoPublish)");
Console.WriteLine();

Console.WriteLine("🔵 Step 2: Creating local snapshot...");
Directory.CreateDirectory(catalogDir);
if (File.Exists(workflowDb))
{
    try { File.Copy(workflowDb, catalogDb, true); Console.WriteLine($"✅ Snapshot created: {FormatSize(new FileInfo(catalogDb).Length)}"); }
    catch (Exception ex) { Console.WriteLine($"⚠️  Could not create catalog snapshot: {ex.Message}"); }
}
else Console.WriteLine($"⚠️  Workflow database not found at {workflowDb}");
Console.WriteLine();

Console.WriteLine("🔵 Step 3: Preparing standup summary...");
var standup = string.Join(Environment.NewLine, [
   "# Standup Summary (from local snapshot)",
   $"Generated: {DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss UTC", CultureInfo.InvariantCulture)}",
   "",
   "## Work Completed Today",
   "- Using local SQLite snapshot (.catalog/assigned-work.db)",
   "- Deterministic results (no random re-querying of live systems)",
   "- Ready for standup generation",
   "",
   "## Pending Actions",
   "- Linear comments: (from local snapshot)",
   "- Notion pages: (from local snapshot)",
   "- CRM syncs: (from local snapshot)",
   "- Job search: (from local snapshot)",
   "",
   "## Ready for Next Step",
   "Run 'planner standup' to generate final summary from this snapshot",
   ""
]);
await File.WriteAllTextAsync(Path.Combine(catalogDir, "standup-summary.txt"), standup);
Console.WriteLine("✅ Standup summary template created\n");
Console.WriteLine("🔵 Step 4: Day-End Summary");
if (File.Exists(workflowDb)) Console.WriteLine($"ℹ️  Workflow DB: {workflowDb} ({FormatSize(new FileInfo(workflowDb).Length)})");
if (File.Exists(catalogDb)) Console.WriteLine($"ℹ️  Catalog DB: {catalogDb} ({FormatSize(new FileInfo(catalogDb).Length)})");
Console.WriteLine($"ℹ️  Standup summary: {Path.Combine(catalogDir, "standup-summary.txt")}\n");
Console.WriteLine("✅ Day-end flow complete!\n\nNext steps:");
Console.WriteLine($"   1. Review work in planner: {Path.Combine(repoRoot, "planner", $"{DateTime.Now:MM-dd}.org")}");
Console.WriteLine("   2. Run 'planner standup' to generate final summary");
Console.WriteLine("   3. Commit: git add -A && git commit -m 'Daily standup summary'");
Console.WriteLine("   4. Push: git push");
if (verbose) Console.WriteLine("\nDebug Info:\n  Catalog tables: (use .catalog/query.sql to inspect)");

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
