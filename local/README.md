# local\ - your personal space

Everything in this folder (except this README) is ignored by git:

- `git pull`, `run.bat` and `ToolHubSetup.exe` never change or delete it;
- nothing here is pushed to GitHub, so it stays on your PC only.

Put here anything that is only for you: your own scripts (for example a daily TFS report at 09:00),
Task Scheduler launchers, templates, notes, exports.

Suggested layout:

```
local\
├── scripts\     your scripts (python local\scripts\my_report.py)
├── tasks\       .bat files started by Windows Task Scheduler
├── templates\   your own report / mail templates
└── output\      files your scripts produce
```

Tips:

- Use the repo's Python: `.venv\Scripts\python.exe local\scripts\my_report.py`, so the same packages
  (requests, requests-ntlm, openpyxl ...) are available.
- Read credentials from `src\secrets.env` instead of copying them into your script.
- Do not edit files outside `local\` for personal needs. A change to a shared file blocks updates
  (`ToolHubSetup.exe` would have to stash it). If something should change for the whole team, ask the
  ToolHub maintainer (Said Gaziyev).
- Personal Kiro rules (for example "show bugs to me as a short list") go into
  `.kiro\steering\personal.md`, which is also ignored by git. See `.kiro\steering\personal-space.md`.
- `local\_moved\` is created by `ToolHubSetup.exe` when one of your files had the same name as a new
  ToolHub file. Your file is moved there, never deleted.
