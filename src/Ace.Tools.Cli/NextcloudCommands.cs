using System.ComponentModel;

namespace Ace.Tools.Cli;

internal static class NextcloudCommands
{
    private const string Helper = "/usr/local/sbin/ace-nextcloud-backup";

    public static void PrintHelp(TextWriter output)
    {
        output.WriteLine("nextcloud [--local] status");
        output.WriteLine("nextcloud [--local] maintenance on|off");
        output.WriteLine("nextcloud [--local] snapshot <output.tar.gz>");
        output.WriteLine("Access Violet over SSH by default. Set ACE_NEXTCLOUD_SSH if needed.");
    }

    public static async Task<int> RunAsync(
        string[] args, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var local = args is ["--local", ..];
        var command = local ? args[1..] : args;
        try
        {
            switch (command)
            {
                case ["status"]:
                    return await RunHelperAsync(local, "status", output, error, cancellationToken);
                case ["maintenance", "on" or "off"]:
                    return await RunHelperAsync(local, "maintenance-" + command[1], output, error, cancellationToken);
                case ["snapshot", var file]:
                    await BackupFiles.WriteNewAsync(file, path => CaptureSnapshotAsync(local, path, error, cancellationToken));
                    output.WriteLine(Path.GetFullPath(file));
                    return 0;
                default:
                    PrintHelp(error);
                    return 2;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception or ArgumentException)
        {
            error.WriteLine(ex.Message);
            return 1;
        }
    }

    internal static async Task CaptureSnapshotAsync(
        bool local, string path, TextWriter error, CancellationToken cancellationToken)
    {
        var (executable, args) = HelperCommand(local, "snapshot");
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        await BackupFiles.ReadCommandAsync(executable, args, stream => stream.CopyToAsync(file, cancellationToken),
            error, cancellationToken);
        if (file.Length == 0)
            throw new IOException("Violet returned an empty snapshot.");
    }

    private static Task<int> RunHelperAsync(
        bool local, string command, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var (executable, args) = HelperCommand(local, command);
        return LocalCommandRunner.RunAsync(executable, args, output, error, cancellationToken);
    }

    private static (string Executable, string[] Args) HelperCommand(bool local, string command)
    {
        if (local)
            return ("sudo", ["-n", Helper, command]);

        var host = Environment.GetEnvironmentVariable("ACE_NEXTCLOUD_SSH") ?? "violet";
        return ("ssh",
        [
            "-T", "-o", "BatchMode=yes", "-o", "StrictHostKeyChecking=yes", "-o", "HostKeyAlias=violet",
            "-o", "ConnectTimeout=15", "-o", "ServerAliveInterval=30", "-o", "ServerAliveCountMax=3",
            "--", host, "sudo", "-n", Helper, command
        ]);
    }
}
