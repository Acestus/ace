#!/usr/bin/env -S dotnet --

using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

var outputDir = "./transcripts";
var tenantId = "organizations";
for (var i = 0; i < args.Length; i++)
{
    if (args[i] is "--help" or "-h") { PrintHelp(); return; }
    if (args[i] is "-OutputDir" or "--output-dir") outputDir = i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} requires a value.");
    else if (args[i].StartsWith("--output-dir=")) outputDir = args[i][13..];
    else if (args[i] is "-TenantId" or "--tenant-id") tenantId = i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} requires a value.");
    else if (args[i].StartsWith("--tenant-id=")) tenantId = args[i][12..];
    else throw new ArgumentException($"Unknown argument: {args[i]}");
}

const string graphBase = "https://graph.microsoft.com";
const string clientId = "14d82eec-204b-4c2f-b7e8-296a70dab67e";
const string scopes = "Files.Read.All Sites.Read.All openid profile offline_access";
var authority = $"https://login.microsoftonline.com/{tenantId}/oauth2/v2.0";
var scriptDir = LocateScriptDirectory();
var tokenCachePath = Path.Combine(scriptDir, ".graph-token-cache.json");
var token = await GetTokenAsync();
using var client = new HttpClient();
client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
Console.WriteLine("✅ Authenticated");

var me = await GetJson($"{graphBase}/v1.0/me?$select=id,displayName,mail,userPrincipalName");
Console.WriteLine($"👤 {Value(me, "displayName")} ({Value(me, "mail") ?? Value(me, "userPrincipalName")})");
Console.WriteLine("\n🔍 Searching for your video files...");
var videoExtensions = new[] { "mp4", "webm", "mov", "avi", "mkv", "m4v" };
var videos = new List<Video>();
var seen = new HashSet<string>(StringComparer.Ordinal);
const string siteHost = "<org_short>fg.sharepoint.com";
const string sitePath = "/sites/Infrastructure";
Console.WriteLine($"  Site: {siteHost}{sitePath}");
var site = await GetJson($"{graphBase}/v1.0/sites/{siteHost}:{sitePath}");
var siteId = Value(site, "id")!;
var drives = (await GetJson($"{graphBase}/v1.0/sites/{siteId}/drives?$select=id,name"))["value"]?.AsArray() ?? [];
Console.WriteLine($"  📚 Found {drives.Count} document library/libraries");
foreach (var drive in drives)
{
    var driveId = Value(drive, "id");
    var driveName = Value(drive, "name") ?? "(unnamed)";
    if (driveId is null) continue;
    Console.Write($"  📂 {driveName}");
    var found = 0;
    foreach (var ext in videoExtensions)
    {
        var next = $"{graphBase}/v1.0/drives/{driveId}/root/search(q='.{ext}')";
        while (next is not null)
        {
            try
            {
                var result = await GetJson(next);
                foreach (var item in result["value"]?.AsArray() ?? [])
                {
                    if (item is null) continue;
                    var itemDrive = Value(item["parentReference"], "driveId");
                    var itemId = Value(item, "id");
                    var name = Value(item, "name");
                    if (itemDrive is null || itemId is null || name is null) continue;
                    var itemExt = Path.GetExtension(name).TrimStart('.').ToLowerInvariant();
                    if (!videoExtensions.Contains(itemExt, StringComparer.OrdinalIgnoreCase) || !seen.Add($"{itemDrive}|{itemId}")) continue;
                    videos.Add(new Video(name, itemDrive, itemId, Value(item, "webUrl"), Value(item, "createdDateTime")));
                    found++;
                }
                next = Value(result, "@odata.nextLink");
            }
            catch { next = null; }
        }
    }
    Console.WriteLine($" → {found} video(s)");
}
if (videos.Count == 0) { Console.WriteLine("⚠️  No video files found for your account."); return; }
Console.WriteLine($"📹 Found {videos.Count} video(s)");
Directory.CreateDirectory(outputDir);

