using System.Net;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;

namespace Ace.Crm.Api;

public sealed class ReleaseFunctions
{
    [Function("GetRelease")]
    public async Task<HttpResponseData> GetAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "release")] HttpRequestData request)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "release.json");
        if (!File.Exists(path)) return request.CreateResponse(HttpStatusCode.ServiceUnavailable);
        var response = request.CreateResponse(HttpStatusCode.OK);
        response.Headers.Add("Content-Type", "application/json; charset=utf-8");
        response.Headers.Add("Cache-Control", "no-store");
        await response.WriteStringAsync(await File.ReadAllTextAsync(path));
        return response;
    }
}
