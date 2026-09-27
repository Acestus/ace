---
name: qeepsake
description: Read Qeepsake prompts and entries, and save the user's answers in the correct child journal through an authenticated Qeepsake session. Use for Qeepsake family memories.
---

# Qeepsake

## Role

Thin caller for Qeepsake journal work. Keep question selection, browser automation, photo upload, and Markdown writing in the ACE .NET CLI. Codex does only light transcript cleanup before passing text to the CLI. The response file is the exact text that the CLI saves to both Qeepsake and Markdown. Qeepsake has no documented public entry API as of September 2026; use the authenticated website interface and do not rely on private endpoints.

## Command surface

- `dotnet run --project src/Ace.Tools.Cli -- qeepsake --help`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake login`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake status`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake inspect`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake next [--skip-question-id <id> ...]`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake questions --journal Caroline --limit 10`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake entries --journal Caroline --limit 10`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake answer --journal Caroline --question-id <id> --response-file <path> --dry-run`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake answer --journal Caroline --question-id <id> --response-file <path> [--title <short-heading>] [--photo <image-path>]`
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake edit-answer --journal Caroline --entry-id <id> --question-id <id> --old-response-file <path> --response-file <path> --dry-run` (omit `--dry-run` to update the site and Markdown together)
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake attach-photo --journal Caroline --entry-id <id> --photo <image-path>` (recovery for an entry whose text saved without a photo)
- `dotnet run --project src/Ace.Tools.Cli -- qeepsake markdown --journal Caroline --question-id <id> --question-file <path> --question-date <date> --entry-date <YYYY-MM-DD> --response-file <path>` (local recovery only)

Run commands from the ACE checkout that contains these Qeepsake commands. On this Mac, that checkout is `/Users/scout/Documents/Codex/2026-09-27/new-realtime-voice-chat-4/ace` until the branch is merged into the main checkout. ACE `.env` supplies `QEEPSAKE_EMAIL`, `QEEPSAKE_PASSWORD`, `QEEPSAKE_MARKDOWN_ROOT` (the journal repository root), and optionally `PLAYWRIGHT_BROWSERS_PATH`. It is ignored by Git and must remain untracked with owner-only permissions. The browser profile lives under `~/.ace/qeepsake-browser`. `next` reads one newest unanswered prompt across all child journals. `answer --dry-run` checks the target, Markdown file, and optional photo file without submitting. `answer` requires the Markdown root, submits the text, verifies the full saved answer, attaches an optional photo through that entry's edit screen, verifies the remote image loaded, and writes the dated Markdown entry in the correct child's file. The question ID marks the Markdown entry against duplicates.

## Workflow

1. When the user asks to do Qeepsake, run `next` and present exactly one prompt with its child's name. Keep its question ID for the save command. If the user skips a prompt, leave it unanswered and pass its ID to `next --skip-question-id <id>` on subsequent calls in this session; repeat that option for multiple skipped prompts. Use `questions --journal <name>` if the user wants a specific child.
2. Capture the user's answer almost verbatim. Remove filler sounds, false starts, and obvious transcription mistakes; add punctuation and capitalization. Keep the user's word choices, order, humor, strong phrases, and meaningful repetition. Do not add sentiments, interpretation, or smoother transitions the user did not say. If a factual detail seems wrong, check it and ask or use a correction the user already accepted. Put the lightly cleaned text in a private temporary response file; do not put the password or answer in shell history.
3. If the user supplies a photo, save it to a local file and pass `--photo`. The CLI attaches one photo to the saved Qeepsake entry and copies it under `qeepsake/photos/<child>/` in the Markdown repository. Ask for the photo file when a photo is required and none is available. The photo path is optional for text prompts.
4. Run `answer ... --dry-run`, check the child and exact question, then run `answer` without `--dry-run`. With `QEEPSAKE_MARKDOWN_ROOT` set, the same command writes the Markdown copy. If the Qeepsake save is uncertain, inspect the journal before retrying; never submit blindly. If Qeepsake saved but Markdown failed, use `markdown` with the exact saved question and response files to recover the local copy. If text saved but photo verification failed, inspect that entry and use `attach-photo --entry-id <id>`; the command checks for an existing image before attaching and verifies that the remote image loads. Then use `markdown` if the local copy is absent. Never rerun `answer` for the same prompt after its text was saved.
5. For a correction to an existing answer, use `entries` to find the entry ID, then `edit-answer --dry-run` and `edit-answer` with the exact old and new answer files. It checks the full saved text, preserves any photo, and replaces only the matching Markdown answer. Check the Markdown diff and commit the journal change locally. Report Qeepsake and Markdown status separately, then run `next` and present one more prompt if the user is continuing. Pushing to GitHub and publishing the journal site are separate actions.
6. If sign-in is needed, use the private ACE `.env` or existing browser session. Never commit credentials. If no authenticated session is available, report that Qeepsake access is pending; do not claim an entry was saved.

## Supported paths

- [Qeepsake app features](https://help.qeepsake.com/article/180-what-can-i-do-in-qeepsakes-mobile-app): view questions, answer older prompts, edit and assign entries, and add spontaneous memories.
- [Find an entry](https://help.qeepsake.com/article/132-how-do-i-find-a-specific-entry): search by keyword, date range, or journal.
- [Export data](https://help.qeepsake.com/article/183-can-i-export-my-qeepsake-data): website Account Settings offers an export. Inspect its actual format before writing an importer.
