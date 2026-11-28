using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Ace.Tools.Cli;

internal sealed class DnsimpleClient(HttpClient http, Uri endpoint, string token)
{
    public Task<JsonElement> GetIdentityAsync(CancellationToken cancellationToken) =>
        GetDataAsync("whoami", cancellationToken);

    public Task<JsonElement> GetAccountsAsync(CancellationToken cancellationToken) =>
        GetDataAsync("accounts", cancellationToken);

    public Task<JsonElement[]> GetZonesAsync(long accountId, CancellationToken cancellationToken) =>
        GetAllPagesAsync($"{accountId.ToString(CultureInfo.InvariantCulture)}/zones", cancellationToken);

    public Task<JsonElement[]> GetRecordsAsync(long accountId, string zone, CancellationToken cancellationToken) =>
        GetAllPagesAsync(
            $"{accountId.ToString(CultureInfo.InvariantCulture)}/zones/{Uri.EscapeDataString(zone)}/records",
            cancellationToken);

    private async Task<JsonElement> GetDataAsync(string path, CancellationToken cancellationToken)
    {
        var envelope = await GetAsync(path, cancellationToken);
        return envelope.GetProperty("data");
    }

    private async Task<JsonElement[]> GetAllPagesAsync(string path, CancellationToken cancellationToken)
    {
        var items = new List<JsonElement>();
        for (var page = 1; ; page++)
        {
            var result = await GetAsync(
                FormattableString.Invariant($"{path}?per_page=100&page={page}"), cancellationToken);
            items.AddRange(result.GetProperty("data").EnumerateArray());
            var pagination = result.GetProperty("pagination");
            if (pagination.GetProperty("current_page").GetInt32() != page)
            {
                throw new InvalidOperationException("DNSimple returned an unexpected page.");
            }
            if (page >= pagination.GetProperty("total_pages").GetInt32())
            {
                return items.ToArray();
            }
        }
    }

    private async Task<JsonElement> GetAsync(string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint, path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var response = await http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        return document.RootElement.Clone();
    }
}
