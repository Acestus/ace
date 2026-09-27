---
name: qeepsake
description: Read Qeepsake prompts and entries, and save the user's answers in the correct child journal through an authenticated Qeepsake session. Use for Qeepsake family memories.
---

# Qeepsake

## Role

Thin caller for Qeepsake journal work. Keep question selection, browser automation, photo upload, and Markdown writing in the ACE .NET CLI. Codex turns the user's words into a polished keepsake in their voice, preserving the facts. Qeepsake has no documented public entry API as of September 2026; use the authenticated website interface and do not rely on private endpoints.

## Command surface

- `dotnet run --project src/Ace.Tools.Cli -- qeepsake --help`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake login`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake status`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake inspect`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake next`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake questions --journal Caroline --limit 10`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake answer --journal Caroline --question-id <id> --response-file <path> --dry-run`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake answer --journal Caroline --question-id <id> --response-file <path> [--title <short-heading>] [--photo <image-path>]`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake markdown --journal Caroline --question-id <id> --question-file <path> --question-date <date> --entry-date <YYYY-MM-DD> --response-file <path>` (local recovery only)

Run commands from the ACE checkout that contains these Qeepsake commands. On this Mac, that checkout is `/Users/scout/Documents/Codex/2026-09-27/new-realtime-voice-chat-4/ace` until the branch is merged into the main checkout. ACE `.env` supplies `QEEPSAKE_EMAIL`, `QEEPSAKE_PASSWORD`, `QEEPSAKE_MARKDOWN_ROOT` (the journal repository root), and optionally `PLAYWRIGHT_BROWSERS_PATH`. It is ignored by Git and must remain untracked with owner-only permissions. The browser profile lives under `~/.ace/qeepsake-browser`. `next` reads one newest unanswered prompt across all child journals. `answer --dry-run` checks the target, Markdown file, and optional photo without submitting. `answer` submits once, verifies the saved text, and writes the dated Markdown entry in the correct child's file. The question ID marks the Markdown entry against duplicates.

## Workflow

1. When the user asks to do Qeepsake, run `next` and present exactly one prompt with its child's name. Keep its question ID for the save command. Use `questions --journal <name>` if the user wants another prompt or a specific child.
2. Capture the user's answer. Polish spoken wording for the child to read later, retaining the user's meaning and concrete details. Ask only about material ambiguity. Put the polished text in a private temporary response file; do not put the password or answer in shell history.
3. If the user supplies a photo, save it to a local file and pass `--photo`. The CLI attaches one photo through the Qeepsake form and copies it under `qeepsake/photos/<child>/` in the Markdown repository. Ask for the photo file when a photo is required and none is available. The photo path is optional for text prompts.
4. Run `answer ... --dry-run`, check the child and exact question, then run `answer` without `--dry-run`. With `QEEPSAKE_MARKDOWN_ROOT` set, the same command writes the Markdown copy. If the Qeepsake save is uncertain, inspect the journal before retrying; never submit blindly. If Qeepsake saved but Markdown failed, use `markdown` with the exact saved question and response files to recover the local copy. For a photo, confirm its visibility in Qeepsake when possible, since the current CLI verifies text and local photo copy but cannot yet prove the remote image persisted.
5. Check the Markdown diff and commit the journal change locally. Report Qeepsake and Markdown status separately, then run `next` and present one more prompt if the user is continuing. Pushing to GitHub and publishing the journal site are separate actions.
6. If sign-in is needed, use the private ACE `.env` or existing browser session. Never commit credentials. If no authenticated session is available, report that Qeepsake access is pending; do not claim an entry was saved.

## Supported paths

- [Qeepsake app features](https://help.qeepsake.com/article/180-what-can-i-do-in-qeepsakes-mobile-app): view questions, answer older prompts, edit and assign entries, and add spontaneous memories.
- [Find an entry](https://help.qeepsake.com/article/132-how-do-i-find-a-specific-entry): search by keyword, date range, or journal.
- [Export data](https://help.qeepsake.com/article/183-can-i-export-my-qeepsake-data): website Account Settings offers an export. Inspect its actual format before writing an importer.