var spToken = await TryGetSharePointTokenAsync(token.RefreshToken);
Console.WriteLine("\n📥 Downloading transcripts...\n");
var probe = videos[0];
Console.WriteLine($"🔬 Probing endpoints with: {probe.Name}");
var endpoints = new List<Endpoint>
{
    new("Graph beta /media/transcripts", "transcripts", $"{graphBase}/beta/drives/{probe.DriveId}/items/{probe.ItemId}/media/transcripts", token.AccessToken),
    new("SP v2.1 /media/transcripts", "transcripts", $"https://{siteHost}/_api/v2.1/drives/{probe.DriveId}/items/{probe.ItemId}/media/transcripts", spToken),
    new("Graph beta site /media/transcripts", "transcripts", $"{graphBase}/beta/sites/{siteId}/drives/{probe.DriveId}/items/{probe.ItemId}/media/transcripts", token.AccessToken),
    new("Graph beta /media/subtitles", "subtitles", $"{graphBase}/beta/drives/{probe.DriveId}/items/{probe.ItemId}/media/subtitles", token.AccessToken),
    new("SP v2.1 /media/subtitles", "subtitles", $"https://{siteHost}/_api/v2.1/drives/{probe.DriveId}/items/{probe.ItemId}/media/subtitles", spToken),
    new("Graph beta /media/transcriptions", "transcriptions", $"{graphBase}/beta/drives/{probe.DriveId}/items/{probe.ItemId}/media/transcriptions", token.AccessToken),
    new("SP v2.1 /media/transcriptions", "transcriptions", $"https://{siteHost}/_api/v2.1/drives/{probe.DriveId}/items/{probe.ItemId}/media/transcriptions", spToken)
};
Endpoint? working = null;
foreach (var endpoint in endpoints)
{
    if (endpoint.AccessToken is null) { Console.WriteLine($"  ⏭️  {endpoint.Label} — skipped (no token)"); continue; }
    Console.Write($"  🔎 {endpoint.Label}");
    try
    {
        var response = await RequestAsync(endpoint.Uri, endpoint.AccessToken);
        var preview = response.Body.Length > 500 ? response.Body[..500] : response.Body;
        var json = TryJson(response.Body);
        var count = json?["value"]?.AsArray().Count ?? 0;
        Console.WriteLine($" → {response.StatusCode} ({response.Body.Length} bytes)");
        Console.WriteLine($"     {preview}");
        if (count > 0) { working ??= endpoint; Console.WriteLine($"     ✅ Found {count} transcript(s)!"); }
    }
    catch (Exception ex) { Console.WriteLine($" → {ex.Message}"); }
}
if (working is null) { Fail("No working transcript endpoint found for the discovered videos.", ["None of the videos have an auto-generated transcript yet", "Account lacks media-transcription read scope", "Microsoft Stream beta endpoint changed"], ["Open one video in Stream UI first", "Re-run with -Verbose to see endpoint responses"]); return; }
Console.WriteLine($"\n✅ Using: {working.Label}\n");

var probeUri = ReplaceIds(working.Uri, probe.DriveId, probe.ItemId, probe.DriveId, probe.ItemId);
var probeList = await GetJson(probeUri, working.AccessToken);
var probeTx = probeList["value"]?.AsArray().FirstOrDefault();
if (probeTx is null) { Console.WriteLine("No transcript content available."); return; }
var probeTxId = Value(probeTx, "id")!;
var tempUrl = Value(probeTx, "temporaryDownloadUrl");
string? downloadMethod = null;
Console.WriteLine($"🔬 Probing download methods for transcript '{Value(probeTx, "displayName")}'");
if (tempUrl is not null && await SucceedsAsync(tempUrl, null)) downloadMethod = "tempUrl";
if (await SucceedsAsync($"{probeUri}/{probeTxId}/content?format=vtt", working.AccessToken)) downloadMethod ??= "contentVtt";
if (await SucceedsAsync($"{probeUri}/{probeTxId}/content", working.AccessToken)) downloadMethod ??= "contentRaw";
if (downloadMethod is null) { Fail("No transcript download method succeeded against the discovered endpoint.", ["Token lacks the right scope", "Test video has no transcript content", "Beta API contract changed"], ["Re-run with -Verbose", "Check Graph beta documentation"]); return; }
Console.WriteLine($"\n✅ Download method: {downloadMethod}\n");

