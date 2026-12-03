# ToolHub

One repository with all [Model Context Protocol (MCP)](https://modelcontextprotocol.io) servers the QA
team uses from Kiro (and Claude Desktop): TFS/Azure DevOps defects, the Aztelekom web portal, SunVizion
desktop, TestRail, Outlook, Teams and Azercell OCM. Each server exposes tools the client can call to read
data, drive the UI and capture evidence. Clone once, run `setup.bat`, and every later push to `main`
reaches everyone automatically (see *Automatic updates*).

> The repository is **private**: it contains internal hostnames, protocol notes and test data.
> Never commit `src\secrets.env`.

## MCP servers

| Server (Claude / Kiro key) | Purpose | Entry point |
| --- | --- | --- |
| `tfs-defects` / `tfs` | TFS / Azure DevOps defect management: query, create, update and validate work items. | `src\tfs_mcp_server.py` |
| `portal-ui` | Web portal UI automation (Playwright) against the Aztelekom BSS ContactCenter portal, including API test suites. | `src\portal_mcp_server.py` |
| `sv-desktop` | SunVizion desktop (WPF) automation via Windows UI Automation. | `src\desktop_mcp_server.py` |
| `testrail` | TestRail test cases: list, read, create and update (write tools are dry-run by default). | `src\testrail_mcp_server.py` |
| `outlook` | Send e-mail from your own mailbox through classic Outlook (`send_email`, dry-run by default). | `src\outlook_mcp_server.py` |
| `teams` | Microsoft Teams with your own Teams login: chats, search, meetings, meeting transcripts (for MoM), calendar writes (create / update / cancel meetings, accept / decline, personal entries) and **sending files to a chat** (`teams_send_file`). Write tools are dry-run by default. Works on VPN: `scripts\teams_proxy_launch.mjs` routes Graph/SharePoint through the corporate proxy when it is reachable. Node.js, based on [msteams-mcp](https://github.com/m0nkmaster/msteams-mcp) 0.32.1 with local patches. | `vendor\msteams-mcp\` (see its README) |
| `ocm` | Azercell **OCM** (On-Line Customer Manager, Java Swing CRM) UI testing: launch + login, search **test numbers only** (`OCM_TEST_NUMBERS`), read screens as data, handle pop-ups, `_marked` screenshots, trace of client→server calls. Data-changing buttons need `confirm=true`. A small Java agent (`ocm\agent\ocm-agent.jar`, prebuilt) runs inside the OCM JVM. Rules: `.kiro\steering\ocm-rules.md`. | `src\ocm_mcp_server.py` |

## Supporting tooling

- `src\defect_monitor.py` — scheduled defect validation that compares new defects against the bug
  template and notifies authors over Outlook mail / Teams. Driven by the scripts in `scripts\`.
- `src\defect_checks.py` — validation rules used by the TFS server and the monitor (reads
  `src\config\*.json`).
- `src\migrate_secrets.py` — moves secret values out of the Claude config into `src\secrets.env`.
- `src\setup_sv_desktop.py` — installs desktop requirements and registers the `sv-desktop` entry in
  the Claude config.

## Folder layout

```
toolhub\
├── ToolHubSetup.exe           installer + updater (start here)
├── README.md
├── setup.bat                  install step run by the exe (venv, packages, config)
├── run.bat                    launcher used by Kiro: git pull + start server
├── requirements.txt
├── requirements-desktop.txt
├── .gitignore
├── installer\                 exe source (ToolHubSetup.cs, build.ps1, icon) + bootstrap.ps1 / bootstrap.bat
├── src\                       MCP servers + tooling (run location)
│   ├── tfs_mcp_server.py
│   ├── portal_mcp_server.py
│   ├── desktop_mcp_server.py
│   ├── defect_monitor.py
│   ├── defect_checks.py
│   ├── migrate_secrets.py
│   ├── setup_sv_desktop.py
│   ├── secrets.env            secrets — never commit
│   ├── secrets.env.example    template (no real values)
│   ├── config\                bug template, contacts, environments, severity, fields, rules
│   ├── api_tests\             portal API test suites
│   └── state\                 monitor/validation state
├── ocm\agent\                 OCM UI agent: Java 6 sources, build.ps1, prebuilt ocm-agent.jar
├── docs\ocm\                  OCM protocol notes (FINDINGS.md) and screen requirements
├── vendor\msteams-mcp\        teams server: pinned msteams-mcp + patches\
├── scripts\                   launchers and helpers (register_mcp, setup_teams, setup_ocm, teams_proxy_launch, md_to_docx)
├── tests\bss_api\             BSS API test suite (pytest)
├── extension\                 Claude Desktop extension (TFS) + dist\*.mcpb package
├── .kiro\steering\            Kiro rules (TFS formats, OCM, portal flows)
└── artifacts\                 local only, git-ignored
    └── shots\                 screenshots captured by the servers
```

`run.bat`, `setup.bat`, `src\`, `scripts\`, `ocm\` and `vendor\` must stay where they are: every user's
Kiro config points at `run.bat`, and `run.bat` starts the servers from these folders.

All runtime paths (`config\`, `state\`, `api_tests\`, `secrets.env`) resolve relative to the server
files in `src\`, so the servers work regardless of the current working directory. Screenshot folders
default to `artifacts\shots\` and can be overridden with the `*_SCREENSHOT_DIR` / `*_SHOT_DIR`
environment variables.

## Quick install (team members)

Requirements: Windows, [Git](https://git-scm.com), Python 3.11+ (on PATH), Kiro, access to the
Aztelekom network/VPN. For `sv-desktop` the SunVizion desktop client must also be installed.
For `teams`: Node.js 20+ is used if you already have it; otherwise `setup.bat` downloads a portable Node.js
(pinned version, SHA-256 checked) into `vendor\node\` - no installer and no admin rights, but nodejs.org and
registry.npmjs.org must be reachable. For `outlook`: classic Outlook
(Office 16) signed in to your mailbox; it can run alongside the new Outlook.

Clone into a path **without spaces** (required by the OCM agent on Java 6). No admin rights are needed
for any step.

**Easiest (fresh PC, no admin needed):** sign in to GitHub in the browser (you need access to the private
repo), open https://github.com/SeidQ/ToolHub, click `ToolHubSetup.exe` in the file list, download it
(the download icon), run it and press **Install**. It installs portable Git (`%USERPROFILE%\tools\git`) and
Python 3.12 (per-user), clones the repo to `%USERPROFILE%\Projects\toolhub` (or `C:\toolhub` if your
profile path has spaces) and runs `setup.bat`. Node.js is downloaded portably by `setup.bat` when needed.
GitHub sign-in opens in the browser during the clone. The exe is unsigned: if SmartScreen warns, choose
*More info > Run anyway*.

**Updating an existing install with the exe:** run `ToolHubSetup.exe` on a PC that already has ToolHub.
It compares the checkout with `origin/main` and shows one of: *latest version* (does nothing), *new
version* (**Update** pulls and runs `setup.bat`), or *update blocked*. Blocking causes are listed: local
edits that collide with incoming changes, a branch other than `main`, `.no-autoupdate`, local commits that
diverged from `main`, or no access to GitHub. **Fix and update** stashes local edits (`git stash`, nothing
is deleted), switches to `main`, removes `.no-autoupdate` and updates. If the exe in the repo is newer than
the one you run, the card says so.

**Credentials:** after the install the exe asks for the Portal, TFS, TestRail and OCM logins and writes
them to `src\secrets.env` (only these keys; other lines stay). Change them later with **Edit credentials**.

**Private repo / GitHub sign-in:** every user needs a GitHub account added to the repo (Collaborator,
Read). The first clone opens the GitHub sign-in in the browser (Git Credential Manager) and stores it in
Windows Credential Manager; later pulls are silent. `run.bat` never opens a sign-in window
(`GCM_INTERACTIVE=never`): without a stored sign-in auto-update just stops, and `ToolHubSetup.exe` shows
**Sign in to GitHub** to fix it with one click.

**Demo:** `ToolHubSetup.exe --demo` plays every screen (install, update, blocked, sign-in, credentials)
with fake data. Nothing is run, written or changed.

**Without the exe:** download the repo ZIP (**Code > Download ZIP**), extract it anywhere and run
`installer\bootstrap.bat`; it does the same as the exe. `installer\bootstrap.ps1 -CheckOnly` only reports
what is installed; `-Action Status|Update|Fix` is the update logic the exe uses.

**Rebuilding the exe:** after changing `installer\bootstrap.ps1` or `installer\ToolHubSetup.cs`, run
`installer\build.ps1` (Windows ships the C# compiler, nothing to install) and commit `ToolHubSetup.exe`.

If Git is already installed:

```powershell
git clone https://github.com/SeidQ/ToolHub.git C:\Users\<you>\Projects\toolhub
cd C:\Users\<you>\Projects\toolhub
setup.bat
```

`setup.bat` also installs Python by itself (per-user, no admin) when it is missing.

For `ocm`: OCM must already work on the PC (JRE 6 / Java Web Start). `setup.bat` (and later every start of
the server) runs `scripts\setup_ocm.py`, which adds a grant for `ocm\agent\ocm-agent.jar` to
`%USERPROFILE%\.java.policy` so Java does not show "Security Warning" prompts. Fill `OCM_USERNAME`,
`OCM_PASSWORD` and `OCM_TEST_NUMBERS` in `src\secrets.env`, connect the VPN, and ask the assistant to run
`ocm_launch` and `ocm_login`. Only numbers in `OCM_TEST_NUMBERS` can be searched; every OCM search is
logged on the OCM server under your user.

1. `setup.bat` (run once) creates `.venv`, installs the packages and Playwright Chromium, creates
   `src\secrets.env` from `src\secrets.env.example`, installs the `teams` server (`npm ci` +
   patches), prepares `ocm`, and registers the servers (`tfs`, `portal-ui`, `testrail`, `sv-desktop`,
   `outlook`, `teams`, `ocm`) in `%USERPROFILE%\.kiro\settings\mcp.json`.
2. Fill in your credentials in `src\secrets.env` (`PORTAL_*`, `TFS_*`, `TESTRAIL_*`, `OCM_*`) and save.
3. In Kiro open this folder (File > Open Folder), so the rules in `.kiro\steering\` load, then restart
   Kiro or reconnect the servers in the MCP panel.
4. `teams`: ask the assistant to run `teams_login` once. It signs in silently with your Windows
   account (SSO) or opens Edge for the normal Microsoft sign-in. The session is stored encrypted in
   `%APPDATA%\teams-mcp-server\` (per user, never in the repo).

`teams` and `outlook` act as you, with your own permissions. All tools that send, create, change or
cancel something default to dry-run: the assistant shows a preview first and needs your OK.

Existing entries in `mcp.json` keep their own settings (`autoApprove`, `timeout`); only `command` and
`args` are pointed at `run.bat`. New entries get `timeout` 120000 and no `autoApprove`, so Kiro asks
before each tool call until you add `autoApprove` yourself. If Claude desktop is installed, its config
is updated too.

### Automatic updates

The Kiro config does not start Python directly; it starts `run.bat portal|tfs|desktop|testrail|outlook|teams|ocm`
(for `teams`, `run.bat` also re-applies `vendor\msteams-mcp\patches\` and runs `npm ci` when
`package-lock.json` changed). Every
time Kiro starts the servers, `run.bat` runs `git pull --ff-only`, reinstalls packages only if
`requirements*.txt` changed, and then starts the server. So after a push to `main`, each user gets the
new code the next time Kiro is restarted - nothing to run by hand.

- After the pull, `run.bat` also runs `scripts\register_mcp.py`, so servers added to the repo (for example
  `teams`, `outlook`) appear in `mcp.json` without re-running `setup.bat` (existing entries keep their
  settings; a backup is written before any change). Kiro shows them after its next restart.
- If the pull fails (no VPN, local changes) the server still starts with the current version.
- Details are logged to `.update.log` (git-ignored).
- To pin a machine to its current version, create an empty file named `.no-autoupdate` in the repo folder.
- Work on a `dev` branch and merge to `main` only after checking; users follow `main`.

### Personal changes (keep updates conflict-free)

`git pull` only updates shared files, it never deletes your own files. It does stop when you edited a shared
file that the update also changes, or when your own file has the same path as a new ToolHub file. Keep
personal things out of shared files:

| What | Where (git-ignored) |
| --- | --- |
| Own scripts, Task Scheduler jobs, templates, exports | `local\` (see `local\README.md`) |
| Own answer preferences in Kiro ("show bugs as a short list") | `.kiro\steering\personal.md` |
| Credentials, own settings | `src\secrets.env` |

Kiro follows `.kiro\steering\personal-space.md`: when a user asks for something only for themselves, it
puts it in these places instead of editing shared files. A personal rule can change how answers look in
chat, but never the data written to TFS / TestRail / mail or the safety rules (OCM test numbers, dry-run
and approval).

**Own MCP servers are not allowed.** On every server start `scripts\register_mcp.py` disables
(`"disabled": true`, never deletes, backup first) every server in the Kiro `mcp.json` (user-level and this
repo's `.kiro\settings\mcp.json`) that is not a ToolHub server and not listed in
`src\config\mcp_allowlist.json`. The maintainer adds a name to that list to allow it; the action is logged
in `.update.log`.

`ToolHubSetup.exe` lists anything that still blocks an update; **Fix and update** stashes
edited shared files and moves clashing personal files to `local\_moved\` (nothing is deleted).

## Manual install

```powershell
pip install -r requirements.txt
# for the sv-desktop server only:
pip install -r requirements-desktop.txt
```

## Running

The MCP servers are normally launched by the MCP client (see Configuration). To run a server by hand:

```powershell
python src\tfs_mcp_server.py
python src\portal_mcp_server.py
python src\desktop_mcp_server.py
```

The defect monitor runs through the scripts in `scripts\`:

- `scripts\run_monitor_dryrun.bat` — dry run: writes `src\defect_monitor_preview.html`, sends nothing.
- `scripts\run_monitor_test_mail.bat` — sends all mail only to the `MONITOR_ME` address.
- `scripts\run_monitor.bat` — the normal run invoked by Task Scheduler.
- `scripts\install_monitor_task.bat` — registers the weekday 16:30 scheduled task.
- `scripts\migrate_secrets.bat`, `scripts\setup_sv_desktop.bat` — tooling helpers.

## Configuration

MCP client configs point at the server entry points in `src\`:

- Claude Desktop: `C:\Users\<user>\AppData\Roaming\Claude\claude_desktop_config.json`
- Kiro: `C:\Users\<user>\.kiro\settings\mcp.json`

## Secrets

Secret values live in `src\secrets.env` and are read by the servers at runtime. This file is
git-ignored and must never be committed. It holds keys such as `TFS_USER`, `TFS_PASSWORD`,
`PORTAL_USER`, `PORTAL_PASS`, and `TEAMS_WEBHOOK_URL` (key names only — never store or share the
values in the repo). A template is in `src\secrets.env.example`.
