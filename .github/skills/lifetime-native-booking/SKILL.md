# Life Time native class booking

Use the Ace CLI's public schedule lookup and native Android booking flow without exposing credentials or repeating an uncertain reservation.

## Setup

1. Build the CLI and install/configure `adb`.
2. Start the explicitly selected Google Play emulator (the reference device was `AceLifeTimePixel`). Do not assume that name; set `LIFE_TIME_ANDROID_SERIAL` to the selected emulator serial. Set `LIFE_TIME_ADB_PATH` when `adb` is not on `PATH`.
3. Sign in to Google Play once on the emulator with the account authorized for the Life Time app. Google Play authentication is separate from Life Time authentication.
4. Install the official Life Time Digital app (`com.lifetimefitness.interests.fitness`) and sign in inside the app. Keep Life Time credentials in the ignored local `.env`; never put them in command arguments, logs, screenshots, tests, or commits.
5. The public schedule path remains Playwright-based. Configure `LIFE_TIME_PLAYWRIGHT_HEADLESS` and the existing schedule settings for `lifetime availability`.

## Preview first

```sh
dotnet run --project src/Ace.Tools.Cli -- lifetime availability \
  --club tx/flower-mound \
  --activity "GTX: Squat + Pull" \
  --date 2026-12-04

dotnet run --project src/Ace.Tools.Cli -- lifetime book \
  --club "Flower Mound" \
  --date 2026-12-04 \
  --time 08:00 \
  --activity "GTX: Squat + Pull with Lynn M." \
  --participant "William"
```

Booking defaults to preview. It must verify the selected club, local date/time, exact class/activity, participant, waiver state, and displayed fee. It stops on ambiguity, waitlist-only status, fees, sign-in/MFA/verification prompts, or an uncertain app state.

## Submit only after review

```sh
dotnet run --project src/Ace.Tools.Cli -- lifetime book \
  --club "Flower Mound" --date 2026-12-04 --time 08:00 \
  --activity "GTX: Squat + Pull with Lynn M." --participant "William" --confirm
```

`--confirm` is explicit and the command reports success only after the app displays a completed reservation. If the result is uncertain, inspect the app's existing reservations before retrying. Do not use a known booked slot for another live test.

## Optional Home calendar step

After a confirmed booking, append `--calendar-home`. It checks the `Home` calendar for a matching title and start before creating an event, then reads it back to verify insertion. The existing planner sync uses `Husband` and is unrelated.

If macOS denies Apple Events, grant the narrowly scoped permission at **System Settings → Privacy & Security → Automation → Calendar** for the terminal/CLI host, then retry only the calendar option. Booking and calendar results are independent; never rebook to retry calendar insertion. If access remains unavailable, use an `.ics` export rather than bypassing the permission.

## Safety

- Never pass or print `LIFE_TIME_USERNAME`/`LIFE_TIME_PASSWORD` on the command line.
- Prefer accessible labels and UI state; do not add coordinate-based flows.
- Stop rather than guessing when a label, club, class, participant, waiver, fee, or confirmation is ambiguous.
- Preserve the selected emulator and verify the app package before acting.
