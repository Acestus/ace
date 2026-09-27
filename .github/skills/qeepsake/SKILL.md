---
name: qeepsake
description: Read Qeepsake prompts and entries, and save the user's answers in the correct child journal through an authenticated Qeepsake session. Use for Qeepsake family memories.
---

# Qeepsake

## Role

Thin caller for Qeepsake journal work. Keep browser automation and any future export parsing in the ACE .NET CLI. Qeepsake has no documented public entry API as of September 2026; use the authenticated website interface and do not rely on private endpoints.

## Command surface

- `dotnet run --project src/Ace.Tools.Cli -- qeepsake --help`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake login`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake status`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake inspect`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake questions --journal Caroline --limit 10`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake answer --journal Caroline --question-id <id> --response-file <path> --dry-run`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake answer --journal Caroline --question-id <id> --response-file <path>`

ACE `.env` supplies `QEEPSAKE_EMAIL`, `QEEPSAKE_PASSWORD`, and optionally `PLAYWRIGHT_BROWSERS_PATH`. It is ignored by Git and must remain untracked with owner-only permissions. The browser profile lives under `~/.ace/qeepsake-browser`. `questions` reads unanswered prompts with IDs. `answer --dry-run` verifies the target without changing it. `answer` submits once and checks the child journal for the saved text; if verification is uncertain, inspect before retrying to avoid duplicates.

## Workflow

1. Read the user's available questions and identify the child journal for each one.
2. Capture the user's answer in their own words. Confirm the child, question, and date if any is unclear.
3. Before writing, use `answer --dry-run` to confirm the question still appears unanswered in the intended child's journal. Save through `answer`, then verify its child, question, and text. If the save is uncertain, inspect the journal before retrying.
4. If the user also wants a Markdown copy, update that child's file in the journal repository, newest dated entry first. Saving in Qeepsake, changing Git files, pushing to GitHub, and publishing the journal site are separate actions.
5. If sign-in is needed and the user authorizes it, use the private ACE `.env` or an existing browser session. Never commit credentials. If no authenticated session is available, report that Qeepsake access is pending; do not claim an entry was saved.

## Supported paths

- [Qeepsake app features](https://help.qeepsake.com/article/180-what-can-i-do-in-qeepsakes-mobile-app): view questions, answer older prompts, edit and assign entries, and add spontaneous memories.
- [Find an entry](https://help.qeepsake.com/article/132-how-do-i-find-a-specific-entry): search by keyword, date range, or journal.
- [Export data](https://help.qeepsake.com/article/183-can-i-export-my-qeepsake-data): website Account Settings offers an export. Inspect its actual format before writing an importer.
