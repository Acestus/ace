# Copilot Instructions

## Trunk-based Git workflow

Use a short-lived branch from the latest `main` when delivering changes to that branch. Open a pull request targeting `main` and enable squash auto-merge. Let the repository's required checks and reviews govern when it merges.

Use the pull request for updates to `main`. If squash auto-merge is unavailable, leave the pull request open and report the blocker unless the user requests a different merge method.

## Shell Commands

- Never combine `cd` with other commands using `&&` or `;`
- Always issue `cd` as its own separate bash call before running commands in that directory
- Use `shellId` (async mode) to maintain directory state across calls when needed
- **Pre-flight self-check:** Before issuing any bash command containing `cd`, mentally verify it does not also contain `&&` or `;`. If it does, split into two separate bash calls.
- Violations can be caught by the repo's shell command linting guidance.
