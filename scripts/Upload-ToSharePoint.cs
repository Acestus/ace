#!/usr/bin/env -S dotnet --

using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json;

string? filePath = null;
var targetFolder = "docs";
var siteRelPath = "/sites/Infrastructure";
var libraryName = "FS - Infrastructure";
for (var i = 0; i < args.Length; i++)
{
    var arg = args[i];
    if (arg is "--help" or "-h") { PrintHelp(); return; }
    if (arg is "-FilePath" or "--file-path") filePath = i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{arg} requires a value.");
    else if (arg is "-TargetFolder" or "--target-folder") targetFolder = i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{arg} requires a value.");
    else if (arg is "-SiteRelPath" or "--site-rel-path") siteRelPath = i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{arg} requires a value.");
    else if (arg is "-LibraryName" or "--library-name") libraryName = i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{arg} requires a value.");
    else throw new ArgumentException($"Unknown argument: {arg}");
}
if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentException("-FilePath is required.");
if (!File.Exists(filePath)) { Fail($"Source file not found: {filePath}", ["Path is relative to wrong working directory", "File was deleted or never created"], ["Pass an absolute path with -FilePath"]); return; }

var token = await GetGraphTokenAsync();
using var client = new HttpClient();
client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
var fileName = Path.GetFileName(filePath);
var fileBytes = await File.ReadAllBytesAsync(filePath);
Console.WriteLine("Connecting to Microsoft Graph using the current Azure CLI delegated token...");
Console.WriteLine($"File: {fileName} ({fileBytes.Length} bytes)");
Console.WriteLine($"Target: https://<org_short>fg.sharepoint.com{siteRelPath}/{libraryName}/{targetFolder}/{fileName}");

Console.WriteLine("  -> Resolving site...");
var site = await GetJson($"https://graph.microsoft.com/v1.0/sites/<org_short>fg.sharepoint.com:{siteRelPath}");
var siteId = site.GetProperty("id").GetString()!;
Console.WriteLine($"  OK Site: {Get(site, "displayName")} ({siteId})");
Console.WriteLine($"  -> Finding '{libraryName}' drive...");
var drives = (await GetJson($"https://graph.microsoft.com/v1.0/sites/{siteId}/drives")).GetProperty("value");
JsonElement? drive = drives.EnumerateArray().FirstOrDefault(item => string.Equals(Get(item, "name"), libraryName, StringComparison.Ordinal));
if (drive is null || drive.Value.ValueKind == JsonValueKind.Undefined) { Fail($"Document library '{libraryName}' not found on site {siteRelPath}", ["Library name typo or wrong casing", "Library was renamed"], ["Use -LibraryName with one of the returned drive names"]); return; }
var driveId = Get(drive.Value, "id");
Console.WriteLine($"  OK Drive: {libraryName} ({driveId})");
var uploadUri = $"https://graph.microsoft.com/v1.0/drives/{Uri.EscapeDataString(driveId)}/root:/{string.Join('/', targetFolder.Split('/').Select(Uri.EscapeDataString))}/{Uri.EscapeDataString(fileName)}:/content";
Console.WriteLine("  -> Uploading...");
using var content = new ByteArrayContent(fileBytes);
content.Headers.ContentType = new MediaTypeHeaderValue("text/html") { CharSet = "utf-8" };
using var response = await client.PutAsync(uploadUri, content);
var responseBody = await response.Content.ReadAsStringAsync();
if (!response.IsSuccessStatusCode) { Fail($"Upload to SharePoint failed: HTTP {(int)response.StatusCode}: {responseBody}", ["File exceeds 4MB simple-upload limit", $"Target folder '{targetFolder}' is not writable"], ["For files >4MB use a createUploadSession API"]); return; }
var result = JsonDocument.Parse(responseBody).RootElement;
Console.WriteLine($"  OK Uploaded: {Get(result, "webUrl")}");
Console.WriteLine($"\nDone! File is live at:\n   {Get(result, "webUrl")}");

async Task<JsonElement> GetJson(string uri)
{
    using var response = await client.GetAsync(uri);
    var body = await response.Content.ReadAsStringAsync();
    if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"HTTP {(int)response.StatusCode}: {body}");
    return JsonDocument.Parse(body).RootElement.Clone();
}
static string Get(JsonElement element, string property) => element.TryGetProperty(property, out var value) ? value.ToString() : "";
static async Task<string> GetGraphTokenAsync()
{
    var info = new ProcessStartInfo { FileName = "az", UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
    foreach (var arg in new[] { "account", "get-access-token", "--resource", "https://graph.microsoft.com" }) info.ArgumentList.Add(arg);
    using var process = Process.Start(info) ?? throw new InvalidOperationException("Could not start az.");
    var output = await process.StandardOutput.ReadToEndAsync();
    var error = await process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();
    if (process.ExitCode != 0) throw new InvalidOperationException($"Azure CLI token acquisition failed: {error.Trim()}");
    return JsonDocument.Parse(output).RootElement.GetProperty("accessToken").GetString()!;
}
static void Fail(string message, IEnumerable<string> causes, IEnumerable<string> suggestions)
{
    Console.Error.WriteLine($"\n❌ {message}");
    Console.Error.WriteLine("   Likely causes:"); foreach (var cause in causes) Console.Error.WriteLine($"     • {cause}");
    Console.Error.WriteLine("   Try:"); foreach (var suggestion in suggestions) Console.Error.WriteLine($"     • {suggestion}");
}
static void PrintHelp() => Console.WriteLine("Usage: Upload-ToSharePoint.cs -FilePath PATH [-TargetFolder docs] [-SiteRelPath /sites/Infrastructure] [-LibraryName 'FS - Infrastructure']\nUploads a file to SharePoint via Microsoft Graph using the current Azure CLI token.");
