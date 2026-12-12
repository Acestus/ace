# CI and deployment workflows

The legacy CRM website/API release pipeline has been retired. Its dedicated
candidate packaging, Azure deployment, stage promotion, restore, and preview
workflows are no longer available. The CRM application remains in the
repository for local development.

Use the CLI-backed quality gate workflows for repository work:

| Workflow | CLI action | Purpose |
| --- | --- | --- |
| `preflight.yaml` | `preflight` | Pull request checks: inner-loop score tests and CLI build |
| `postflight.yaml` | `postflight` | Broader checks after pushes: inner-loop and Gherkin score tests, then CLI build |
| `test-acceptance.yaml` | `acceptance --environment <dev|stg|prd>` | Manually run acceptance tests for an environment |
| `promote.yaml` | `promote --environment <dev|stg|prd>` | Run postflight checks for a promotion target and publish the CLI artifact |

The published application artifact is the Ace Tools CLI, written to
`artifacts/ace-tools-cli/<environment>/`. These workflows do not deploy the
CRM frontend, CRM API, or Azure infrastructure.

Run the same actions locally from the repository root:

```bash
dotnet run --project scripts/Ace.Quality.Gates/Ace.Quality.Gates.csproj -- preflight
dotnet run --project scripts/Ace.Quality.Gates/Ace.Quality.Gates.csproj -- postflight
dotnet run --project scripts/Ace.Quality.Gates/Ace.Quality.Gates.csproj -- acceptance --environment dev
dotnet run --project scripts/Ace.Quality.Gates/Ace.Quality.Gates.csproj -- promote --environment dev
dotnet run --project scripts/Ace.Quality.Gates/Ace.Quality.Gates.csproj -- deploy-net-app --environment dev
```

The CRM app's local run instructions are in [crm-platform.md](../architecture/crm-platform.md).
