# CI and deployment workflow status

The legacy CRM website/API release pipeline has been retired. Its dedicated
candidate packaging, Azure deployment, stage promotion, restore, and preview
workflows are no longer available. The CRM application remains in the
repository for local development.

Repository checks and Ace Tools CLI publishing use the current CLI-backed
workflows documented in [the CI operations guide](../docs/operations/swa-cicd.md):

- `preflight` checks pull requests.
- `postflight` runs the broader checks after pushes.
- `acceptance --environment <dev|stg|prd>` runs acceptance checks on demand.
- `promote --environment <dev|stg|prd>` runs postflight checks and publishes the CLI artifact.
- `deploy-net-app --environment <dev|stg|prd>` publishes the CLI to
  `artifacts/ace-tools-cli/<environment>/`.

These actions do not deploy the CRM frontend, CRM API, or Azure infrastructure.
