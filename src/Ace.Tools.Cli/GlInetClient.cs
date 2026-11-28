using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Ace.Tools.Cli;

internal sealed class GlInetClient(HttpClient http, Uri endpoint, string username, string password)
{
    public async Task<JsonElement> GetStatusAsync(CancellationToken cancellationToken)
    {
        var challenge = await CallAsync("challenge", new { username }, 1, cancellationToken);
        var algorithm = challenge.GetProperty("alg").GetInt32();
        var salt = challenge.GetProperty("salt").GetString();
        var nonce = challenge.GetProperty("nonce").GetString();
        if (algorithm is not (1 or 5 or 6)
            || salt is null || !Regex.IsMatch(salt, @"\A[A-Za-z0-9./]{1,16}\z")
            || string.IsNullOrEmpty(nonce))
        {
            throw new InvalidOperationException("The router returned an unsupported login challenge.");
        }

        var hashMethod = challenge.TryGetProperty("hash-method", out var method) ? method.GetString() : "md5";
        var shadow = await CryptPasswordAsync(algorithm, salt, cancellationToken);
        var input = Encoding.UTF8.GetBytes($"{username}:{shadow}:{nonce}");
        var hash = hashMethod switch
        {
            "md5" => MD5.HashData(input),
            "sha256" => SHA256.HashData(input),
            "sha512" => SHA512.HashData(input),
            _ => throw new InvalidOperationException("The router requested an unsupported response hash.")
        };

        var login = await CallAsync("login", new { username, hash = Convert.ToHexStringLower(hash) }, 2, cancellationToken);
        if (!login.TryGetProperty("sid", out var session) || string.IsNullOrEmpty(session.GetString()))
        {
            throw new InvalidOperationException("The router did not issue a session token.");
        }

        return await CallAsync("call", new object[] { session.GetString()!, "system", "get_status", new { } }, 3, cancellationToken);
    }

    private async Task<JsonElement> CallAsync(string method, object parameters, int id, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync(
            endpoint, new { jsonrpc = "2.0", id, method, @params = parameters }, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var root = document.RootElement;
        if (root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object)
        {
            var code = error.TryGetProperty("code", out var value) && value.TryGetInt32(out var number)
                ? $" (JSON-RPC {number})"
                : string.Empty;
            throw new InvalidOperationException($"Router rejected the {method} request{code}.");
        }

        if (!root.TryGetProperty("result", out var result) || result.ValueKind == JsonValueKind.Null)
        {
            throw new InvalidOperationException($"The router returned no result for {method}.");
        }

        return result.Clone();
    }

    private async Task<string> CryptPasswordAsync(int algorithm, string salt, CancellationToken cancellationToken)
    {
        var openssl = Environment.GetEnvironmentVariable("GL_INET_OPENSSL");
        if (string.IsNullOrWhiteSpace(openssl))
        {
            openssl = new[] { "/opt/homebrew/opt/openssl@3/bin/openssl", "/usr/local/opt/openssl@3/bin/openssl" }
                .FirstOrDefault(File.Exists) ?? "openssl";
        }

        var startInfo = new ProcessStartInfo(openssl)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false)
        };
        foreach (var argument in new[] { "passwd", $"-{algorithm}", "-salt", salt, "-stdin" })
        {
            startInfo.ArgumentList.Add(argument);
        }
        startInfo.Environment.Remove("GL_INET_ADMIN_PASSWORD");

        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Win32Exception ex)
        {
            throw new InvalidOperationException("Install OpenSSL or set GL_INET_OPENSSL to its executable path.", ex);
        }

        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errors = process.StandardError.ReadToEndAsync(cancellationToken);
        try
        {
            await process.StandardInput.WriteLineAsync(password.AsMemory(), cancellationToken);
            process.StandardInput.Close();
            await process.WaitForExitAsync(cancellationToken);
            await errors;
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill();
            }
            throw;
        }

        var shadow = (await output).Trim();
        if (process.ExitCode != 0 || !shadow.StartsWith($"${algorithm}${salt}$", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("OpenSSL could not hash the router password. Set GL_INET_OPENSSL to an OpenSSL 3 executable.");
        }

        return shadow;
    }
}
