#!/usr/bin/env -S dotnet --

if (args.Contains("--help") || args.Contains("-h"))
{
    Console.WriteLine("Usage: dispatch [arguments]");
    Console.WriteLine("Runs: dotnet run --project src/Ace.Tools.Cli -- linear dispatch-next [arguments]");
    return;
}

var repoRoot = FindRepoRoot();
var forwarded = new[] { "run", "--project", Path.Combine(repoRoot, "src", "Ace.Tools.Cli"), "--", "linear", "dispatch-next" }.Concat(args).ToArray();
using var process = new System.Diagnostics.Process { StartInfo = new System.Diagnostics.ProcessStartInfo { FileName = "dotnet", WorkingDirectory = repoRoot, UseShellExecute = false } };
foreach (var argument in forwarded) process.StartInfo.ArgumentList.Add(argument);
if (!process.Start()) throw new InvalidOperationException("Could not start dotnet");
await process.WaitForExitAsync();
Environment.Exit(process.ExitCode);

static string FindRepoRoot()
{
    var current = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (current is not null)
    {
        if (File.Exists(Path.Combine(current.FullName, "Ace.Tools.slnx"))) return current.FullName;
        current = current.Parent;
    }
    throw new DirectoryNotFoundException("Could not locate repository root.");
}
