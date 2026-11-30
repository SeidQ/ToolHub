# teams MCP server (msteams-mcp 0.32.1 + local patches)

Upstream: [m0nkmaster/msteams-mcp](https://github.com/m0nkmaster/msteams-mcp) (MIT, see `patches/LICENSE`).
It uses your own Teams web session (`teams_login` opens Edge once); no app registration.

`scripts/setup_teams.py` installs the pinned version from `package-lock.json` into `node_modules/`
(git-ignored) and copies `patches/dist/` over it. `run.bat teams` runs it before every start, so a
`git pull` with new patches is applied automatically.

| Patched file | Change |
| --- | --- |
| `dist/api/transcript-api.js` | Substrate returns 401 in this tenant; fall back to the meeting-chat transcript (works for other organisers' meetings). For recurring meetings, pick the recording closest to `meetingDate`. |
| `dist/api/graph-calendar-api.js` | New. Calendar writes via Microsoft Graph with the session token (`Calendars.ReadWrite`). |
| `dist/tools/calendar-write-tools.js` | New tools: `teams_create_meeting`, `teams_add_calendar_event`, `teams_update_meeting`, `teams_cancel_meeting`, `teams_respond_meeting`. All default to `dryRun=true` (preview only). |
| `dist/tools/registry.js` | Registers the new tools. |

To upgrade msteams-mcp: change the version in `package.json`, run `npm install` here to refresh
`package-lock.json`, then re-check every patched file against the new upstream `dist/`.
