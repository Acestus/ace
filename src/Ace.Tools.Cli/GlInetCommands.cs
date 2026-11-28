using System.Text.Json;

namespace Ace.Tools.Cli;

internal static class GlInetCommands
{
    public static async Task<int> RunAsync(
        string[] args, TextWriter stdout, TextWriter stderr, CancellationToken cancellationToken)
    {
        if (args.Length == 0 || CommandHelpers.HasOption(args, "--help", "-h"))
        {
            PrintHelp(stdout);
            return 0;
        }

        if (args is not ["status"])
        {
            stderr.WriteLine("Usage: glinet status");
            return 2;
        }

        try
        {
            var url = Environment.GetEnvironmentVariable("GL_INET_URL");
            if (!Uri.TryCreate(url, UriKind.Absolute, out var baseUri)
                || baseUri.Scheme is not ("http" or "https")
                || baseUri.Host.Length == 0 || baseUri.UserInfo.Length != 0
                || baseUri.AbsolutePath != "/" || baseUri.Query.Length != 0 || baseUri.Fragment.Length != 0)
            {
                throw new InvalidOperationException("Set GL_INET_URL to the router's base URL, such as https://router.example.");
            }

            var password = Environment.GetEnvironmentVariable("GL_INET_ADMIN_PASSWORD");
            if (string.IsNullOrEmpty(password) || password.Contains('\r') || password.Contains('\n'))
            {
                throw new InvalidOperationException("Set GL_INET_ADMIN_PASSWORD to the router's admin password.");
            }

            var username = Environment.GetEnvironmentVariable("GL_INET_USERNAME") ?? "root";
            using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
            {
                Timeout = TimeSpan.FromSeconds(10)
            };
            var router = new GlInetClient(client, new Uri(baseUri, "rpc"), username, password);
            var result = await router.GetStatusAsync(cancellationToken);
            stdout.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            stderr.WriteLine("GL.iNet API request timed out.");
            return 1;
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or JsonException or KeyNotFoundException or IOException)
        {
            stderr.WriteLine($"GL.iNet API error: {ex.Message}");
            return 1;
        }
    }

    public static void PrintHelp(TextWriter stdout)
    {
        stdout.WriteLine("glinet status    Read system status through the GL.iNet 4.x API");
        stdout.WriteLine("Set GL_INET_URL and GL_INET_ADMIN_PASSWORD in .env.");
        stdout.WriteLine("GL_INET_USERNAME defaults to root. GL_INET_OPENSSL can select an OpenSSL 3 executable.");
    }
}
