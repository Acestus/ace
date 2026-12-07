# Confluence Article Style Guide

This guide describes the writing, structure, formatting, and diagram conventions observed across the repository's Confluence Markdown and PlantUML assets. Use it as the editorial contract when creating a new internal Infrastructure article.

The target reader is an engineer, operator, developer, or technical stakeholder who needs to understand a decision, reproduce an implementation, or choose the next action quickly. The article should feel like a well-organized engineering handoff: concrete, opinionated, evidence-based, and easy to scan.

## 1. The Editorial Identity

### Audience

Write for technically capable readers who may not know the specific project. Assume familiarity with Azure, GitHub, infrastructure concepts, and command-line tools, but define specialized terms at first use.

The strongest articles serve several audiences at once:

- **Operators** need commands, prerequisites, failure modes, and verification steps.
- **Engineers** need architecture, interfaces, dependencies, and design rationale.
- **Reviewers** need evidence, tradeoffs, security boundaries, and explicit decisions.
- **Future maintainers** need resource names, naming patterns, links, and explanations of why the current state exists.
- **Managers and stakeholders** need a concise opening, measurable impact, and clear ownership.

### Voice

Use the voice of a cloud infrastructure engineer who owns the implementation:

- Direct and practical.
- Calm, specific, and technically confident.
- Opinionated when a standard or recommendation exists.
- Honest about uncertainty, open decisions, assumptions, and follow-up work.
- Written to a peer, not to a marketing audience.

Prefer:

- “Use OIDC for GitHub Actions authentication.”
- “The sandbox gateway is the first cost-reduction candidate.”
- “This pattern removes three Spark cold starts from the alert path.”

Avoid:

- “You may want to consider…”
- “This innovative solution unlocks…”
- “In today’s rapidly changing cloud landscape…”
- Claims of improvement without a number, example, or observable behavior.

Use first person sparingly. “We use” is appropriate for a team standard. “I think” is appropriate only when recording an unresolved engineering judgment. Otherwise state the standard directly.

### Sentence and paragraph rhythm

Lead with the conclusion or operationally useful fact. Keep most sentences below 25 words. Use one main idea per paragraph. Follow a dense paragraph with a table, list, code block, or diagram when the reader needs to compare or act.

Use short paragraphs for:

- Problem statements.
- Design decisions.
- Why a pattern matters.
- Warnings and constraints.

Use lists for discrete items, not for prose that should remain connected. Use tables when the reader must compare dimensions, environments, resources, owners, or before/after states.

## 2. Choose the Article Shape

There are two recurring article families. Select one deliberately instead of forcing every document into the same template.

### Topic article

Use for a domain overview that combines concepts, implementation patterns, related systems, and Loom walkthroughs. Typical topics include Fabric, CI/CD, networking, security, platform engineering, and AI.

Recommended order:

1. YAML frontmatter.
2. One-paragraph summary.
3. Team attribution.
4. Three-to-five-row metrics table.
5. One high-level architecture diagram.
6. Contents list.
7. Numbered thematic sections.
8. Related Pages.
9. Final Video Walkthroughs section.

### Technical guide, runbook, ADR, or implementation plan

Use for a specific stack, operational procedure, migration, decision, troubleshooting guide, or ticket outcome. These documents may omit the metrics table, Contents list, diagram, and video section when they do not add value.

Recommended order:

1. YAML frontmatter.
2. One-paragraph summary stating scope and outcome.
3. Team, ticket, status, or related metadata when useful.
4. Decision, architecture, procedure, or current-state sections.
5. Tables and commands at the point of use.
6. Risks, troubleshooting, verification, or follow-up.
7. Related Pages.
8. Documentation links when they are not already integrated into the prose.

The article should be complete enough to stand alone, while cross-links provide the surrounding knowledge graph.

## 3. Markdown Contract for Confluence

Confluence pages are stored locally as `confluence/{pageId}-{Sanitized-Title}.md`. The numeric page ID is part of the filename and is also used in PlantUML asset paths and Confluence links.

### Frontmatter

Every Confluence Markdown file needs YAML frontmatter:

```yaml
---
version: 1
tags:
  - primary-technology
  - secondary-technology
  - domain
  - infrastructure
---
```

Rules:

- Use lowercase, hyphenated tags.
- Include `infrastructure` for Infrastructure team documentation.
- Include the primary service or project, such as `fabric`, `bicep`, `api-management`, or `entra-id`.
- Include meaningful technology and domain tags.
- Use roughly five to eight tags.
- Do not duplicate the full page title as a tag.
- Preserve `version:` on existing pages. It is used for remote conflict detection.

### No H1 in the body

Do not add `# Page Title` after the frontmatter. The Confluence page title is displayed separately. Starting the body with an H1 creates a duplicate title.

Use `##` for major sections and `###` for subsections. A numbered H2 hierarchy is common:

