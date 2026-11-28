# Router and DNS CLI

Run these commands from the Ace repository with the .NET 11 SDK. The CLI loads `.env` from the repo root. Environment variables already set in the shell take precedence.

## GL.iNet router

Set `GL_INET_URL` to the GL.iNet admin base URL and `GL_INET_ADMIN_PASSWORD` to the admin password. The username defaults to `root`. Set `GL_INET_USERNAME` to use a different account.

Use HTTPS with a trusted router certificate, or HTTP over a trusted Tailscale connection. The CLI uses the router's GL.iNet 4.x `/rpc` endpoint and runs OpenSSL locally to compute the login response. On macOS, it detects the standard Homebrew OpenSSL 3 installation. Set `GL_INET_OPENSSL` to the executable path when your installation is elsewhere.

```bash
dotnet run --project src/Ace.Tools.Cli -- glinet status
```

`status` prints the authenticated system status as JSON. It uses the GL.iNet admin API and does not need an SSH account.

## DNSimple

Set `DNSIMPLE_TOKEN` to a DNSimple API token with read access to the zones you need. Set `DNSIMPLE_ACCOUNT_ID` or pass `--account <id>` when using a user token. An account token can supply its own account ID through `whoami`.

```bash
dotnet run --project src/Ace.Tools.Cli -- dnsimple whoami
dotnet run --project src/Ace.Tools.Cli -- dnsimple accounts
dotnet run --project src/Ace.Tools.Cli -- dnsimple zones
dotnet run --project src/Ace.Tools.Cli -- dnsimple records --zone example.com
```

Each command prints JSON. Zone and record listings follow all result pages. For the DNSimple sandbox, set `DNSIMPLE_SANDBOX_TOKEN` and optionally `DNSIMPLE_SANDBOX_ACCOUNT_ID`, then add `--sandbox` to the command.

Keep credentials in the ignored `.env` or the process environment. See the [environment template](../../.env.example) and the [DNSimple API v2 reference](https://developer.dnsimple.com/v2/).
