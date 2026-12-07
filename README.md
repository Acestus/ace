# Ace — Personal Workflow Toolkit

A file-driven personal kanban for engineers who live in the terminal.

Tickets, time logs, and follow-ups are markdown files. A .NET CLI and GitHub Copilot skills wrap daily operations: dispatching work, logging time, investigating tickets, publishing to Notion, and closing out the day. SQLite is the local source of truth for lane state, worklogs, and operational history.

This is the personal (Acestus) fork of the workflow-toolkit. It uses Linear + Notion instead of Jira/Confluence and adds IaC for Azure Static Web Apps.

---

## What's Inside

| Layer | What it does |
|---|---|
| **CLI** (`src/Ace.Tools.Cli/`) | .NET command surface — Linear, rounds (SQLite), GitHub, legacy runner |
| **Hugo sites** (`content/`, `layouts/`, `archetypes/`, `sites/journal/`) | Ace site scaffold at the repo root plus the separate Journal site root |
| **Web workspace** (`web/`) | Bun/TypeScript source tree for front-end assets |
| **Skills** (`.github/skills/`, `.agents/skills/`) | Copilot instructions are exposed to Codex through links in `.agents/skills/`. Shared skill sources also live in `skills/`. |
| **Instructions** (`.github/instructions/`) | File-pattern-scoped rules for AI assistance |
| **Quality Gates** (`scripts/Ace.Quality.Gates/`) | C# gate orchestration for preflight/postflight/promote/deploy |
| **Quality Scoring Tests** (`tests/Quality.Reqnroll.Score.Tests/`) | Reqnroll/xUnit-based inner-loop and outer-loop score generation |
| **IaC** (`.azure/`) | Azure Static Web App config and identity |

---

## The Core Mental Model

### SQLite as source of truth

Lane claims and worklogs persist in `~/.ace/rounds.db`.

```bash
dotnet run --project src/Ace.Tools.Cli -- rounds status
sqlite3 ~/.ace/rounds.db "SELECT * FROM worklogs ORDER BY ts DESC LIMIT 20;"
```

### File-driven issue state

| State lives in | Synced to |
|---|---|
| `issues/<KEY>/<KEY>.md` | Linear (via CLI) |
| `planner/MM-DD.org` | Local time log |
| `notion/<title>.md` | Notion (via notion-writer skill) |

### Flow labels

| Label | Meaning |
|---|---|
| `flow:queue` | In the backlog |
| `flow:active` | Currently working it |
| `flow:waiting` | Blocked externally |
| `flow:done` | Closed |

**WIP limit: 5** — one lane per tab, one ticket per lane.

---

## Getting Started

### 1. Clone and configure

```bash
git clone https://github.com/Acestus/workflow-toolkit.git ace
cd ace
cp .env.example .env
# Fill in LINEAR_API_KEY, NOTION_API_KEY, GITHUB_TOKEN, Azure creds
```

### 2. Build the CLI

```bash
dotnet build src/Ace.Tools.Cli
```

### 3. Verify

```bash
dotnet run --project src/Ace.Tools.Cli -- --help
dotnet run --project src/Ace.Tools.Cli -- rounds status
dotnet run --project scripts/Ace.Quality.Gates/Ace.Quality.Gates.csproj -- preflight
./scripts/build-site.sh
```

---

## Trunk CI/CD + Environment Flow

This repo uses trunk-based workflows with `.yaml` workflow files:

| Workflow | Trigger | Purpose |
|---|---|---|
| `preflight.yaml` | PRs to `dev`, `main`, `release/*` | Fast quality gate (C#-driven) |
| `postflight.yaml` | Pushes to `dev`, `main`, `release/*` | Full quality gate + .NET artifact publish |
| `promote.yaml` | Manual dispatch | Promote and publish artifacts for `dev/stg/prd` |
| `test-acceptance.yaml` | Manual dispatch | Run outer-loop acceptance score tests for `dev/stg/prd` |

Branch to environment mapping:

| Branch | Environment |
|---|---|
| `dev` | `dev` |
| `release/*` | `stg` |
| `main` | `prd` |

All gate orchestration is in C#:

```bash
dotnet run --project scripts/Ace.Quality.Gates/Ace.Quality.Gates.csproj -- preflight
dotnet run --project scripts/Ace.Quality.Gates/Ace.Quality.Gates.csproj -- postflight
dotnet run --project scripts/Ace.Quality.Gates/Ace.Quality.Gates.csproj -- promote --environment dev
dotnet run --project scripts/Ace.Quality.Gates/Ace.Quality.Gates.csproj -- deploy-net-app --environment dev
```

---

## Inner-Loop and Outer-Loop Testing

Quality scoring commands:

```bash
dotnet test tests/Quality.Reqnroll.Score.Tests/Quality.Reqnroll.Score.Tests.csproj \
  --filter "TestCategory=inner-loop-score|Category=inner-loop-score"

dotnet test tests/Quality.Reqnroll.Score.Tests/Quality.Reqnroll.Score.Tests.csproj \
  --filter "TestCategory=outer-loop-gherkin-score|Category=outer-loop-gherkin-score"
```

Reports are generated under `docs/testing/`:

- `inner-loop-score.md` / `inner-loop-score.json`
- `outer-loop-gherkin-score.md` / `outer-loop-gherkin-score.json`

---

## CLI Reference

```bash
# Linear
dotnet run --project src/Ace.Tools.Cli -- linear get-issue --key ACE-42
dotnet run --project src/Ace.Tools.Cli -- linear search --state "In Progress"
dotnet run --project src/Ace.Tools.Cli -- linear set-flow --key ACE-42 --flow done
dotnet run --project src/Ace.Tools.Cli -- linear dispatch-next --activate

# Rounds (SQLite-backed lane management)
dotnet run --project src/Ace.Tools.Cli -- rounds start --lane 1
dotnet run --project src/Ace.Tools.Cli -- rounds start --lane 2 --key ACE-42
dotnet run --project src/Ace.Tools.Cli -- rounds transition --lane 1 --flow done
dotnet run --project src/Ace.Tools.Cli -- rounds status

# GitHub
dotnet run --project src/Ace.Tools.Cli -- github issues list
dotnet run --project src/Ace.Tools.Cli -- github review-pr --pr 42
dotnet run --project src/Ace.Tools.Cli -- qeepsake --help
dotnet run --project src/Ace.Tools.Cli -- qeepsake next
dotnet run --project src/Ace.Tools.Cli -- qeepsake answer --journal Caroline --question-id 123 --response-file /path/to/lightly-cleaned-answer.txt --dry-run

# Practical Cloud Systems content funnel
dotnet run --project src/Ace.Tools.Cli -- content init
dotnet run --project src/Ace.Tools.Cli -- content idea add --title "What does a cloud engineer actually do?" --pillar "Cloud Careers" --viewer "cloud beginner"
dotnet run --project src/Ace.Tools.Cli -- content icahn score --id pcs-001 --views 100000 --subs 1000 --demand 9 --pain 8 --content-signal 10 --packaging-upside 8 --monetization 7 --repurposing 9
dotnet run --project src/Ace.Tools.Cli -- content draft --id pcs-001
dotnet run --project src/Ace.Tools.Cli -- content distribute --id pcs-001 --channel linkedin --source-url "https://youtube.com/..."

# Full help
dotnet run --project src/Ace.Tools.Cli -- --help
dotnet run --project src/Ace.Tools.Cli -- rounds --help
dotnet run --project src/Ace.Tools.Cli -- linear --help
dotnet run --project src/Ace.Tools.Cli -- content --help
```

`Ace.Tools.Cli` auto-loads `.env` from the repo root and handles Linear, GitHub, workflow state, and file-backed Practical Cloud Systems content operations directly.

### Router and DNS

Use the Ace CLI to read GL.iNet system status and list DNSimple accounts, zones, and records.

```bash
dotnet run --project src/Ace.Tools.Cli -- glinet status
dotnet run --project src/Ace.Tools.Cli -- dnsimple zones
dotnet run --project src/Ace.Tools.Cli -- dnsimple records --zone example.com
```

See [Router and DNS CLI](docs/cli/router-and-dns.md) for configuration and sandbox usage.

### Life Time schedules and reservations

Read scheduled classes from a Life Time club's public schedule. Use the
`state/club-slug` route or the official club page URL; times are local to the club.
This lists scheduled classes, not open reservation capacity.

```bash
dotnet run --project src/Ace.Tools.Cli -- lifetime availability \
  --club tx/flower-mound --activity GTX --date 2026-12-04
```

Install the Playwright browser once after building the CLI:

```bash
pwsh src/Ace.Tools.Cli/bin/Debug/net11.0/playwright.ps1 install chromium
```

Availability does not require credentials or an API key. The `lifetime book`
command remains API-backed and requires the Life Time credentials and API
subscription key in `.env`; booking still requires `--confirm`.

Capture today's GTX workout from the signed-in Life Time Android app using its
accessibility tree (not OCR). The command is read-only and updates
`content/references/gtx-daily-workouts.md` idempotently:

```bash
dotnet run --project src/Ace.Tools.Cli -- lifetime workout
dotnet run --project src/Ace.Tools.Cli -- lifetime workout --date 2026-12-05 --json
```

Set `LIFE_TIME_ANDROID_SERIAL` to the explicitly selected, authorized Android
device or emulator. Set `LIFE_TIME_ADB_PATH` if `adb` is not on `PATH`. The app
must already be installed and signed in. If the workout text is not present in
the accessibility tree, the command stops without changing the log; it does
not fall back to OCR.

### Nextcloud and Azure Archive backups

Use the .NET CLI to inspect Violet's Nextcloud, manage maintenance mode, and archive Nextcloud or the Mac mini's SD card in Azure. See the [Nextcloud and Azure Archive runbook](docs/cli/nextcloud-and-backups.md).

---

## Daily Workflow

```bash
"start my day"              # → start-my-day: board + planner note
"start rounds 1"            # → rounds: dispatch next ticket into lane 1
"log 30m on ACE-42"         # → linear-worklog: logs time + comment
"this one's done"           # → rounds transition --lane N --flow done
"end my day"                # → end-my-day: standup, commit worklogs
```

---

## Skill Reference

| Skill | When to use |
|---|---|
| `start-my-day` | Morning setup |
| `end-my-day` | EOD standup + commit |
| `rounds` | Lane rotation — one ticket per lane |
| `linear-dispatcher` | Pull next queue ticket |
| `linear-worklog` | Log time + comments |
| `linear-backlog` | Create issues with Eisenhower scoring |
| `ticket-investigator` | Structured ticket investigation |
| `weekly-summary` | Brag doc / sprint summary |
| `waiting-ticket-followup` | Follow up on stale flow:waiting |
| `outbox-refresh` | Per-stakeholder status cards |
| `knowledge-clerk` | Retrieve precedent before building |
| `notion-writer` | Create and publish Notion pages |
| `sharepoint-writer` | Publish HTML docs to SharePoint |
| `editorial-assistant` | Three-pass editorial review |
| `aws-investigator` | AWS IAM / CloudWatch |
| `azure-investigator` | Azure RBAC, identity, resources |
| `pim-runbook` | Azure PIM roles |
| `fabric-deploy` | Fabric pipeline deployments |
| `pr-reviewer` | GitHub PR review |
| `pr-daily-summary` | Daily PR digest |
| `lorcana` | Scrape Lorcana card lists |
| `swa-deploy` | Azure Static Web App deploys |
| `trunk-gates` | Run preflight/postflight/promote quality gates |
| `service-tagger` | Apply and normalize service ownership tags |

---

## Repo Scaffold

The knowledge-site scaffolds are split across two roots:

- `content/`, `layouts/`, `archetypes/` - Ace Hugo site at the repository root
- `sites/journal/` - Separate Journal Hugo site root with its own layout/content/tooling tree
- `assets/plantuml/` - Diagram sources and generated-file staging area
- `docs/writers/` - Reusable writing guidance for technical pages
- `scripts/build-site.sh` - Renders diagrams, bundles browser assets, and builds Hugo
- `web/` - Existing CRM app and static web assets

The Ace site continues to publish into `web/wwwroot`, and the Journal site publishes from its own root without touching the current site tree.

---

## License

MIT — do what you want, no warranty. See [LICENSE](LICENSE).