```markdown
## 1. Problem and Context

## 2. Target Architecture

### Implementation Rules
```

Some older pages contain an H1 or an unnumbered structure. Treat those as historical exceptions. New articles should follow the no-H1 rule.

### Opening summary

The first paragraph is the article's abstract. It should answer:

- What system, pattern, or problem does this page cover?
- Why does it matter?
- What is the scope or outcome?

Make it specific. Name the principal technologies, architecture, project, or decision. Do not begin with “This document describes…” unless the sentence becomes clearer by doing so.

### Team attribution

For Infrastructure-owned pages, use:

```markdown
**Team:** Skopos Infrastructure · Internal Documentation
```

For ticket-driven or decision-specific pages, extend the line with a ticket, related page, status, or owner when useful:

```markdown
**Team:** Skopos Infrastructure · INFRA-517 · Related: INFRA-304
```

### Metrics and fact tables

Use a compact table near the top when the article has stable headline facts:

```markdown
| Metric | Value |
| --- | --- |
| Auth Model | OIDC — no static secrets |
| Environments | Dev → Staging → Production |
| Deployment | Bicep Deployment Stacks |
```

Use tables throughout the body for:

- Current versus target state.
- Environment comparison.
- Resource inventories.
- Decision matrices.
- Ownership boundaries.
- Cost or performance evidence.
- Network ranges and security rules.

Avoid tables for long narrative paragraphs. Keep cells concise; move explanation below the table.

### Panels and status indicators

Use panels to make warnings, notes, tips, and decisions visually distinct:

```markdown
!panel(warning)
Production changes require an approved maintenance window.
!panel
```

Supported panel types include the default information panel, `note`, `warning`, `error`, `success`, and `tip`.

Use status lozenges for compact lifecycle or layer indicators:

```markdown
!status[Bronze](neutral) → !status[Silver](neutral) → !status[Gold](yellow)
```

Do not use panels merely for decoration. A panel should identify a constraint, risk, important operational rule, or positive verification result.

### Code and commands

Use fenced code blocks with a language identifier where possible:

```bash
az group show --name rg-example --subscription <subscription-id>
```

Commands should be real, copyable, and scoped to the described environment. Use placeholders for secrets, tokens, and values that vary by deployment. Never include credentials or secret material.

Explain what a command verifies or changes immediately before or after it. For multi-step procedures, use a numbered list and put each command at the step where it is needed.

### Links

Link the first meaningful mention of major Azure, Microsoft, GitHub, or Atlassian services to authoritative documentation. Prefer Microsoft Learn for Azure and Microsoft services and GitHub Docs for GitHub features.

Use approximately three to ten documentation links in a normal technical article. Do not put links inside code blocks, table headers, PlantUML directives, or embed directives.

Cross-link at least three related Confluence pages when relevant:

```markdown
## Related Pages

- [Infrastructure as Code Foundations](https://skoposfg.atlassian.net/wiki/spaces/IPM/pages/1639743691) — shared Bicep and deployment patterns
- [CI/CD and GitHub Delivery Patterns](https://skoposfg.atlassian.net/wiki/spaces/IPM/pages/1639743585) — release and approval workflow
- [Cloud Operations, Utilities, and Enablement](https://skoposfg.atlassian.net/wiki/spaces/IPM/pages/1639743639) — operational tooling and support patterns
```

Put `## Related Pages` before the final video section. Add a short explanation after every link; a bare URL is not enough.

### Loom and video embeds

Place a video at the end of the section it explains, after the prose and examples:

```markdown
*▶ Demonstrates the deployment path and verifies the resulting environment.*

!embed[8 min - Deploying the Fabric workspace](https://www.loom.com/share/example)
```

Labels normally use `[duration - Descriptive Title]`. Keep capitalization consistent and describe the actual content. Avoid putting an embed in the middle of an explanation.

For topic articles, collect the same embeds again under the final `## N. Video Walkthroughs` section. This gives readers a single index of all videos. Do not add a final video section to a runbook that has no videos.

### Diagrams in Markdown

Use:

```markdown
!plantuml(assets/{pageId}/architecture.puml)
```

Place the primary architecture diagram after the metrics table and before `### Contents` in a topic article. In a technical guide, place it immediately after the architecture overview.

Do not use Confluence extension macros or SVG attachments for diagrams. The publishing workflow renders the `.puml` source to a PNG attachment.

## 4. Narrative and Information Architecture

### The preferred reasoning sequence

Most strong articles move through this sequence:

1. **Context** — what exists and what problem or pressure is present.
2. **Decision** — what standard, architecture, or option was selected.
3. **Mechanism** — how the selected pattern works.
4. **Evidence** — resource names, measurements, commands, examples, or observed outcomes.
5. **Boundaries** — when the pattern does not apply, what remains unresolved, and what can fail.
6. **Action** — how to deploy, verify, troubleshoot, or choose the next step.

