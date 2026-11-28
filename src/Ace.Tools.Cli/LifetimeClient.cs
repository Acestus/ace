using System.Net.Http.Json;
using System.Text.Json;

namespace Ace.Tools.Cli;

internal sealed class LifetimeClient
{
    private readonly HttpClient _http;
    private readonly LifetimeSession _session;
    private readonly Uri _apiBase;

    public LifetimeClient(HttpClient http, LifetimeSession session, Uri apiBase)
    {
        _http = http;
        _session = session;
        _apiBase = apiBase;
    }

    public async Task<JsonDocument> BookAsync(
        string reservationId, string participantId, CancellationToken cancellationToken)
    {
        var uri = new Uri(_apiBase, "sys/registrations/V3/ux/event");
        using var request = CreateRequest(HttpMethod.Post, uri);
        object memberIds = int.TryParse(participantId, out var numericId)
            ? new[] { numericId }
            : new[] { participantId };
        request.Content = JsonContent.Create(new { eventId = reservationId, memberId = memberIds });
        using var response = await _http.SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, "booking", cancellationToken);
        return await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, Uri uri)
    {
        var request = new HttpRequestMessage(method, uri);
        request.Headers.TryAddWithoutValidation("ocp-apim-subscription-key", _session.ApiSubscriptionKey);
        AddHeader(request, "X-LTF-SSOID", _session.SsoId);
        AddHeader(request, "X-LTF-PROFILE", _session.ProfileToken);
        AddHeader(request, "X-LTF-CT", _session.ClientToken);
        AddHeader(request, "X-LTF-JWE", _session.Jwe);
        request.Headers.TryAddWithoutValidation("X-TIMESTAMP", DateTimeOffset.UtcNow.ToString("O"));
        return request;
    }

    private static void AddHeader(HttpRequestMessage request, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }
    }

    private static async Task EnsureSuccessAsync(
        HttpResponseMessage response, string operation, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        throw new HttpRequestException(
            $"Life Time {operation} request failed with {(int)response.StatusCode} {response.ReasonPhrase}. " +
            "The provider response body was not logged.");
    }
}
