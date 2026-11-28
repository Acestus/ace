using System.Diagnostics;

namespace Ace.Tools.Cli;

internal static class BackupFiles
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    public static DirectoryInfo CreatePrivateDirectory(string parent)
    {
        if (OperatingSystem.IsWindows())
            throw new IOException("Backup files require a Unix host.");

        return Directory.CreateDirectory(
            Path.Combine(Path.GetFullPath(parent), $".ace-backup-{Guid.NewGuid():N}"), OwnerOnly | UnixFileMode.UserExecute);
    }

    public static async Task WriteNewAsync(string output, Func<string, Task> write)
    {
        if (OperatingSystem.IsWindows())
            throw new IOException("Backup files require a Unix host.");

        var destination = Path.GetFullPath(output);
        if (File.Exists(destination) || Directory.Exists(destination))
            throw new IOException($"The output path already exists: {destination}");

        // Staging beside the destination keeps the final move on the same filesystem.
        var parent = Path.GetDirectoryName(destination) ?? throw new IOException("An output filename is required.");
        var stage = CreatePrivateDirectory(parent);
        try
        {
            var staged = Path.Combine(stage.FullName, "backup.tar.gz");
            await write(staged);
            File.SetUnixFileMode(staged, OwnerOnly);
            File.Move(staged, destination, overwrite: false);
        }
        finally
        {
            stage.Delete(recursive: true);
        }
    }

    // Keep binary output out of the text process runner and forward diagnostics separately.
    public static async Task ReadCommandAsync(
        string executable, string[] args, Func<Stream, Task> read, TextWriter error, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in args)
            start.ArgumentList.Add(argument);

        using var process = Process.Start(start) ?? throw new IOException($"Could not start {executable}.");
        var errors = process.StandardError.ReadToEndAsync();
        try
        {
            await read(process.StandardOutput.BaseStream);
            await process.WaitForExitAsync(cancellationToken);
            if (process.ExitCode != 0)
                throw new IOException($"{executable} failed (exit {process.ExitCode}).");
        }
        finally
        {
            try
            {
                if (!process.HasExited)
                {
                    // Closing stdout also stops a producer running as another user through sudo.
                    process.StandardOutput.Close();
                    process.Kill();
                }
            }
            catch (InvalidOperationException)
            {
                // The child exited between the check and Kill.
            }
            await process.WaitForExitAsync(CancellationToken.None);
            await error.WriteAsync(await errors);
        }
    }
}
