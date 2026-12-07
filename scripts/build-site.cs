#!/usr/bin/env -S dotnet --

using System.Diagnostics;

var repoRoot = Directory.GetCurrentDirectory();
while (!Directory.Exists(Path.Combine(repoRoot, "web")) && Directory.GetParent(repoRoot) is { } parent)
    repoRoot = parent.FullName;

if (args.Contains("--help") || args.Contains("-h"))
{
    Console.WriteLine("Usage: build-site.cs");
    Console.WriteLine("Renders PlantUML diagrams, builds web assets with Bun, and runs Hugo.");
    return;
}

await RunAsync("dotnet", ["run", "--file", Path.Combine(repoRoot, "scripts", "render-plantuml.cs")], repoRoot);
await RunAsync("bun", ["run", "build"], Path.Combine(repoRoot, "web"));
await RunAsync("hugo", ["--source", repoRoot], repoRoot);

static async Task RunAsync(string command, IEnumerable<string> arguments, string workingDirectory)
{
    using var process = new Process
    {
        StartInfo = new ProcessStartInfo
        {
            FileName = command,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false
        }
    };
    foreach (var argument in arguments) process.StartInfo.ArgumentList.Add(argument);
    if (!process.Start()) throw new InvalidOperationException($"Could not start {command}");
    await process.WaitForExitAsync();
    if (process.ExitCode != 0) Environment.Exit(process.ExitCode);
}
