#!/usr/bin/env -S dotnet --

using System.Diagnostics;

var repoRoot = FindRepoRoot();
var apiDir = Path.Combine(repoRoot, "src", "Ace.Crm.Api");
var webDir = Path.Combine(repoRoot, "web", "wwwroot");
var stateDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "ace-crm-local");
var dataDir = Path.Combine(stateDir, "azurite");
var pidFile = Path.Combine(stateDir, "pids");
var funcPort = Environment.GetEnvironmentVariable("FUNC_PORT") ?? "7071";
var webPort = Environment.GetEnvironmentVariable("WEB_PORT") ?? "8080";

if (args.Contains("--help") || args.Contains("-h"))
{
    Console.WriteLine("Usage: crm-local.cs [stop]");
    Console.WriteLine("Starts Azurite, the Azure Functions host, and a static web server.");
    Console.WriteLine("State is stored under ~/.cache/ace-crm-local.");
    return;
}

if (args.Length > 0 && args[0].Equals("stop", StringComparison.OrdinalIgnoreCase))
{
    StopProcesses(pidFile);
    Console.WriteLine("Stopped.");
    return;
}
if (File.Exists(pidFile))
{
    Console.Error.WriteLine("Already running (or stale pidfile). Run 'crm-local.cs stop' first.");
    Environment.Exit(1);
}

RequireCommand("azurite", "azurite not found. Run: npm install -g azurite");
RequireCommand("func", "func (Azure Functions Core Tools) not found.");
if (!await RunCheckAsync("az", "account", "show"))
{
    Console.Error.WriteLine("Not logged in. Run: az login");
    Environment.Exit(1);
}

Directory.CreateDirectory(dataDir);
Directory.CreateDirectory(stateDir);
var pids = new List<int>();
File.WriteAllLines(pidFile, []);

Console.WriteLine("Starting Azurite (local runtime storage only)...");
pids.Add(Start("azurite", ["--silent", "--location", dataDir], Directory.GetCurrentDirectory()));
File.WriteAllLines(pidFile, pids.Select(x => x.ToString()));
await Task.Delay(2000);

Console.WriteLine($"Starting Functions host on :{funcPort} (real Table Storage via az login)...");
pids.Add(Start("func", ["start", "--port", funcPort], apiDir));
File.WriteAllLines(pidFile, pids.Select(x => x.ToString()));
await Task.Delay(5000);

Console.WriteLine($"Starting static file server on :{webPort} for web/wwwroot...");
pids.Add(Start("python3", ["-m", "http.server", webPort], webDir));
File.WriteAllLines(pidFile, pids.Select(x => x.ToString()));

Console.WriteLine($"""

Ace CRM running locally:
  UI:  http://localhost:{webPort}/crm.html
  API: http://localhost:{funcPort}/api

Stop with: {Environment.ProcessPath} --file {Path.GetFullPath(Environment.GetCommandLineArgs()[0])} -- stop
""");

static string FindRepoRoot()
{
    var current = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (current is not null)
    {
        if (Directory.Exists(Path.Combine(current.FullName, "src", "Ace.Crm.Api"))) return current.FullName;
        current = current.Parent;
    }
    throw new DirectoryNotFoundException("Could not locate repository root.");
}

static void RequireCommand(string command, string message)
{
    if (!File.Exists("/usr/bin/" + command) && !File.Exists("/usr/local/bin/" + command) && !Environment.GetEnvironmentVariable("PATH")!.Split(Path.PathSeparator).Any(p => File.Exists(Path.Combine(p, command))))
    {
        Console.Error.WriteLine(message);
        Environment.Exit(1);
    }
}

static int Start(string command, IEnumerable<string> arguments, string workingDirectory)
{
    var info = new ProcessStartInfo { FileName = command, WorkingDirectory = workingDirectory, UseShellExecute = false };
    foreach (var argument in arguments) info.ArgumentList.Add(argument);
    using var process = Process.Start(info) ?? throw new InvalidOperationException($"Could not start {command}");
    return process.Id;
}

static void StopProcesses(string pidFile)
{
    if (!File.Exists(pidFile)) return;
    foreach (var text in File.ReadAllLines(pidFile))
    {
        if (int.TryParse(text, out var pid))
        {
            try { using var process = Process.GetProcessById(pid); if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
        }
    }
    File.Delete(pidFile);
}

static async Task<bool> RunCheckAsync(string command, params string[] arguments)
{
    var info = new ProcessStartInfo { FileName = command, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
    foreach (var argument in arguments) info.ArgumentList.Add(argument);
    try
    {
        using var process = Process.Start(info);
        if (process is null) return false;
        await process.WaitForExitAsync();
        return process.ExitCode == 0;
    }
    catch { return false; }
}
