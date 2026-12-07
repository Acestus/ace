#!/usr/bin/env -S dotnet --

using System.Diagnostics;

var repoRoot = FindRepoRoot();
var sourceDir = Path.Combine(repoRoot, "assets", "plantuml");
var outputDir = Path.Combine(repoRoot, "static", "diagrams");

if (args.Contains("--help") || args.Contains("-h"))
{
    Console.WriteLine("Usage: render-plantuml.cs");
    Console.WriteLine("Renders assets/plantuml/*.puml to static/diagrams as SVG files.");
    return;
}

Directory.CreateDirectory(outputDir);
var diagrams = Directory.Exists(sourceDir)
    ? Directory.EnumerateFiles(sourceDir, "*.puml", SearchOption.AllDirectories).OrderBy(x => x).ToArray()
    : Array.Empty<string>();
if (diagrams.Length == 0)
{
    Console.WriteLine($"No PlantUML sources found in {sourceDir}");
    return;
}

foreach (var source in diagrams)
{
    var relative = Path.GetRelativePath(sourceDir, source);
    var targetDir = Path.Combine(outputDir, Path.GetDirectoryName(relative) ?? ".");
    Directory.CreateDirectory(targetDir);
    await RunAsync("plantuml", "-tsvg", "-o", targetDir, source);
}

static string FindRepoRoot()
{
    var current = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (current is not null)
    {
        if (Directory.Exists(Path.Combine(current.FullName, "assets", "plantuml"))) return current.FullName;
        current = current.Parent;
    }
    throw new DirectoryNotFoundException("Could not locate repository root.");
}

static async Task RunAsync(string command, params string[] arguments)
{
    using var process = new Process { StartInfo = new ProcessStartInfo { FileName = command, UseShellExecute = false } };
    foreach (var argument in arguments) process.StartInfo.ArgumentList.Add(argument);
    if (!process.Start()) throw new InvalidOperationException($"Could not start {command}");
    await process.WaitForExitAsync();
    if (process.ExitCode != 0) Environment.Exit(process.ExitCode);
}