var downloaded = 0; var noTranscript = 0; var errorCount = 0;
foreach (var video in videos)
{
    var baseName = Path.GetFileNameWithoutExtension(video.Name);
    var safeName = string.Concat(baseName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
    Console.Write($"  🎬 {baseName}");
    var found = false;
    var listUri = ReplaceIds(working.Uri, probe.DriveId, probe.ItemId, video.DriveId, video.ItemId);
    try
    {
        var list = await GetJson(listUri, working.AccessToken);
        var entries = list["value"]?.AsArray() ?? [];
        if (entries.Count == 0) { Console.WriteLine(" — no transcript"); noTranscript++; continue; }
        foreach (var tx in entries)
        {
            var txId = Value(tx, "id"); if (txId is null) continue;
            var language = Value(tx, "languageTag");
            var suffix = entries.Count > 1 ? $".{language ?? "en"}" : "";
            var outPath = Path.Combine(outputDir, safeName + suffix + ".vtt");
            string? raw = null;
            if (downloadMethod == "tempUrl")
            {
                var url = Value(tx, "temporaryDownloadUrl"); if (url is not null) raw = await GetTextAsync(url, null);
            }
            else raw = await GetTextAsync($"{listUri}/{txId}/content{(downloadMethod == "contentVtt" ? "?format=vtt" : "")}", working.AccessToken);
            if (string.IsNullOrEmpty(raw)) continue;
            raw = raw.TrimStart('\uFEFF').TrimStart('\u00EF', '\u00BB', '\u00BF');
            var vtt = raw.TrimStart().StartsWith("WEBVTT", StringComparison.OrdinalIgnoreCase) ? raw : ConvertJsonToVtt(raw);
            await File.WriteAllTextAsync(outPath, vtt, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            Console.WriteLine($" ✓ {Path.GetFileName(outPath)}"); downloaded++; found = true;
        }
    }
    catch (Exception ex) { Console.WriteLine($" ❌ {ex.Message}"); errorCount++; }
    if (!found) noTranscript++;
}
Console.WriteLine("\n──────────────────────────────────");
Console.WriteLine($"📊 Videos found:           {videos.Count}");
Console.WriteLine($"   Transcripts downloaded: {downloaded}");
Console.WriteLine($"   No transcript:         {noTranscript}");
if (errorCount > 0) Console.WriteLine($"   Errors:                {errorCount}");
Console.WriteLine($"   Output:                {Path.GetFullPath(outputDir)}");

async Task<TokenSet> GetTokenAsync()
{
    var cache = await ReadCacheAsync();
    var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    if (cache?.ExpiresAt > now && !string.IsNullOrWhiteSpace(cache.AccessToken)) { Console.WriteLine("🔑 Using cached token"); return cache; }
    if (cache?.RefreshToken is not null)
    {
        try { var refreshed = await TokenRequestAsync("refresh_token", [new("client_id", clientId), new("grant_type", "refresh_token"), new("refresh_token", cache.RefreshToken), new("scope", scopes)]); await SaveCacheAsync(refreshed); Console.WriteLine("✅ Token refreshed"); return refreshed; } catch { Console.WriteLine("⚠️  Refresh failed — will re-authenticate"); }
    }
    using var authClient = new HttpClient();
    var device = JsonNode.Parse(await (await authClient.PostAsync($"{authority}/devicecode", new FormUrlEncodedContent([new("client_id", clientId), new("scope", scopes)]))).Content.ReadAsStringAsync())!;
    Console.WriteLine($"\n  {Value(device, "message")}\n");
    while (true)
    {
        await Task.Delay(TimeSpan.FromSeconds(Math.Max(device["interval"]?.GetValue<int>() ?? 5, 5)));
        try { var loggedIn = await TokenRequestAsync("device_code", [new("client_id", clientId), new("grant_type", "urn:ietf:params:oauth:grant-type:device_code"), new("device_code", Value(device, "device_code")!)]); await SaveCacheAsync(loggedIn); return loggedIn; }
        catch (Exception ex) when (ex.Message.Contains("authorization_pending", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("slow_down", StringComparison.OrdinalIgnoreCase)) { if (ex.Message.Contains("slow_down")) await Task.Delay(5000); }
    }
}
async Task<TokenSet> TokenRequestAsync(string grant, IEnumerable<KeyValuePair<string, string>> values)
{
    using var authClient = new HttpClient();
    var response = await authClient.PostAsync($"{authority}/token", new FormUrlEncodedContent(values));
    var body = await response.Content.ReadAsStringAsync();
    if (!response.IsSuccessStatusCode) throw new InvalidOperationException(body);
    var node = JsonNode.Parse(body)!;
    return new TokenSet(Value(node, "access_token")!, Value(node, "refresh_token"), DateTimeOffset.UtcNow.AddSeconds(node["expires_in"]?.GetValue<int>() ?? 3600).ToUnixTimeSeconds() - 60);
}
async Task<TokenSet?> ReadCacheAsync()
{
    try
    {
        var node = JsonNode.Parse(await File.ReadAllTextAsync(tokenCachePath));
        var accessToken = Value(node, "access_token") ?? Value(node, "AccessToken");
        var refreshToken = Value(node, "refresh_token") ?? Value(node, "RefreshToken");
        var expiresText = Value(node, "expires_at") ?? Value(node, "ExpiresAt");
        return accessToken is null || !long.TryParse(expiresText, out var expiresAt)
            ? null
            : new TokenSet(accessToken, refreshToken, expiresAt);
    }
    catch { return null; }
}
async Task SaveCacheAsync(TokenSet cache)
{
    var node = new JsonObject
    {
        ["access_token"] = cache.AccessToken,
        ["refresh_token"] = cache.RefreshToken,
        ["expires_at"] = cache.ExpiresAt
    };
    await File.WriteAllTextAsync(tokenCachePath, node.ToJsonString());
}
async Task<string?> TryGetSharePointTokenAsync(string? refreshToken)
{
    if (refreshToken is null) return null;
    try { return (await TokenRequestAsync("refresh_token", [new("client_id", clientId), new("grant_type", "refresh_token"), new("refresh_token", refreshToken), new("scope", "https://<org_short>fg.sharepoint.com/.default")])).AccessToken; } catch { return null; }
}
async Task<JsonNode> GetJson(string uri, string? accessToken = null) => TryJson(await GetTextAsync(uri, accessToken)) ?? throw new InvalidOperationException("Invalid JSON response.");
async Task<string> GetTextAsync(string uri, string? accessToken)
{
    var response = await RequestAsync(uri, accessToken);
    return response.Body;
}
async Task<bool> SucceedsAsync(string uri, string? accessToken)
{
    try { await RequestAsync(uri, accessToken); return true; } catch { return false; }
}
async Task<(int StatusCode, string Body)> RequestAsync(string uri, string? accessToken)
{
    using var request = new HttpRequestMessage(HttpMethod.Get, uri);
    request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    if (accessToken is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
    using var response = await client.SendAsync(request);
    var body = await response.Content.ReadAsStringAsync();
    if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"HTTP {(int)response.StatusCode}: {(body.Length > 200 ? body[..200] : body)}");
    return ((int)response.StatusCode, body);
}

static JsonNode? TryJson(string text) { try { return JsonNode.Parse(text); } catch { return null; } }
static string? Value(JsonNode? node, string property) => node?[property]?.ToString();
static string ReplaceIds(string template, string oldDrive, string oldItem, string newDrive, string newItem) => template.Replace(oldDrive, newDrive, StringComparison.Ordinal).Replace(oldItem, newItem, StringComparison.Ordinal);
static string ConvertJsonToVtt(string json)
{
    var sb = new StringBuilder("WEBVTT\n\n"); var index = 0;
    foreach (var entry in JsonNode.Parse(json)?.AsArray() ?? [])
    {
        var start = TimeSpan.FromMilliseconds(entry?["startTime"]?.GetValue<long>() ?? 0);
        var end = TimeSpan.FromMilliseconds(entry?["endTime"]?.GetValue<long>() ?? 0);
        var speaker = Value(entry, "speakerName"); var text = Value(entry, "text") ?? "";
        sb.AppendLine((index++).ToString()).AppendLine($"{start:hh\\:mm\\:ss\\.fff} --> {end:hh\\:mm\\:ss\\.fff}").AppendLine(speaker is null ? text : $"<v {speaker}>{text}</v>").AppendLine();
    }
    return sb.ToString();
}
static string LocateScriptDirectory() => Directory.Exists(Path.Combine(Directory.GetCurrentDirectory(), "scripts")) ? Path.Combine(Directory.GetCurrentDirectory(), "scripts") : Directory.GetCurrentDirectory();
static void Fail(string message, IEnumerable<string> causes, IEnumerable<string> suggestions) { Console.Error.WriteLine($"❌ {message}"); foreach (var c in causes) Console.Error.WriteLine($"  Cause: {c}"); foreach (var s in suggestions) Console.Error.WriteLine($"  Try: {s}"); }
static void PrintHelp() => Console.WriteLine("Usage: get-stream-transcripts.cs [-OutputDir PATH] [-TenantId TENANT]\nDownloads Microsoft Stream video transcripts through Microsoft Graph device-code authentication.");
record Video(string Name, string DriveId, string ItemId, string? WebUrl, string? Created);
record Endpoint(string Label, string Tag, string Uri, string? AccessToken);
record TokenSet(string AccessToken, string? RefreshToken, long ExpiresAt);