This is more useful than a purely descriptive inventory. Readers need to understand not only what the system is, but why it is shaped that way and how to operate it.

### Section design

Each numbered section should have one job. Good section titles state the subject or decision:

- `## 1. OIDC Authentication — No Secrets in GitHub`
- `## 2. One vs. Many App Service Plans`
- `## 3. Network Address Layout`
- `## 4. Troubleshooting Patterns`

Avoid vague headings such as “Overview,” “Details,” or “More Information” unless they are qualified.

A typical section contains:

1. A short lead paragraph stating the point.
2. One or more subsections for mechanics or evidence.
3. A table, list, command, or diagram where it improves comprehension.
4. A decision, warning, example, or verification statement.
5. A related video embed when applicable.

### Comparisons and tradeoffs

When comparing approaches, state the decision criteria before declaring the recommendation:

```markdown
| Factor | Option A | Option B |
| --- | --- | --- |
| Cost | Lower fixed cost | Higher fixed cost |
| Isolation | Shared fault domain | Independent lifecycle |
| Recommendation | Internal utilities | Production workloads |
```

Then explain the local recommendation and the conditions that would change it. Strong articles include a “when this would be wrong” section rather than presenting a pattern as universal.

### Specificity and evidence

Prefer concrete nouns and identifiers:

- `apim-skpapim-prd-usw2-001`
- `rg-skpapim-prd`
- `lh_{domain}_brz`
- `StandardV2`
- `10.87.12.0/22`
- `~$1,083/mo`
- `15–45 minutes`

Use numbers when making a performance, cost, scale, or timing claim. Distinguish measured values, estimates, and recommendations. Use “approximately,” “observed,” “target,” or “potential” when the number is not a hard fact.

### Operational completeness

For deployment, migration, or runbook content, include:

- Preconditions and permissions.
- The exact command or file to change.
- Expected output or verification query.
- Rollback or recovery path.
- Known failure modes.
- Owner or follow-up if the operation is not fully automated.

Do not hide uncertainty behind a successful-sounding fallback. If a step is not verified, label it as an assumption or follow-up.

## 5. PlantUML Style

PlantUML files belong under `assets/{pageId}/` and should use descriptive filenames such as `architecture.puml`, `data-flow.puml`, or `cost-waterfall.puml`.

### Standard architecture header

For Azure architecture diagrams, begin with the Azure-PlantUML definitions and only include the sprites used:

```plantuml
@startuml architecture
!define AzurePuml https://raw.githubusercontent.com/plantuml-stdlib/Azure-PlantUML/master/dist
!includeurl AzurePuml/AzureSimplified.puml
!includeurl AzurePuml/AzureCommon.puml
!includeurl AzurePuml/Compute/AzureFunction.puml

skinparam backgroundColor transparent
skinparam defaultFontName "Segoe UI"
skinparam rectangleBorderThickness 2
skinparam arrowThickness 2
```

Use `Segoe UI`, a transparent background, two-pixel borders, and two-pixel arrows so the PNG matches Microsoft and Confluence UI styling.

### Use rectangles, not Azure macros

Use raw `rectangle` elements with sprite references:

```plantuml
rectangle "<color:#2563EB><$AzureFunction></color>\n<b>Function App</b>\nfunc-example-prd-usw2-001\n//Flex Consumption//" as FUNC #DBEAFE
```

Do not use convenience macros such as `AzureFunction(...)` for the main layout. Those macros can override layout direction and make the diagram harder to control.

### Node label pattern

Use a consistent four-line hierarchy:

1. Colored Azure sprite.
2. Bold conceptual or service name.
3. Concrete resource, environment, or identifier.
4. Italic detail, count, SKU, or role.

Example:

```plantuml
rectangle "<color:#0D9488><$AzureAPIManagement></color>\n<b>APIM Gateway</b>\napim-example-prd-usw2-001\n//private endpoint//" as APIM #CCFBF1
```

Keep node labels short enough to remain legible when the PNG is shown at half page width.

### Layout and arrows

For pipelines and architecture flows, use a top-to-bottom layout with explicit `-down->` arrows:

```plantuml
SOURCE -[#CD7F32]down-> BRONZE : extract
BRONZE -[#808080]down-> SILVER : transform
SILVER -[#DAA520]down-> GOLD : publish
```

Make the arrow color match the destination layer or conceptual stage. Use labels for the action or protocol, not for paragraphs of explanation.

Keep the default architecture diagram to approximately five to ten meaningful nodes. If the system has more components, group them by boundary or create a second focused diagram. The article prose can carry the detailed inventory.

### Color systems

#### Medallion diagrams

Use the established layer palette:

