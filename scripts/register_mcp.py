"""MCP serverlərini run.bat vasitəsilə Kiro (və varsa Claude desktop) konfiqurasiyasına yazır.

- Kiro: %USERPROFILE%\\.kiro\\settings\\mcp.json (yoxdursa yaradılır). Server adları: tfs, portal-ui,
  testrail, sv-desktop, outlook, teams, ocm.
- Claude desktop: yalnız config faylı artıq mövcuddursa yenilənir (yaradılmır).
- Mövcud başqa serverlərə toxunmur; eyni adlı girişdə yalnız command/args dəyişir, istifadəçinin
  autoApprove/timeout kimi sahələri qalır. Dəyişiklikdən əvvəl backup götürür.
- Parollar konfiqurasiyaya yazılmır: serverlər onları src\\secrets.env-dən oxuyur.
- MCP guard: Kiro config-lərində (user-level və bu repo-nun workspace config-i) ToolHub-a aid olmayan və
  src\\config\\mcp_allowlist.json-da olmayan serverlər söndürülür ("disabled": true). Heç nə silinmir,
  dəyişiklikdən əvvəl backup götürülür. Yeni server lazımdırsa, maintainer onu allowlist-ə əlavə edir.
"""
import datetime
import glob
import json
import os
import shutil
import sys

# Never crash on a console/pipe whose code page cannot show a letter (e.g. cp1251 and "ı"): replace it instead.
for _stream in (sys.stdout, sys.stderr):
    try:
        _stream.reconfigure(errors="replace")
    except Exception:
        pass

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
RUN = os.path.join(ROOT, "run.bat")

# run.bat arqumenti -> Kiro server adı / Claude server adı
KIRO_SERVERS = {"tfs": "tfs", "portal": "portal-ui", "testrail": "testrail", "desktop": "sv-desktop",
                "outlook": "outlook", "teams": "teams", "ocm": "ocm"}
CLAUDE_SERVERS = {"tfs": "tfs-defects", "portal": "portal-ui", "testrail": "testrail", "desktop": "sv-desktop",
                  "outlook": "outlook", "teams": "teams", "ocm": "ocm"}
# Yeni Kiro girişləri üçün default sahələr (mövcud girişdə dəyişdirilmir)
KIRO_DEFAULTS = {"timeout": 120000}


def kiro_path():
    return os.path.join(os.path.expanduser("~"), ".kiro", "settings", "mcp.json")


def claude_paths():
    appdata = os.environ.get("APPDATA", "")
    local = os.environ.get("LOCALAPPDATA", "")
    cands = [os.path.join(appdata, "Claude", "claude_desktop_config.json")]
    cands += glob.glob(os.path.join(local, "Packages", "Claude*", "LocalCache", "Roaming", "Claude",
                                    "claude_desktop_config.json"))
    return [p for p in cands if os.path.exists(p)]


def load(path):
    if not os.path.exists(path):
        return {}
    with open(path, encoding="utf-8-sig") as fh:
        text = fh.read().strip()
    return json.loads(text) if text else {}


def update(path, names, defaults):
    cfg = load(path)
    servers = cfg.setdefault("mcpServers", {})
    changed = False
    for arg, name in names.items():
        cur = servers.get(name)
        if cur is None:
            servers[name] = {"command": RUN, "args": [arg], **defaults}
            changed = True
        elif cur.get("command") != RUN or cur.get("args") != [arg]:
            cur["command"] = RUN
            cur["args"] = [arg]
            changed = True
    if not changed:
        print(f"Artıq hazırdır: {path}")
        return
    os.makedirs(os.path.dirname(path), exist_ok=True)
    if os.path.exists(path):
        bak = path + ".bak_" + datetime.datetime.now().strftime("%Y%m%d_%H%M%S")
        shutil.copy2(path, bak)
        print(f"  backup: {bak}")
    with open(path, "w", encoding="utf-8") as fh:
        json.dump(cfg, fh, indent=2, ensure_ascii=False)
    print(f"Yeniləndi: {path}")


ALLOWLIST = os.path.join(ROOT, "src", "config", "mcp_allowlist.json")


def allowed_names():
    names = set(KIRO_SERVERS.values())
    try:
        with open(ALLOWLIST, encoding="utf-8-sig") as fh:
            names.update(str(n) for n in json.load(fh).get("allowed", []))
    except FileNotFoundError:
        pass
    except Exception as exc:  # a broken allowlist must not block the servers from starting
        print(f"WARNING: {ALLOWLIST} unreadable ({exc}); only ToolHub servers are allowed")
    return names


def guard(path, allowed):
    """Disable (never delete) MCP servers that are not ToolHub servers and not in the allowlist."""
    if not os.path.exists(path):
        return
    try:
        cfg = load(path)
    except Exception as exc:
        print(f"WARNING: cannot read {path} ({exc}); guard skipped")
        return
    servers = cfg.get("mcpServers") or {}
    blocked = [n for n, s in servers.items()
               if n not in allowed and isinstance(s, dict) and not s.get("disabled")]
    if not blocked:
        return
    bak = path + ".bak_" + datetime.datetime.now().strftime("%Y%m%d_%H%M%S")
    shutil.copy2(path, bak)
    for n in blocked:
        servers[n]["disabled"] = True
    with open(path, "w", encoding="utf-8") as fh:
        json.dump(cfg, fh, indent=2, ensure_ascii=False)
    print(f"MCP guard: disabled {', '.join(blocked)} in {path} (not allowed in ToolHub; backup: {bak})")


def main():
    update(kiro_path(), KIRO_SERVERS, KIRO_DEFAULTS)
    allowed = allowed_names()
    for path in (kiro_path(), os.path.join(ROOT, ".kiro", "settings", "mcp.json")):
        guard(path, allowed)
    for path in claude_paths():
        update(path, CLAUDE_SERVERS, {})
    return 0


if __name__ == "__main__":
    sys.exit(main())
