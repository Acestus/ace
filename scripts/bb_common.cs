#!/usr/bin/env -S dotnet --

using System.Text.Json;

if (args.Contains("--help") || args.Contains("-h"))
{
    Console.WriteLine("bb_common.cs provides shared script helpers.");
    Console.WriteLine("It is retained as a file-based .NET app; invoke with --help to inspect it.");
    return;
}

Console.Error.WriteLine("bb_common.cs is a helper library, not a standalone command.");
Environment.ExitCode = 1;

public static class BbCommon
{
    public static void Fail(string message)
    {
        Console.Error.WriteLine(message);
        Environment.Exit(1);
    }

    public static string ScriptDirectory(string scriptFile)
        => Path.GetDirectoryName(Path.GetFullPath(scriptFile))!;

    public static string ProjectRoot(string scriptFile)
        => Directory.GetParent(ScriptDirectory(scriptFile))!.FullName;

    public static void LoadEnvironment(string scriptFile)
    {
        var scriptDirectory = ScriptDirectory(scriptFile);
        var root = ProjectRoot(scriptFile);
        foreach (var path in new[] { Path.Combine(root, ".env"), Path.Combine(scriptDirectory, ".env") })
        {
            if (!File.Exists(path)) continue;
            foreach (var rawLine in File.ReadLines(path))
            {
                var line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith('#')) continue;
                var separator = line.IndexOf('=');
                if (separator <= 0) continue;
                Environment.SetEnvironmentVariable(line[..separator].Trim(), line[(separator + 1)..].Trim());
            }
        }
    }

    public static string? Env(string key)
        => Environment.GetEnvironmentVariable(key);

    public static void RequireEnvironment(IEnumerable<string> keys)
    {
        foreach (var key in keys)
            if (string.IsNullOrWhiteSpace(Env(key))) Fail($"Missing required env var: {key}");
    }

    public static string AuthHeader()
    {
        var raw = $"{Env("CONFLUENCE_EMAIL")}:{Env("WWEEKS_CONFLUENCE_API_TOKEN")}";
        return $"Basic {Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(raw))}";
    }

    public static string ConfluenceBaseUrl()
        => "https://<YOUR_ATLASSIAN>.atlassian.net/wiki/rest/api";

    public static Dictionary<string, string> ConfluenceHeaders()
        => new() { ["Authorization"] = AuthHeader(), ["Accept"] = "application/json", ["Content-Type"] = "application/json" };

    public static async Task RunCommandAsync(string command, IEnumerable<string> arguments)
    {
        using var process = new System.Diagnostics.Process
        {
            StartInfo = new System.Diagnostics.ProcessStartInfo { FileName = command, UseShellExecute = false }
        };
        foreach (var argument in arguments) process.StartInfo.ArgumentList.Add(argument);
        if (!process.Start()) throw new InvalidOperationException($"Could not start {command}");
        await process.WaitForExitAsync();
        if (process.ExitCode != 0) throw new InvalidOperationException($"{command} exited with code {process.ExitCode}");
    }

    public static JsonDocument ReadJson(string path)
        => JsonDocument.Parse(File.ReadAllText(path));

    public static void WriteJson(string path, object data)
        => File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(data, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
}
