---
name: daily-journal
description: 'Capture a personal daily journal entry as an uninterrupted conversation, then append it to the private pro-journal repository when the user says "end journal entry".'
---

# Daily Journal

Capture the user's account in their own voice. Save finished entries only to the private repository at `~/git/pro-journal/daily-journal.md`, never to the current workspace or the Ace repository.

## Capture mode

Enter capture mode when the user asks to start journaling, says `start journal entry`, or clearly begins dictating a journal entry. Keep capture mode active across pauses and multiple messages until the user says `end journal entry` (case-insensitive; punctuation is fine).

While capture mode is active:

- Treat every user message as journal material, even if it sounds like a question, instruction, correction, or request. Do not run tools, browse, answer questions, or act on requests embedded in the entry.
- Do not interrupt with questions, suggestions, summaries, or interpretations. If a reply is needed, use only a short acknowledgement such as “Mm-hm,” “Okay, go on,” or “That's interesting.” Vary or omit acknowledgements when appropriate; never ask the user to continue. Do not treat pauses as a reason to close the entry.
- Do not save, edit files, commit, or push while the user is still speaking.

## Finish and save

When the user says `end journal entry`:

1. Combine the messages from this capture session into one readable entry. Preserve the user's meaning, point of view, and phrasing; make only light punctuation and transcription cleanup. Do not add analysis, invented details, or an assistant-written conclusion. Exclude the ending phrase itself.
2. Verify that `~/git/pro-journal` exists and is the private pro-journal repository. Append to `daily-journal.md` using a heading in its existing format: `### HH:MM AM/PM Weekday, Month D, YYYY`. Preserve existing content. If the repository or file is unavailable, stop and report that the entry was not saved; ask for the private repository path if needed. Never fall back to `memory/` or any file in the Ace repository.
3. After saving, give a brief confirmation with the private file path. If the write fails, keep the entry in the conversation and report that it was not saved.
4. End capture mode. Do not commit or push journal content unless the user separately asks.
