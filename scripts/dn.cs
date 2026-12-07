#!/usr/bin/env -S dotnet --

if (args.Contains("--help") || args.Contains("-h"))
{
    Console.WriteLine("Usage: dn");
    Console.WriteLine("Open today's planner entry in Emacs.");
    return;
}

var plannerPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "git", "projects", "planner", $"{DateTime.Now:MM-dd}.org");
await RunAsync("emacsclient", "-t", "-a", "", plannerPath);

static async Task RunAsync(string command, params string[] arguments)
{
    using var process = new System.Diagnostics.Process { StartInfo = new System.Diagnostics.ProcessStartInfo { FileName = command, UseShellExecute = false } };
    foreach (var argument in arguments) process.StartInfo.ArgumentList.Add(argument);
    if (!process.Start()) throw new InvalidOperationException($"Could not start {command}");
    await process.WaitForExitAsync();
    Environment.Exit(process.ExitCode);
}
