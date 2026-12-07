#!/usr/bin/env -S dotnet --

using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

var baseUrl = "https://<YOUR_ATLASSIAN>.atlassian.net/wiki/rest/api";
for (var i = 0; i < args.Length; i++)
{
    if (args[i] is "--help" or "-h") { PrintHelp(); return; }
    if (args[i] is "--base-url" or "-BaseUrl" && i + 1 < args.Length) baseUrl = args[++i];
    else if (args[i].StartsWith("--base-url=")) baseUrl = args[i][11..];
    else throw new ArgumentException($"Unknown argument: {args[i]}");
}

var repoRoot = FindRepoRoot();
LoadEnv(Path.Combine(repoRoot, ".env"), Path.Combine(repoRoot, "scripts", ".env"));
var email = Environment.GetEnvironmentVariable("CONFLUENCE_EMAIL");
var token = Environment.GetEnvironmentVariable("WWEEKS_CONFLUENCE_API_TOKEN");
if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token))
{
    Fail("Missing required environment variable(s): CONFLUENCE_EMAIL, WWEEKS_CONFLUENCE_API_TOKEN", [".env file was not loaded into this session", "Variable name typo (check exact casing)"], ["Check .env: grep -E '^(CONFLUENCE_EMAIL|WWEEKS_CONFLUENCE_API_TOKEN)=' .env", "Load env before invoking the script"]);
    return;
}

Console.WriteLine($"✓ Email found: {email}");
Console.WriteLine($"✓ Token found: {Redact(token)}");
using var client = new HttpClient();
var auth = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{email}:{token}"));
client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", auth);
client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

Console.WriteLine("\n=== Test 1: Getting current user ===");
try
{
    var user = await GetJson($"{baseUrl.TrimEnd('/')}/user/current");
    Console.WriteLine("✓ Authentication successful!");
    Console.WriteLine($"  User: {Get(user, "displayName")}");
    Console.WriteLine($"  Account ID: {Get(user, "accountId")}");
    Console.WriteLine($"  Email: {Get(user, "email")}");
}
catch (Exception ex) { Fail($"Confluence /user/current call failed: {ex.Message}", ["WWEEKS_CONFLUENCE_API_TOKEN expired or revoked", $"CONFLUENCE_EMAIL ({email}) does not match the token owner", "Base URL wrong"], [$"Confirm Base URL: {baseUrl}"]); }

Console.WriteLine("\n=== Test 2: Accessing IPM space ===");
try
{
    var space = await GetJson($"{baseUrl.TrimEnd('/')}/space/IPM");
    Console.WriteLine("✓ IPM space accessible!");
    Console.WriteLine($"  Space Name: {Get(space, "name")}");
    Console.WriteLine($"  Space Key: {Get(space, "key")}");
    Console.WriteLine($"  Space ID: {Get(space, "id")}");
}
catch (Exception ex) { Fail($"Cannot access Confluence space 'IPM': {ex.Message}", ["IPM space was renamed/deleted", "Account lacks View permission on the IPM space"], ["List spaces with the Confluence REST API"]); }

Console.WriteLine("\n=== Test 3: Listing recent pages ===");
try
{
    var pages = await GetJson($"{baseUrl.TrimEnd('/')}/content?spaceKey=IPM&limit=5&expand=version,space");
    var results = pages.GetProperty("results");
    Console.WriteLine($"✓ Found {results.GetArrayLength()} pages (showing first 5):");
    foreach (var page in results.EnumerateArray())
        Console.WriteLine($"  • {Get(page, "title")} (ID: {Get(page, "id")}, v{Get(page.GetProperty("version"), "number")})");
}
catch (Exception ex) { Fail($"Cannot list pages in IPM space: {ex.Message}", ["Account lacks page-read permission", "Confluence Cloud rate limit hit"], ["Retry after 60 seconds"]); }

Console.WriteLine("\n🎉 All tests passed! Your Confluence API connection is working.");

async Task<JsonElement> GetJson(string uri)
{
    using var response = await client.GetAsync(uri);
    var body = await response.Content.ReadAsStringAsync();
    if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"HTTP {(int)response.StatusCode}: {body}");
    return JsonDocument.Parse(body).RootElement.Clone();
}
static string Get(JsonElement element, string name) => element.TryGetProperty(name, out var value) ? value.ToString() : "";
static string Redact(string value) => value.Length <= 8 ? "****" : $"{value[..4]}...{value[^4..]}";
static string FindRepoRoot()
{
    var current = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (current is not null)
    {
        if (Directory.Exists(Path.Combine(current.FullName, "scripts"))) return current.FullName;
        current = current.Parent;
    }
    return Directory.GetCurrentDirectory();
}
static void LoadEnv(params string[] paths)
{
    foreach (var path in paths.Where(File.Exists))
    {
        foreach (var line in File.ReadLines(path))
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#')) continue;
            var separator = trimmed.IndexOf('=');
            if (separator <= 0) continue;
            var key = trimmed[..separator].Trim();
            var value = trimmed[(separator + 1)..].Trim();
            Environment.SetEnvironmentVariable(key, value);
        }
        return;
    }
}
static void Fail(string message, IEnumerable<string> causes, IEnumerable<string> suggestions)
{
    Console.Error.WriteLine($"\n❌ {message}");
    Console.Error.WriteLine("   Likely causes:"); foreach (var cause in causes) Console.Error.WriteLine($"     • {cause}");
    Console.Error.WriteLine("   Try:"); foreach (var suggestion in suggestions) Console.Error.WriteLine($"     • {suggestion}");
}
static void PrintHelp() => Console.WriteLine("Usage: test-connection.cs [--base-url URL]\nTests Confluence authentication, IPM space access, and recent pages without changing data.");
