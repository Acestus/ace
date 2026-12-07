using System.Diagnostics;

namespace Ace.Tools.Cli;

internal static class SyncVioletCommands
{
    private const string DefaultSource = "/media/acestus/INFUSE1";
    private const string DefaultHost = "violet";
    private const string DefaultDestination = "/media/violet/movies011";
    private static readonly string[] DefaultFolders = ["adult", "infuse01"];

    public static async Task<int> RunAsync(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        CancellationToken cancellationToken)
    {
        try
        {
            if (CommandHelpers.HasOption(args, "--help", "-h"))
            {
                PrintHelp(stdout);
                return 0;
            }

            var options = ParseOptions(args);
            await SyncAsync(options, stdout, stderr, cancellationToken);
            await stdout.WriteLineAsync("Sync completed successfully.");
            return 0;
        }
        catch (OperationCanceledException)
        {
            await stderr.WriteLineAsync("❌ Sync cancelled.");
            return 130;
        }
        catch (Exception exception)
        {
            await stderr.WriteLineAsync($"❌ Sync failed: {exception.Message}");
            return 1;
        }
    }

    public static void PrintHelp(TextWriter stdout)
    {
        stdout.WriteLine("sync-violet — resumable rsync transfer from Eleanor to Violet");
        stdout.WriteLine();
        stdout.WriteLine("USAGE");
        stdout.WriteLine("  sync-violet [options]");
        stdout.WriteLine();
        stdout.WriteLine("OPTIONS");
        stdout.WriteLine($"  --source <path>             Local Eleanor card mount (default: {DefaultSource})");
        stdout.WriteLine($"  --host <name>               Violet SSH host (default: {DefaultHost})");
        stdout.WriteLine($"  --destination <path>        Remote Violet card mount (default: {DefaultDestination})");
        stdout.WriteLine("  --retries <count>            Attempts per folder (default: 3)");
        stdout.WriteLine("  --retry-delay-seconds <n>    Initial retry delay, doubled after each failure (default: 30)");
        stdout.WriteLine("  --dry-run                    Show changes without copying");
        stdout.WriteLine("  --delete-extra              Remove destination files absent from Eleanor");
        stdout.WriteLine("  --help                      Show this help");
    }

    private static async Task SyncAsync(
        SyncOptions options,
        TextWriter stdout,
        TextWriter stderr,
        CancellationToken cancellationToken)
    {
        await stdout.WriteLineAsync("##### : sync-violet");
        await stdout.WriteLineAsync($"Source:      {options.SourcePath}");
        await stdout.WriteLineAsync($"Destination: {options.Host}:{options.DestinationPath}");
        await stdout.WriteLineAsync($"Retries:     {options.Retries} per folder");
        await stdout.WriteLineAsync();

        ValidateLocalSource(options);
        await CheckLocalMountAsync(options, cancellationToken);
        await CheckRemoteDestinationAsync(options, stdout, cancellationToken);

        var sambaStopped = false;
        Exception? transferError = null;
        try
        {
            if (options.DryRun)
            {
                await stdout.WriteLineAsync("Mode:        dry run; Samba will remain running.");
            }
            else
            {
                await RunSshCheckedAsync(options, "sudo systemctl stop smbd", "stop Samba", stdout, cancellationToken);
                sambaStopped = true;
            }

            foreach (var folder in DefaultFolders)
            {
                await SyncFolderWithRetryAsync(options, folder, stdout, stderr, cancellationToken);
            }
        }
        catch (Exception exception)
        {
            transferError = exception;
            throw;
        }
        finally
        {
            if (sambaStopped)
            {
                try
                {
                    await RunSshCheckedAsync(options, "sudo systemctl start smbd", "start Samba", stdout, cancellationToken);
                    await VerifySambaRunningAsync(options, stdout, cancellationToken);
                }
                catch (Exception exception)
                {
                    await HandleSambaFailureAsync(
                        $"Could not restart and verify Samba on {options.Host}: {exception.Message}",
                        exception,
                        transferError,
                        stderr);
                }
            }
            else
            {
                try
                {
                    await VerifySambaRunningAsync(options, stdout, cancellationToken);
                }
                catch (Exception exception)
                {
                    await HandleSambaFailureAsync(
                        $"Could not verify Samba on {options.Host}: {exception.Message}",
                        exception,
                        transferError,
                        stderr);
                }
            }
        }
    }

    private static async Task VerifySambaRunningAsync(
        SyncOptions options,
        TextWriter stdout,
        CancellationToken cancellationToken)
    {
        var result = await RunSshAsync(options, "systemctl is-active smbd", cancellationToken);
        var state = string.Join(' ', result.StandardOutput).Trim();
        if (result.ExitCode != 0 || !string.Equals(state, "active", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"smbd state is '{(string.IsNullOrWhiteSpace(state) ? "unknown" : state)}'");
        }

        await stdout.WriteLineAsync("✅ Samba verified active on Violet.");
    }

    private static async Task HandleSambaFailureAsync(
        string message,
        Exception exception,
        Exception? transferError,
        TextWriter stderr)
    {
        await stderr.WriteLineAsync($"❌ {message}");
        if (transferError is null)
        {
            throw new InvalidOperationException(message, exception);
        }
    }