| Layer | Background | Icon / arrow |
| --- | --- | --- |
| Source | `#E8F0FE` | `#1A73C7` |
| Bronze | `#F5DEB3` | `#CD7F32` |
| Silver | `#E8E8E8` | `#808080` |
| Gold | `#FFF8DC` | `#DAA520` |
| Consumers | `#E8F0FE` | `#1A73C7` |

Do not reuse these Bronze, Silver, and Gold colors in unrelated topic diagrams.

#### Topic diagrams

Use a unique complementary pair for each topic. Use a saturated shade for icons and arrows and a pastel tint for backgrounds. Existing topic palettes include blue/orange, teal/rose, red/green, emerald/pink, indigo/tangerine, cyan/vermillion, violet/lime, and amber/navy.

Keep backgrounds light. Dark rectangles clash with Segoe UI labels and become difficult to read in Confluence.

### Comparison diagrams

For “old way versus new way” diagrams, use two bounded areas with clearly contrasting but restrained backgrounds. Label the tradeoff directly in the nodes and arrows:

- Old path: neutral or warning tint.
- New path: green or positive tint.
- Arrows: show protocol, latency, or transformation.
- Avoid duplicating every sentence from the article in the diagram.

Use `together` only when it materially improves side-by-side comparison. It is not required for ordinary vertical flows.

### Cost and KPI diagrams

For spend breakdowns or savings priorities, use WBS diagrams rather than pie charts. Pie charts are not reliable with the repository's PlantUML version.

Use the established semantic classes:

- Red for critical or high spend.
- Orange for mid-tier spend.
- Yellow for moderate spend.
- Blue for network quick wins.
- Slate for fixed or justified cost.
- Green for savings.

Use `pct` instead of `%` in WBS labels. Keep long labels readable with `\n`. For cost pages, the usual chart order is:

1. Spend breakdown.
2. Quick-win savings priority stack.
3. Optimization waterfall.

### Rendering verification

Before publishing, render the source locally and verify the exit code, PNG size, and dimensions. An error PNG can be created even when the command produces a file.

The expected checks are:

- PlantUML exit code `0`.
- A real image, normally larger than a few kilobytes.
- Dimensions materially larger than a tiny error image.
- No missing sprite or include errors.

Do not publish a diagram with exit code `200`, a suspiciously small PNG, or a visibly clipped layout.

## 6. Agent Workflow for Creating a New Article

Use this sequence exactly:

1. **Classify the article** as topic, guide, runbook, ADR, or implementation plan.
2. **Check existing coverage** in `confluence/` and the topic registry before proposing a new page.
3. **Reserve the Confluence page first** so the real page ID exists before content, links, or assets are written.
4. **Create `assets/{pageId}/`** and select a diagram filename and palette.
5. **Gather evidence** from transcripts, issue files, IaC stacks, CLI output, and authoritative documentation.
6. **Draft the opening and outline** before filling in details.
7. **Write the Markdown** using the selected article shape and ADF-compatible subset.
8. **Create the PlantUML** only after the architecture boundary and key flow are understood.
9. **Fact-check** service capabilities, product names, SKU behavior, CLI flags, identities, network claims, and measured values.
10. **Run a developmental review** for scope, logic, ordering, section balance, and reader actions.
11. **Run a line review** for precision, active voice, filler, vague claims, and paragraph length.
12. **Run a copy review** for terminology, capitalization, punctuation, numbering, links, and Markdown compatibility.
13. **Verify the diagram locally** and dry-run the Markdown-to-ADF conversion.
14. **Add three or more related-page links** and documentation links on first mention.
15. **Publish sequentially**, especially when multiple pages or PlantUML attachments are involved.
16. **Update reciprocal links and registries** when the new page belongs to an existing topic cluster.

Never write full content under a fake page ID. Page ID first prevents broken filenames, asset paths, and cross-links.

## 7. Quality Gate

Before handing off or publishing, confirm:

- The summary states the subject, scope, and practical importance.
- The document has no body H1.
- Frontmatter tags are lowercase, useful, and include `infrastructure` when appropriate.
- Headings form a logical hierarchy.
- Each section has one clear purpose.
- Claims have concrete evidence or are labeled as estimates, assumptions, or recommendations.
- Commands are copyable and contain no secrets.
- Tables are used for comparisons and inventories, not dense prose.
- First mentions of key services have authoritative links.
- Related Pages contains at least three useful Confluence links when applicable.
- Embeds appear at section ends and have clear duration/title labels.
- The architecture diagram has five to ten legible nodes and follows the chosen palette.
- PlantUML renders successfully to a real PNG.
- Risks, boundaries, rollback, and verification are explicit where the article is operational.
- The article is useful without requiring the reader to watch a video.

The desired result is not merely a visually consistent page. It is a durable technical reference that tells the reader what exists, why it exists, how to operate it, and where to go next.