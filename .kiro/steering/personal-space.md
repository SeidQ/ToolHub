# Personal changes: where they go

ToolHub is shared by the whole QA team and updates itself with `git pull` (`run.bat`, `ToolHubSetup.exe`).
A change to a shared (git-tracked) file blocks that update, so personal work must stay out of shared files.

## Shared, do not change for one person

- MCP servers and tooling: `src\` (incl. `src\config\`), `scripts\`, `ocm\`, `vendor\`, `installer\`,
  `run.bat`, `setup.bat`, `requirements*.txt`, `ToolHubSetup.exe`.
- Team rules in `.kiro\steering\` (all files except `personal*.md`).

## Where personal things go

- Scripts, scheduled tasks (Task Scheduler), templates, exports, notes for one user: `local\` (git-ignored).
  Example: "pull my TFS defects every day at 09:00 and fill my template" -> `local\scripts\` + `local\tasks\`.
  Run Python with `.venv\Scripts\python.exe`, read credentials from `src\secrets.env`, never hard-code them.
- Personal answer preferences for one user: `.kiro\steering\personal.md` (git-ignored, create it if missing).

## MCP servers: ToolHub only

Users may not add their own MCP servers. Only the ToolHub servers (`tfs`, `portal-ui`, `testrail`,
`sv-desktop`, `outlook`, `teams`, `ocm`) and names in `src\config\mcp_allowlist.json` are allowed.
`scripts\register_mcp.py` disables every other server in the Kiro `mcp.json` on each server start.

- Do not write, install, register or enable an MCP server for a user: no edits to any `mcp.json`, no
  `uvx`/`npx` MCP packages, no Kiro Powers that bring MCP servers, no MCP server code in `local\`.
- A personal script in `local\` that is run by hand or by Task Scheduler is fine; it must not be an MCP server.
- If a user asks for a new MCP server or tool, explain that this is not allowed and suggest asking the
  ToolHub maintainer (Said Gaziyev), who can add it to ToolHub for everyone or to the allowlist.

When a user asks for something only for themselves, put it in these places without asking. Do not edit
shared files for it. If the request really needs a change in a shared file (a bug, a new tool for everyone),
say so and suggest asking the ToolHub maintainer (Said Gaziyev). Edit shared files only when the
maintainer asks for a team-wide change.

## What a personal rule may and may not override

`personal.md` wins over the team rules only for how answers are shown to that user in chat: columns, order,
length, language, table vs list, extra fields.

It never overrides:

- data written to shared systems: TFS defect template (Symptom sections), TFS comment format and the
  `[Name Surname]` tag, TFS status flow after retest, due-date rules, TestRail/Outlook/Teams previews;
- safety rules: OCM test numbers only, dry-run first and explicit approval before sending, creating,
  deleting or changing data, no secrets in files or chat.

If `personal.md` conflicts with one of these, follow the team rule and tell the user why.
