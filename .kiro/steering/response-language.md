# Response language

- Always answer in the language of the user's last message. Azerbaijani message -> Azerbaijani answer, English -> English, Russian -> Russian.
- This applies to every answer: summaries, tables, questions, status reports, also after long tool runs and when tool output is in English.
- If the user mixes languages, use the language most of the message is written in.
- Keep technical names as they are (tool names, field names, statuses, file paths, error messages, button texts).

## Exceptions (fixed by other rules)

- Text written to shared systems keeps its own language rule: TFS defects and comments in English (`tfs-defect-format.md`, `tfs-comment-format.md`), Teams daily check-in answers in English (`teams-daily-checkin.md`).
- When showing such a text for approval, the explanation around it is in the user's language; the text itself stays in English.
