# Life Time GTX workout capture

Use the Ace CLI to read the selected day's GTX workout from the signed-in Life Time Android app and keep `content/references/gtx-daily-workouts.md` current. The CLI reads Android accessibility text through ADB; do not use screenshots or OCR.

## Capture

1. Start the explicitly selected Android device or emulator and verify `LIFE_TIME_ANDROID_SERIAL` points to it. The Life Time app (`com.lifetimefitness.interests.fitness`) must already be installed and signed in.
2. Run the CLI from the repository:

   ```sh
   dotnet run --project src/Ace.Tools.Cli -- lifetime workout --date "$(TZ=America/Chicago date +%F)" --json
   ```

   The command opens the Life Time app, navigates to the GTX workout card, reads the visible accessibility text, and upserts the dated Markdown section. It is read-only in Life Time.
3. If the device, sign-in, workout card, title, date, or exercise prescriptions cannot be verified, stop. Do not use OCR, infer missing counts, or write a partial entry.
4. If the workout is already current in the Markdown log, do not create a commit or PR.

## Publish the daily entry

When a new dated section was added or refreshed:

1. Fetch the latest `origin/main` and create an isolated short-lived branch from it.
2. Run the capture command in that checkout. Use `ACE_ENV_FILE` to load the local ignored `.env` and set `ACE_REPO_ROOT` to the checkout. Do not copy or commit `.env`.
3. Review the Markdown diff. Commit only `content/references/gtx-daily-workouts.md`.
4. Push the branch, open a PR targeting `main`, and enable squash auto-merge. Leave the PR open if auto-merge cannot be enabled.
5. Do not merge directly to `main` or include credentials, UI dumps, screenshots, or other personal data.

## Configuration

- `LIFE_TIME_ANDROID_SERIAL`: required selected device/emulator serial.
- `LIFE_TIME_ADB_PATH`: optional path to `adb`.
- `ACE_REPO_ROOT`: optional repository root override, needed when running from a linked worktree.
- `ACE_ENV_FILE`: optional path to the ignored local `.env` when the worktree does not contain one.