    private static void ValidateLocalSource(SyncOptions options)
    {
        if (!Directory.Exists(options.SourcePath))
        {
            throw new DirectoryNotFoundException(
                $"Eleanor card is not mounted or does not exist: {options.SourcePath}");
        }

        foreach (var folder in DefaultFolders)
        {
            var path = Path.Combine(options.SourcePath, folder);
            if (!Directory.Exists(path))
            {
                throw new DirectoryNotFoundException($"Required source folder is missing: {path}");
            }
        }
    }

    private static async Task CheckLocalMountAsync(
        SyncOptions options,
        CancellationToken cancellationToken)
    {
        var mount = await RunProcessAsync(
            "findmnt",
            ["-T", options.SourcePath, "-o", "SOURCE,FSTYPE,OPTIONS", "-n"],
            TextWriter.Null,
            cancellationToken);
        if (mount.ExitCode != 0)
        {
            throw new IOException($"Eleanor source is not a mounted filesystem: {options.SourcePath}");
        }
    }

    private static async Task CheckRemoteDestinationAsync(
        SyncOptions options,
        TextWriter stdout,
        CancellationToken cancellationToken)
    {
        await RunSshCheckedAsync(options, "true", "check SSH connection", stdout, cancellationToken);

        foreach (var folder in DefaultFolders)
        {
            var folderPath = CombineRemotePath(options.DestinationPath, folder);
            await CheckRemoteFolderAsync(options, folderPath, stdout, cancellationToken);
        }

        var mount = await RunSshAsync(
            options,
            $"findmnt -T {ShellQuote(options.DestinationPath)} -o SOURCE,FSTYPE,OPTIONS -n",
            cancellationToken);
        if (mount.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"Could not inspect the Violet mount at {options.DestinationPath}: {FormatFailure(mount)}");
        }

        var mountInfo = string.Join(' ', mount.StandardOutput).Trim();
        if (mountInfo.Contains("(ro", StringComparison.OrdinalIgnoreCase) ||
            mountInfo.Contains(",ro", StringComparison.OrdinalIgnoreCase))
        {
            throw new IOException($"Violet mount is read-only: {mountInfo}");
        }

