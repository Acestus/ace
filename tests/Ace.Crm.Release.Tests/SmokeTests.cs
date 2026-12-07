using System.Net;
using System.Text.Json;
using Ace.Quality.Gates;

internal static class SmokeTests
{
    internal static async Task RunAsync(CrmRelease.Identity release)
    {
        using (var client = new HttpClient(new FakeReleaseHost(release, null)))
            await CrmSmoke.CheckAsync(client, "https://site.test", "https://api.test/api", release);
        Console.WriteLine("PASS live release and browser API checks");
        foreach (var defect in new[] { "stale-api", "stale-site", "wrong-config", "missing-cors", "preflight", "api-error", "html-api" })
        {
            using var client = new HttpClient(new FakeReleaseHost(release, defect));
            try { await CrmSmoke.CheckAsync(client, "https://site.test", "https://api.test/api", release); }
            catch (Exception ex) when (ex is InvalidDataException or HttpRequestException or JsonException)
            { Console.WriteLine("PASS rejected live " + defect); continue; }
            throw new Exception("Accepted invalid live deployment: " + defect);
        }
    }

    private sealed class FakeReleaseHost(CrmRelease.Identity release, string? defect) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.AbsoluteUri;
            var body = url switch
            {
                "https://site.test/release.json" => JsonSerializer.Serialize(defect == "stale-site" ? release with { ProducerRun = "old" } : release),
                "https://api.test/api/release" => JsonSerializer.Serialize(defect == "stale-api" ? release with { ProducerRun = "old" } : release),
                "https://site.test/crm.html" => "<script src='/crm-config.js'></script><script src='/js/crm.js'></script>",
                "https://site.test/crm-config.js" => $"window.ACE_CRM_API_BASE = {JsonSerializer.Serialize(defect == "wrong-config" ? "https://other.test/api" : "https://api.test/api")};\n",
                "https://api.test/api/companies" => defect == "html-api" ? "<html>login</html>" : "[]",
                _ => throw new Exception("Unexpected smoke request " + url)
            };
            var response = new HttpResponseMessage(defect == "api-error" && url.EndsWith("companies")
                ? HttpStatusCode.InternalServerError : HttpStatusCode.OK) { Content = new StringContent(body) };
            if (request.Headers.Contains("Origin") && defect != "missing-cors")
                response.Headers.Add("Access-Control-Allow-Origin", "https://site.test");
            if (request.Method == HttpMethod.Options && defect != "preflight")
                response.Headers.Add("Access-Control-Allow-Headers", "Content-Type");
            return Task.FromResult(response);
        }
    }
}
