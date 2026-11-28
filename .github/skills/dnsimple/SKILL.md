---
name: dnsimple
description: Verify DNSimple API access or inspect accounts, DNS zones, and zone records using the Ace CLI.
---

# DNSimple

Run `dotnet run --project src/Ace.Tools.Cli -- dnsimple <command>` from the repo root. Use `whoami` to verify the token, `accounts` to find an account ID, `zones` to list zones, and `records --zone <name>` to read records. These commands return JSON.

Use [Router and DNS CLI](../../../docs/cli/router-and-dns.md#dnsimple) for account selection and sandbox settings. The CLI currently supports read operations.
