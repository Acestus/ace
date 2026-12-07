using System.Text.Json;

namespace Ace.Quality.Gates;

internal static class CrmSmoke
{
    internal static async Task<int> RunAsync()
    {
        var site = RequiredUrl("CRM_SITE_URL");
        var api = RequiredUrl("CRM_API_BASE");
        var expected = JsonSerializer.Deserialize<CrmRelease.Identity>(File.ReadAllText("verified-crm/release.json"));
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(15) };
        for (var attempt = 1; attempt <= 12; attempt++)
        {
            try
            {
                await CheckAsync(client, site, api, expected);
                Console.WriteLine("Live frontend/API identity, CRM route, browser API configuration and CORS checks passed. Manual authenticated browser acceptance remains required.");
                return 0;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException or JsonException)
            {
                Console.Error.WriteLine($"CRM smoke attempt {attempt}/12 failed: {ex.Message}");
                if (attempt < 12) await Task.Delay(TimeSpan.FromSeconds(5));
            }
        }
        return 1;
    }

    internal static async Task CheckAsync(HttpClient client, string site, string api, CrmRelease.Identity? expected)
    {
        foreach (var url in new[] { site + "/release.json", api + "/release" })
        {
            var actual = JsonSerializer.Deserialize<CrmRelease.Identity>(await client.GetStringAsync(url));
            if (expected is null || actual != expected) throw new InvalidDataException("Live release identity mismatch");
        }
        var page = await client.GetStringAsync(site + "/crm.html");
        if (!page.Contains("/crm-config.js") || !page.Contains("/js/crm.js"))
            throw new InvalidDataException("CRM page is missing scripts");
        var config = await client.GetStringAsync(site + "/crm-config.js");
        if (config != $"window.ACE_CRM_API_BASE = {JsonSerializer.Serialize(api)};\n")
            throw new InvalidDataException("Frontend points to a different API");
        using var preflight = new HttpRequestMessage(HttpMethod.Options, api + "/companies");
        preflight.Headers.Add("Origin", site);
        preflight.Headers.Add("Access-Control-Request-Method", "GET");
        preflight.Headers.Add("Access-Control-Request-Headers", "content-type");
        using var options = await client.SendAsync(preflight);
        options.EnsureSuccessStatusCode();
        CheckOrigin(options, site);
        if (!options.Headers.TryGetValues("Access-Control-Allow-Headers", out var headers)
            || !headers.SelectMany(v => v.Split(',')).Any(v => v.Trim().Equals("content-type", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("API CORS preflight rejected content-type");
        using var request = new HttpRequestMessage(HttpMethod.Get, api + "/companies");
        request.Headers.Add("Origin", site);
        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        CheckOrigin(response, site);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        if (body.RootElement.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Company API returned an unexpected response");
    }

    private static void CheckOrigin(HttpResponseMessage response, string site)
    {
        if (!response.Headers.TryGetValues("Access-Control-Allow-Origin", out var origins) || !origins.Contains(site))
            throw new InvalidDataException("API CORS does not allow this site origin");
    }

    private static string RequiredUrl(string name)
    {
        var value = Environment.GetEnvironmentVariable(name)?.TrimEnd('/');
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != "https")
            throw new InvalidDataException($"Missing or invalid {name}");
        return value!;
    }
}
