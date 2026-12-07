#!/usr/bin/env -S dotnet --

if (args.Contains("--help") || args.Contains("-h"))
{
    Console.WriteLine("ErrorHelpers.cs contains the shared actionable-error conventions used by converted scripts.");
    Console.WriteLine("It is a library-style file-based app and has no standalone operation.");
    return;
}

Console.Error.WriteLine("ErrorHelpers.cs is a helper library, not a standalone command.");
Environment.ExitCode = 1;

public static class ErrorHelpers
{
    public static int Fail(string message, IEnumerable<string>? causes = null, IEnumerable<string>? suggestions = null, string? docs = null, int exitCode = 1)
    {
        Console.Error.WriteLine();
        Console.Error.WriteLine($"❌ {message}");
        PrintList("Likely causes:", causes);
        PrintList("Try:", suggestions);
        if (!string.IsNullOrWhiteSpace(docs)) Console.Error.WriteLine($"   Docs: {docs}");
        Console.Error.WriteLine();
        return exitCode;
    }

    public static void RequireEnvironment(IEnumerable<string> names, string? hint = null)
    {
        var missing = names.Where(name => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(name))).ToArray();
        if (missing.Length == 0) return;
        var suggestions = new List<string> { $"Check .env: grep -E '^({string.Join('|', missing)})=' .env" };
        if (!string.IsNullOrWhiteSpace(hint)) suggestions.Add(hint);
        Environment.Exit(Fail($"Missing required environment variable(s): {string.Join(", ", missing)}", [
            ".env file was not loaded into this session",
            "Variable name typo (check exact casing)",
            "Running outside the project root"
        ], suggestions));
    }

    private static void PrintList(string title, IEnumerable<string>? values)
    {
        var list = values?.ToArray() ?? [];
        if (list.Length == 0) return;
        Console.Error.WriteLine($"   {title}");
        foreach (var value in list) Console.Error.WriteLine($"     • {value}");
    }
}
