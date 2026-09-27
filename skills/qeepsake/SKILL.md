---
name: qeepsake
description: Read Qeepsake prompts and entries, and save the user's answers in the correct child journal through an authenticated Qeepsake session. Use for Qeepsake family memories.
---

# Qeepsake

## Role

Thin caller for Qeepsake journal work. Keep browser automation and any future export parsing in the ACE .NET CLI. Verify that the current interface supports the requested action before promising a website write; Qeepsake documents the mobile app and text messages for answering prompts. Qeepsake has no documented public entry API as of September 2026; do not rely on private endpoints.

## Command surface

- `dotnet run --project src/Ace.Tools.Cli -- qeepsake --help`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake login`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake status`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake inspect`

ACE `.env` supplies `QEEPSAKE_EMAIL`, `QEEPSAKE_PASSWORD`, and optionally `PLAYWRIGHT_BROWSERS_PATH`. It is ignored by Git. The browser profile lives under `~/.ace/qeepsake-browser`. Read and write commands still need a verified authenticated interface; `inspect` shows the current page without changing an entry.

## Workflow

1. Read the user's available questions and identify the child journal for each one.
2. Capture the user's answer in their own words. Confirm the child, question, and date if any is unclear.
3. Before writing, check for an existing answer to the same question. Save through the supported interface, then read the saved entry back to verify its child, date, question, and text.
4. If the user also wants a Markdown copy, update that child's file in the journal repository, newest dated entry first. Saving in Qeepsake, changing Git files, pushing to GitHub, and publishing the journal site are separate actions.
5. If sign-in is needed and the user authorizes it, use their available password manager or an existing browser session. The user may need to unlock the Mac or password vault. Never store credentials in this repository. If no authenticated session is available, report that Qeepsake access is pending; do not claim an entry was saved.

## Supported paths

- [Qeepsake app features](https://help.qeepsake.com/article/180-what-can-i-do-in-qeepsakes-mobile-app): view questions, answer older prompts, edit and assign entries, and add spontaneous memories.
- [Find an entry](https://help.qeepsake.com/article/132-how-do-i-find-a-specific-entry): search by keyword, date range, or journal.
- [Export data](https://help.qeepsake.com/article/183-can-i-export-my-qeepsake-data): website Account Settings offers an export. Inspect its actual format before writing an importer.
