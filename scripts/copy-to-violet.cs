#!/usr/bin/env -S dotnet --

using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

const string defaultSource = "/media/acestus/INFUSE1";
const string defaultHost = "violet";
const string defaultDestination = "/media/violet/movies01";
string sourcePath = defaultSource;
string destinationHost = defaultHost;
string destinationPath = defaultDestination;
bool dryRun = false;
bool deleteExtra = false;
string[] folders = ["adult", "infuse01"];
bool serviceStopped = false;

if (args.Contains("--help") || args.Contains("-h"))
{
    Console.WriteLine("Usage: sync-violet [--dry-run] [--delete-extra]");
    Console.WriteLine("       [--source=PATH] [--host=HOST] [--destination=PATH]");
    Environment.Exit(0);
}

foreach (var argument in args)
{
    switch (argument)
    {
        case "--dry-run":
            dryRun = true;
            break;
        case "--delete-extra":
            deleteExtra = true;
            break;
        default:
            if (argument.StartsWith("--source="))
            {
                sourcePath = argument["--source=".Length..];
            }
            else if (argument.StartsWith("--host="))
            {
                destinationHost = argument["--host=".Length..];
            }
            else if (argument.StartsWith("--destination="))
            {
                destinationPath = argument["--destination=".Length..];
            }
            else
            {
                throw new ArgumentException($"Unknown argument: {argument}");
            }
            break;
    }
}

var totalSteps = folders.Length + 5;

async Task<CommandResult> RunCommandAsync(
    string command,
    IEnumerable<string> commandArguments,
    Action<string>? outputHandler = null)
{
    var startInfo = new ProcessStartInfo
    {
        FileName = command,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
        CreateNoWindow = true
    };

    foreach (var argument in commandArguments)
    {
        startInfo.ArgumentList.Add(argument);
    }

    using var process = new Process { StartInfo = startInfo };
    var standardOutput = new StringBuilder();
    var standardError = new StringBuilder();

    process.OutputDataReceived += (_, eventArgs) =>
    {
        if (eventArgs.Data is null)
        {
            return;
        }

        standardOutput.AppendLine(eventArgs.Data);
        outputHandler?.Invoke(eventArgs.Data);
    };
    process.ErrorDataReceived += (_, eventArgs) =>
    {
        if (eventArgs.Data is null)
        {
            return;
        }

        standardError.AppendLine(eventArgs.Data);
        outputHandler?.Invoke(eventArgs.Data);
    };

    if (!process.Start())
    {
        throw new InvalidOperationException($"Could not start {command}");
    }

    process.BeginOutputReadLine();
    process.BeginErrorReadLine();
    await process.WaitForExitAsync();
    process.WaitForExit();

    return new CommandResult(
        process.ExitCode,
        standardOutput.ToString(),
        standardError.ToString());
}

async Task RunSshCheckedAsync(string remoteCommand)
{
    var result = await RunCommandAsync(
        "ssh",
        ["-o", "ConnectTimeout=10", "-o", "BatchMode=yes", destinationHost, remoteCommand]);

    if (result.ExitCode != 0)
    {
        throw new InvalidOperationException($"SSH command failed: {remoteCommand}");
    }
}

static string ProgressBar(int percent, int width = 30)
{
    var filled = Math.Clamp(percent, 0, 100) * width / 100;
    return new string('#', filled) + new string('-', width - filled);
}

