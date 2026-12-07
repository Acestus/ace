---
version: 1
tags:
  - azure-static-web-apps
  - github-actions
  - continuous-delivery
  - infrastructure
---

Azure Static Web Apps continuous delivery pipeline

**Status:** Implemented locally; pending merge, environment configuration, and live validation · November 12, 2026

Build one candidate, collect automated evidence, and promote that candidate through the same deployment process. This follows the deployment-pipeline principles in [Dave Farley's original paper](https://continuousdelivery.com/wp-content/uploads/2010/01/The-Deployment-Pipeline-by-Dave-Farley-2007.pdf).

## Minimize SWA resources

Reuse one existing SWA per application. Production uses its default environment; `development`, `staging`, and `pr-<number>` are named environments in that same resource. Closing a PR removes only its named environment. No workflow creates another SWA resource.

The defaults remain `swa-crm-dev-scus-001` in `rg-crm-dev` for Ace and `swa-journal-prd-scus-001` in `rg-journal-prd` for Journal. The CRM resource's historical name does not determine which named environment receives a deployment.

Named environments share their parent resource and deployment credential; they are not independent Azure security boundaries. Development, staging, and PR previews consume the plan's [preview-environment quota](https://learn.microsoft.com/en-us/azure/static-web-apps/quotas). Keep the number of concurrent previews within that quota. Cleanup is idempotent if a PR was never deployed.

CRM still uses a separate Function App. Configure distinct API/data targets for development, staging, production, and each PR. This adds no SWA resources. Journal's managed API configuration and data permissions also need appropriate separation between named environments.

## The nine entry points

These files and display names are identical in both repositories:

| Workflow | Trigger and responsibility |
| --- | --- |
| `Test-PullRequest.yaml` | PR opened, updated, or reopened against main: unprivileged tests, build, and retained PR candidate |
| `Deploy-PullRequest.yaml` | Manual deployment of a successful candidate for the current open, same-repository PR; trusted PR-close event removes `pr-<number>` |
| `Publish-Development.yaml` | Main push: qualify, package once, verify, deploy to `development`, run live checks, retain successful-stage evidence |
| `Test-Development.yaml` | Manually repeat live checks against an identified, previously successful development release |
| `Promote-Staging.yaml` | Promote a development-tested candidate to `staging`, test it there, retain stage evidence |
| `Promote-Production.yaml` | Require successful staging evidence for the same candidate, then deploy to the default production environment and test it |
| `Test-Production.yaml` | Manually repeat live checks against an identified, previously successful production release |
| `Restore-Production.yaml` | Restore a previously successful production candidate through the same verification, deployment, and test path |
| `Update-Infrastructure.yaml` | Apply a reviewed IaC commit and environment-specific parameters independently of application release |

`_Qualify.yaml` implements the commit stage. `_Deliver.yaml` implements verification, deployment, and live checks for every stage. The production action does not rebuild source. Existing Ace Tools CLI scoring/build workflows remain separate from these SWA entry points.

## Artifact and promotion rules

Main candidates must come from a main **push** to `Publish-Development.yaml`. PR candidates must come from `Test-PullRequest.yaml`, belong to the requested PR, and match its current open head. Fork previews are rejected by the deployment policy. PR code is never checked out or executed by a privileged delivery job.

A development publication can verify its own in-progress run only after its qualification job succeeds. Every later stage requires a completed successful producer. A successful staging receipt is mandatory for production promotion; a prior successful production receipt is mandatory for restore. Standalone test results cannot substitute for promotion evidence.

Receipts bind repository, source commit, source run and attempt, archive SHA-256, stage, and evidence run and attempt. They also record deployed URLs. Changing any of those identity fields invalidates the evidence.

Artifacts are named by run attempt:

- Ace: `crm-release-attempt-<attempt>`, containing `release.zip` and its checksum.
- Journal: `consolidated-site-attempt-<attempt>`, containing `site.tar` and release inventories.
- Successful delivery: `receipt-<stage>-attempt-<attempt>`.

Main candidates and receipts have 90-day retention; PR candidates have 7-day retention. Re-running a producer changes its attempt identity; evidence for an earlier attempt will not validate against the latest attempt. Preserve successful candidate runs for recovery and select a new qualified run for new changes.

CRM's archive contains the same API ZIP and frontend application for all stages. Only the declared `crm-config.js` template is bound to the target API URL during deployment. The original archive remains unchanged. The API configuration and its SHA-256 are retained alongside the receipt. Tests verify that this binding leaves every other packaged file unchanged. Local development settings are excluded from publishing and rejected by the packager.

Journal builds with a relative base URL so the same site package works on all named environments. Private release metadata remains protected.

## GitHub and Azure setup

The workflow changes do not create Azure resources or alter GitHub environment protection settings. Configure these before enabling the first main publication:

| Logical stage | Ace GitHub environment | Journal GitHub environment | SWA environment |
| --- | --- | --- | --- |
| Development | `dev` | `development` | `development` |
| Staging | `stg` | `staging` | `staging` |
| Production | `prd` | `production` | Default production environment |
| PR | `pull-request` | `pull-request` | `pr-<number>` |

Set shared repository variables `SWA_NAME` and `SWA_RESOURCE_GROUP` if the defaults above differ. Keep these pointed to the same SWA across stages. Set `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, and `AZURE_SUBSCRIPTION_ID` in each GitHub environment, with matching federated identity subjects and appropriate permissions. Apply branch restrictions and required reviewers to control privileged operations. The production environment should permit main releases only.

`RESOURCE_GROUP` identifies the IaC/API target group and may differ by environment from the shared SWA group. Ace development defaults to `rg-crm-dev`; Journal defaults to `rg-journal-prd`. Configure other API/IaC groups explicitly.

For Ace, set `FUNCTION_APP_NAME` in staging and production. Development defaults to `func-crm-dev-scus-001`. The PR environment requires `FUNCTION_APP_NAME_PREFIX`; the target is that prefix followed by the numeric PR number. These targets must already exist and use suitable test or production data independently. Do not point multiple stages to the same Function App: uploading preview API code would replace that backend.

Infrastructure needs `IAC_TEMPLATE` and, when applicable, `IAC_PARAMETERS_FILE`, relative to the reviewed `Acestus/acestus-iac` commit. Only Ace development has a default template: `stacks-bicep/rg-crm-dev/main.bicep`. Other stages and Journal require explicit configuration. The resource group must exist. Templates must reuse the shared SWA rather than provision a new SWA per stage. Use environment-specific parameter files for API/data resources.

Set `IAC_READ_TOKEN` if private cross-repository checkout requires a scoped read credential. `Update-Infrastructure` inspects the template before Azure login. For CRM it also merges the exact named-site origin into the selected API's CORS list. Configure any custom site domains separately. This preserves CORS configuration rather than replacing its allowed-origin list.

All stateful delivery, standalone test, infrastructure, and preview cleanup jobs share a concurrency lock per repository. This prevents operations on the shared app from racing. GitHub concurrency is not a guaranteed FIFO queue; avoid dispatching multiple pending releases at once.

## Release commands

Inspect the main publication and independently verify the downloaded archive. Replace every placeholder before running:

```bash
gh run view <source-run-id>
gh run download <source-run-id> --name crm-release-attempt-<attempt> --dir /tmp/crm-review-<source-run-id>
sha256sum /tmp/crm-review-<source-run-id>/release.zip
```

For Journal, use `consolidated-site-attempt-<attempt>` and `site.tar`. The adjacent checksum and workflow summary are conveniences; independently inspect the selected source and package before recording its digest.

```bash
gh workflow run Promote-Staging.yaml --ref main \
  -f source_run_id='<source-run-id>' -f archive_sha256='<verified-digest>'

gh workflow run Promote-Production.yaml --ref main \
  -f source_run_id='<same-source-run-id>' -f archive_sha256='<same-digest>' \
  -f evidence_run_id='<successful-staging-run-id>'
```

Test development with the same source run and digest. Test production additionally selects its successful production run. Restore selects the original candidate and its earlier successful production receipt:

```bash
gh workflow run Restore-Production.yaml --ref main \
  -f source_run_id='<known-good-source-run-id>' -f archive_sha256='<known-good-digest>' \
  -f evidence_run_id='<prior-successful-production-run-id>'
```

For a PR, select a successful `Test-PullRequest` run and pass its current PR number, source run, and digest to `Deploy-PullRequest.yaml`. Deployments are manual because the retained package needs review and the target API/data infrastructure must be ready. Closing the PR triggers cleanup from trusted base-branch workflow code; that path performs no PR checkout, download, build, or candidate execution.

## Acceptance and recovery boundaries

CRM live checks verify matching frontend/API identities, the CRM route, environment API binding, CORS preflight, and company reads without logging company data. Journal checks exact public-page bytes and anonymous denial on private site and API routes. Every delivery runs these checks before producing successful-stage evidence.

These checks are not a complete business acceptance suite. Complete authenticated browser journeys and independently inspect access policy before claiming acceptance. Journal's authorized reader must also verify the protected release identity. Automated promotion evidence establishes that the implemented checks passed; it does not invent coverage for those remaining journeys.

A failed CRM upload can leave only the API updated. Restore the prior compatible frontend/API pair through `Restore-Production`, then repeat checks. Application recovery does not reverse infrastructure changes, migrations, or data changes. Those require compatible schemas and their own recovery plan.

After adopting these filenames, qualify a fresh main candidate. Earlier workflow paths and unrecorded historical releases are not accepted as stage evidence. The first successful production promotion establishes the baseline for future restores.

## Local validation

Ace needs .NET 10, Bun 1.3.14, Hugo 0.164.0 extended, PlantUML, and Graphviz:

```bash
dotnet run --project scripts/Ace.Quality.Gates/Ace.Quality.Gates.csproj -- crm-qualify
dotnet run --project tests/Ace.Crm.Release.Tests/Ace.Crm.Release.Tests.csproj
```

Use a disposable checkout for qualification because it rebuilds generated site files. Journal retains its build, calendar, and privacy checks and runs:

```bash
python3 -m unittest discover -s tests -p 'test_release*.py'
```

Run `actionlint` over all changed workflow files. Cloud deployments, environment protection rules, identities, and live named-environment behavior still require deployment-time verification.