        await stdout.WriteLineAsync($"Mount:       {mountInfo}");
    }

    private static async Task CheckRemoteFolderAsync(
        SyncOptions options,
        string folderPath,
        TextWriter stdout,
        CancellationToken cancellationToken)
    {
        var parentPath = Path.GetDirectoryName(folderPath) ?? options.DestinationPath;
        var quotedFolderPath = ShellQuote(folderPath);
        var quotedParentPath = ShellQuote(parentPath);
        var command = $"""
            if ! test -d {quotedFolderPath}; then
                printf 'missing directory: %s\n' {quotedFolderPath}
            elif ! test -w {quotedFolderPath}; then
                printf 'directory is not writable: %s\n' {quotedFolderPath}
            else
                exit 0
            fi
            stat -c 'permissions=%A owner=%U:%G path=%n' {quotedFolderPath} {quotedParentPath} 2>&1 || true
            id
            exit 1
            """;
        var result = await RunSshAsync(
            options,
            $"sh -c {ShellQuote(command)}",
            cancellationToken);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"check remote folder {folderPath} failed: {FormatFailure(result)}. " +
                $"Create it on {options.Host} with `sudo mkdir -p {folderPath}` and grant the SSH user write access.");
        }

        await stdout.WriteLineAsync($"✅ check remote folder {folderPath} succeeded.");
    }

    private static async Task SyncFolderWithRetryAsync(
        SyncOptions options,
        string folder,
        TextWriter stdout,
        TextWriter stderr,
        CancellationToken cancellationToken)
    {
        var source = $"{CombineRemotePath(options.SourcePath, folder)}/";
        var destination = $"{options.Host}:{CombineRemotePath(options.DestinationPath, folder)}/";
        Exception? lastFailure = null;

        for (var attempt = 1; attempt <= options.Retries; attempt++)
        {
            await stdout.WriteLineAsync($"Syncing {folder} (attempt {attempt}/{options.Retries})");
            var result = await RunRsyncAsync(options, source, destination, stdout, cancellationToken);
            if (result.ExitCode == 0)
            {
                await stdout.WriteLineAsync($"✅ {folder} completed.");
                return;
            }

            lastFailure = new InvalidOperationException(
                $"rsync failed for {folder} with exit code {result.ExitCode}: {FormatFailure(result)}");
            await stderr.WriteLineAsync($"⚠️ {lastFailure.Message}");

            if (attempt == options.Retries || !ShouldRetry(result))
            {
                break;
            }

            var delaySeconds = options.RetryDelaySeconds * (1 << (attempt - 1));
            await stderr.WriteLineAsync(
                $"Retrying {folder} in {delaySeconds}s. Partial files are retained for resume.");
            await Task.Delay(TimeSpan.FromSeconds(delaySeconds), cancellationToken);
        }

        throw lastFailure ?? new InvalidOperationException($"rsync failed for {folder}");
    }

    private static bool ShouldRetry(CommandResult result)
    {
        if (result.ExitCode is 11 or 30)
        {
            return false;
        }

        var diagnostics = string.Join(
            ' ',
            result.StandardError.Concat(result.StandardOutput));
        return !diagnostics.Contains("Input/output error", StringComparison.OrdinalIgnoreCase) &&
            !diagnostics.Contains("Read-only file system", StringComparison.OrdinalIgnoreCase) &&
            !diagnostics.Contains("device offline", StringComparison.OrdinalIgnoreCase) &&
            !diagnostics.Contains("No space left", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<CommandResult> RunRsyncAsync(
        SyncOptions options,
        string source,
        string destination,
        TextWriter stdout,
        CancellationToken cancellationToken)
    {
        var arguments = new List<string>
        {
            "-rlt",
            "--human-readable",
            "--info=progress2,stats2",
            "--partial",
            "--append-verify",
            "--timeout=60",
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

        if (options.DryRun)
        {
            arguments.Add("--dry-run");
        }
        if (options.DeleteExtra)
        {
            arguments.Add("--delete");
            arguments.Add("--delete-excluded");
        }

        arguments.Add(source);
        arguments.Add(destination);
        return await RunProcessAsync("rsync", arguments, stdout, cancellationToken);
    }

    private static async Task RunSshCheckedAsync(
        SyncOptions options,
        string remoteCommand,
        string operation,
        TextWriter stdout,
        CancellationToken cancellationToken)
    {
        var result = await RunSshAsync(options, remoteCommand, cancellationToken);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"{operation} failed: {FormatFailure(result)}");
        }

        await stdout.WriteLineAsync($"✅ {operation} succeeded.");
    }

    private static Task<CommandResult> RunSshAsync(
        SyncOptions options,
        string remoteCommand,
        CancellationToken cancellationToken)
    {
        return RunProcessAsync(
            "ssh",
            ["-o", "ConnectTimeout=10", "-o", "BatchMode=yes", options.Host, remoteCommand],
            TextWriter.Null,
            cancellationToken);
    }

    private static async Task<CommandResult> RunProcessAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        TextWriter stdout,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException($"Could not start {fileName}. Is it installed?", exception);
        }

        var standardOutput = new List<string>();
        var standardError = new List<string>();
        var outputTask = ReadLinesAsync(process.StandardOutput, standardOutput, stdout, cancellationToken);
        var errorTask = ReadLinesAsync(process.StandardError, standardError, stdout, cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        await Task.WhenAll(outputTask, errorTask);
        return new CommandResult(process.ExitCode, standardOutput, standardError);
    }

    private static async Task ReadLinesAsync(
        StreamReader reader,
        List<string> lines,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (lines.Count < 20)
            {
                lines.Add(line.Trim());
            }

            if (!string.IsNullOrWhiteSpace(line) && output != TextWriter.Null)
            {
                await output.WriteLineAsync($"  {line.Trim()}");
            }
        }
    }

    private static SyncOptions ParseOptions(string[] args)
    {
        var retries = ParsePositiveInt(args, "--retries", 3, 10);
        var retryDelay = ParsePositiveInt(args, "--retry-delay-seconds", 30);
        return new SyncOptions(
            CommandHelpers.GetOptionValue(args, "--source") ?? DefaultSource,
            CommandHelpers.GetOptionValue(args, "--host") ?? DefaultHost,
            CommandHelpers.GetOptionValue(args, "--destination") ?? DefaultDestination,
            retries,
            retryDelay,
            CommandHelpers.HasOption(args, "--dry-run"),
            CommandHelpers.HasOption(args, "--delete-extra"));
    }

    private static int ParsePositiveInt(
        string[] args,
        string optionName,
        int defaultValue,
        int maximum = int.MaxValue)
    {
        var value = CommandHelpers.GetOptionValue(args, optionName);
        if (value is null)
        {
            return defaultValue;
        }

        if (!int.TryParse(value, out var parsed) || parsed < 1 || parsed > maximum)
        {
            throw new ArgumentException($"{optionName} must be a positive integer no greater than {maximum}.");
        }

        return parsed;
    }

    private static string CombineRemotePath(string root, string child) =>
        $"{root.TrimEnd('/')}/{child}";

    private static string ShellQuote(string value) =>
        $"'{value.Replace("'", "'\\''", StringComparison.Ordinal)}'";

    private static string FormatFailure(CommandResult result)
    {
        var details = result.StandardError.Concat(result.StandardOutput)
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .TakeLast(5)
            .ToArray();
        return details.Length == 0 ? "no diagnostic output" : string.Join(" | ", details);
    }

    private sealed record SyncOptions(
        string SourcePath,
        string Host,
        string DestinationPath,
        int Retries,
        int RetryDelaySeconds,
        bool DryRun,
        bool DeleteExtra);

    private sealed record CommandResult(
        int ExitCode,
        IReadOnlyList<string> StandardOutput,
        IReadOnlyList<string> StandardError);
}