async Task SyncFolderAsync(string folder, int number)
{
    var source = $"{sourcePath}/{folder}/";
    var destination = $"{destinationHost}:{destinationPath}/{folder}/";
    var commandArguments = new List<string>
    {
        "-rlt",
        "--human-readable",
        "--info=progress2",
        "--no-inc-recursive",
        "--partial",
        "--update",
        "--no-owner",
        "--no-group",
        "--exclude=.DS_Store",
        "--exclude=Thumbs.db",
        "--exclude=desktop.ini",
        "--exclude=**/*.parts",
        "--exclude=**/.*parts",
        "--exclude=**/*.tmp",
        "--exclude=**/*.temp"
    };

    if (dryRun)
    {
        commandArguments.Add("--dry-run");
    }
    if (deleteExtra)
    {
        commandArguments.Add("--delete");
        commandArguments.Add("--delete-excluded");
    }

    commandArguments.Add(source);
    commandArguments.Add(destination);

    Console.WriteLine($"[{number}/{totalSteps}] Syncing {folder}");
    Console.WriteLine($"      {source} -> {destination}");

    var errors = new List<string>();
    var progressPattern = new Regex(@"(?<percent>\d{1,3})%.*?(?<details>\d+(?:\.\d+)?\s*[kMGTP]?B/s.*)?$", RegexOptions.Compiled);
    var lastProgress = -1;
    var transferredFiles = -1;

    var result = await RunCommandAsync("rsync", commandArguments, line =>
    {
        var match = progressPattern.Match(line.Trim());
        var transferMatch = Regex.Match(line, @"xfr#(?<count>\d+)", RegexOptions.IgnoreCase);
        if (transferMatch.Success)
        {
            transferredFiles = int.Parse(transferMatch.Groups["count"].Value);
        }
        if (match.Success && int.TryParse(match.Groups["percent"].Value, out var percent))
        {
            if (percent != lastProgress)
            {
                lastProgress = percent;
                var details = match.Groups["details"].Value.Trim();
                Console.Write($"\r      [{ProgressBar(percent)}] {percent,3}% {details,-24}");
            }
        }
        else if (Regex.IsMatch(line, "rsync:|rsync error|failed|No such|Permission denied", RegexOptions.IgnoreCase))
        {
            errors.Add(line.Trim());
        }
    });

    if (result.ExitCode != 0)
    {
        if (lastProgress >= 0)
        {
            Console.WriteLine();
        }
        foreach (var error in errors.Distinct())
        {
            Console.WriteLine($"      ERROR: {error}");
        }

        throw new InvalidOperationException($"rsync failed for {folder} (exit code {result.ExitCode})");
    }

    if (transferredFiles == 0 || (lastProgress < 0 && errors.Count == 0))
    {
        Console.WriteLine("      [OK] No files needed updating");
    }
    else if (lastProgress >= 0)
    {
        Console.WriteLine();
    }
}

try
{
    Console.WriteLine("##### : sync-violet");
    Console.WriteLine($"Source:      {sourcePath}");
    Console.WriteLine($"Destination: {destinationHost}:{destinationPath}");
    if (dryRun)
    {
        Console.WriteLine("Mode:        dry run");
    }
    if (deleteExtra)
    {
        Console.WriteLine("Mode:        delete extras");
    }
    Console.WriteLine();

    Console.WriteLine($"[1/{totalSteps}] Checking local source");
    if (!Directory.Exists(sourcePath))
    {
        throw new DirectoryNotFoundException($"Source is not mounted or does not exist: {sourcePath}");
    }
    foreach (var folder in folders)
    {
        var folderPath = Path.Combine(sourcePath, folder);
        if (!Directory.Exists(folderPath))
        {
            throw new DirectoryNotFoundException($"Required source folder is missing: {folderPath}");
        }
    }
    Console.WriteLine("      [OK] Source and required folders are present");

    Console.WriteLine($"[2/{totalSteps}] Checking SSH connection");
    await RunSshCheckedAsync("true");
    Console.WriteLine($"      [OK] SSH connection to {destinationHost}");

    Console.WriteLine($"[3/{totalSteps}] Checking remote destination");
    foreach (var folder in folders)
    {
        await RunSshCheckedAsync($"test -d '{destinationPath}/{folder}'");
    }
    var mountResult = await RunCommandAsync(
        "ssh",
        ["-o", "ConnectTimeout=10", "-o", "BatchMode=yes", destinationHost,
            $"findmnt -T '{destinationPath}' -o SOURCE,FSTYPE,OPTIONS -n"]);
    if (mountResult.ExitCode != 0)
    {
        throw new InvalidOperationException($"Could not inspect remote mount: {destinationPath}");
    }
    Console.WriteLine("      [OK] Destination folders are present");
    Console.WriteLine($"      Mount: {mountResult.StandardOutput.Trim()}");

    Console.WriteLine($"[4/{totalSteps}] Stopping remote Samba service");
    await RunSshCheckedAsync("sudo systemctl stop smbd");
    serviceStopped = true;
    Console.WriteLine("      [OK] Samba stopped");

    await SyncFolderAsync(folders[0], 5);
    await SyncFolderAsync(folders[1], 6);
}
finally
{
    if (serviceStopped)
    {
        Console.WriteLine($"[7/{totalSteps}] Starting remote Samba service");
        await RunSshCheckedAsync("sudo systemctl start smbd");
        Console.WriteLine("      [OK] Samba started");
    }
}

Console.WriteLine();
Console.WriteLine("Sync completed successfully.");

record CommandResult(int ExitCode, string StandardOutput, string StandardError);
