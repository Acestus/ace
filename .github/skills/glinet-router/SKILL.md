---
name: glinet-router
description: Read GL.iNet router system status or verify GL.iNet admin API connectivity using the Ace CLI.
---

# GL.iNet router

Run `dotnet run --project src/Ace.Tools.Cli -- glinet status` from the repo root. The command reads system status as JSON through the GL.iNet 4.x API. Use the router URL and admin password already configured in `.env`.

Use [Router and DNS CLI](../../../docs/cli/router-and-dns.md#glinet-router) for setup, transport, and OpenSSL requirements. Firmware upgrades, LuCI changes, and SSH provisioning are outside this command's scope.
