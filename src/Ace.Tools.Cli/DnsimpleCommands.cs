using System.Globalization;
using System.Text.Json;

namespace Ace.Tools.Cli;

internal static class DnsimpleCommands
{
    public static async Task<int> RunAsync(
        string[] args, TextWriter stdout, TextWriter stderr, CancellationToken cancellationToken)
    {
        if (args.Length == 0 || CommandHelpers.HasOption(args, "--help", "-h"))
        {
            PrintHelp(stdout);
            return 0;
        }

        if (args[0] is not ("whoami" or "accounts" or "zones" or "records"))
        {
            stderr.WriteLine($"Unknown dnsimple command: {args[0]}");
            return 2;
        }

        try
        {
            var sandbox = CommandHelpers.HasOption(args, "--sandbox");
            var token = sandbox
                ? Environment.GetEnvironmentVariable("DNSIMPLE_SANDBOX_TOKEN")
                : Environment.GetEnvironmentVariable("DNSIMPLE_TOKEN")
                    ?? Environment.GetEnvironmentVariable("DNSIMPLE_ACCESS_TOKEN");
            if (string.IsNullOrWhiteSpace(token))
            {
                throw new InvalidOperationException($"Set {(sandbox ? "DNSIMPLE_SANDBOX_TOKEN" : "DNSIMPLE_TOKEN")} to a DNSimple API token.");
            }
            var endpoint = new Uri(sandbox ? "https://api.sandbox.dnsimple.com/v2/" : "https://api.dnsimple.com/v2/");
            using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            {
                Timeout = TimeSpan.FromSeconds(15)
            };
            var client = new DnsimpleClient(http, endpoint, token);
            var zone = args[0] == "records" ? CommandHelpers.GetRequiredOptionValue(args, "--zone").TrimEnd('.') : null;
            if (zone is not null && Uri.CheckHostName(zone) != UriHostNameType.Dns)
            {
                throw new InvalidOperationException("Pass a DNS zone name to --zone, such as example.com.");
            }

            object output = args[0] switch
            {
                "whoami" => await client.GetIdentityAsync(cancellationToken),
                "accounts" => await client.GetAccountsAsync(cancellationToken),
                "zones" => await client.GetZonesAsync(await ResolveAccountAsync(client, args, sandbox, cancellationToken), cancellationToken),
                _ => await client.GetRecordsAsync(await ResolveAccountAsync(client, args, sandbox, cancellationToken), zone!, cancellationToken)
            };
            stdout.WriteLine(JsonSerializer.Serialize(output, new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            stderr.WriteLine("DNSimple API request timed out.");
            return 1;
        }
        catch (FormatException)
        {
            stderr.WriteLine("DNSimple API error: Invalid token or response format.");
            return 1;
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or JsonException or KeyNotFoundException or IOException)
        {
            stderr.WriteLine($"DNSimple API error: {ex.Message}");
            return 1;
        }
    }

    private static async Task<long> ResolveAccountAsync(
        DnsimpleClient client, string[] args, bool sandbox, CancellationToken cancellationToken)
    {
        var value = CommandHelpers.GetOptionValue(args, "--account")
            ?? Environment.GetEnvironmentVariable(sandbox ? "DNSIMPLE_SANDBOX_ACCOUNT_ID" : "DNSIMPLE_ACCOUNT_ID");
        if (!string.IsNullOrWhiteSpace(value) || CommandHelpers.HasOption(args, "--account"))
        {
            if (long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var accountId) && accountId > 0)
            {
                return accountId;
            }
            throw new InvalidOperationException("The DNSimple account ID must be a positive integer.");
        }

        var identity = await client.GetIdentityAsync(cancellationToken);
        if (identity.TryGetProperty("account", out var account) && account.ValueKind == JsonValueKind.Object
            && account.TryGetProperty("id", out var id) && id.TryGetInt64(out var inferredId) && inferredId > 0)
        {
            return inferredId;
        }
        throw new InvalidOperationException("Pass --account <id> or set the account ID in .env. Use dnsimple accounts to list available IDs.");
    }

    public static void PrintHelp(TextWriter stdout)
    {
        stdout.WriteLine("dnsimple whoami [--sandbox]");
        stdout.WriteLine("dnsimple accounts [--sandbox]");
        stdout.WriteLine("dnsimple zones [--account <id>] [--sandbox]");
        stdout.WriteLine("dnsimple records --zone <name> [--account <id>] [--sandbox]");
        stdout.WriteLine("Set DNSIMPLE_TOKEN and optionally DNSIMPLE_ACCOUNT_ID in .env.");
        stdout.WriteLine("Sandbox uses DNSIMPLE_SANDBOX_TOKEN and DNSIMPLE_SANDBOX_ACCOUNT_ID.");
    }
}
