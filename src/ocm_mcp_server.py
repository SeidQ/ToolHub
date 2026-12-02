"""OCM MCP server: UI testing of Azercell OCM (Online Customer Manager).

OCM is a Java 6 Swing app started by Java Web Start. A small Java agent
(agent/ocm-agent.jar, loaded via JAVA_TOOL_OPTIONS) runs inside the OCM JVM and
exposes a localhost-only, token-protected HTTP API (component tree, click, fill,
pop-up events, screenshots). This server wraps that API as MCP tools.

Rules (see .kiro/steering/ocm-rules.md):
- Only test numbers from OCM_TEST_NUMBERS may be typed into OCM. Any value that
  contains a phone-like digit run is checked against that allowlist and rejected
  otherwise. This is enforced here, not left to the model.
- Login credentials come from src/secrets.env (OCM_USERNAME / OCM_PASSWORD) and are never
  returned or logged.
Layout (toolhub repo): agent = ocm/agent/ocm-agent.jar, setup = scripts/setup_ocm.py (run by run.bat).
"""
import datetime
import json
import os
import re
import subprocess
import tempfile
import time
import urllib.error
import urllib.parse
import urllib.request

from mcp.server.fastmcp import FastMCP

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, ".."))
AGENT_JAR = os.path.join(ROOT, "ocm", "agent", "ocm-agent.jar")
AGENT_PORT = 17321
JNLP_URL = "http://ocm.azercell.com:8080/OCM.jnlp"
JAVAWS = [r"C:\Program Files (x86)\Java\jre6\bin\javaws.exe", r"C:\Windows\SysWOW64\javaws.exe"]
INFO_FILE = os.path.join(tempfile.gettempdir(), "ocm-agent.json")
LOG = os.path.join(ROOT, "artifacts", "ocm_mcp.log")
DIGITS_RE = re.compile(r"\d[\d\s\-()+]{5,}\d")


def _load_env():
    path = os.path.join(HERE, "secrets.env")
    if not os.path.exists(path):
        return
    with open(path, encoding="utf-8-sig") as fh:
        for line in fh:
            line = line.strip()
            if not line or line.startswith("#") or "=" not in line:
                continue
            k, v = line.split("=", 1)
            os.environ.setdefault(k.strip(), v.strip().strip('"').strip("'"))


_load_env()

mcp = FastMCP(
    "ocm",
    instructions=(
        "UI testing of Azercell OCM (Java Swing CRM). Start with ocm_status; use ocm_launch if the agent "
        "is not running, then ocm_login. Find components with ocm_tree / ocm_find and act with paths. "
        "Prefer the high-level tools: ocm_search(number) -> ocm_open(section) -> ocm_form(); handle dialogs "
        "with ocm_popup; fill by label with ocm_fill(label=...). Data-changing buttons need confirm=true "
        "and the user's explicit approval. "
        "Every action returns new pop-ups/dialogs (events) - always report error pop-ups to the user. "
        "RULE: only numbers from ocm_test_numbers may be searched or typed; never invent numbers. "
        "Answer in the user's language."
    ),
)


# ---------------------------------------------------------------- helpers
def _log(entry: dict):
    try:
        os.makedirs(os.path.dirname(LOG), exist_ok=True)
        with open(LOG, "a", encoding="utf-8") as fh:
            fh.write(json.dumps({"time": datetime.datetime.now().isoformat(timespec="seconds"), **entry},
                                ensure_ascii=False) + "\n")
    except OSError:
        pass


def _norm(num: str) -> str:
    d = re.sub(r"\D", "", num or "")
    return d[-9:] if len(d) >= 9 else d


def _allowlist() -> list:
    raw = os.environ.get("OCM_TEST_NUMBERS", "")
    return [x.strip() for x in re.split(r"[,;\s]+", raw) if x.strip()]


def _check_value(value: str):
    """Raise if value contains a phone-like number that is not an allowed test number."""
    allowed = {_norm(x) for x in _allowlist()}
    for m in DIGITS_RE.finditer(value or ""):
        n = _norm(m.group(0))
        if len(n) >= 7 and n not in allowed:
            raise ValueError(
                f"Blocked: '{m.group(0)}' is not in OCM_TEST_NUMBERS. Only the user's test numbers may be used in OCM.")


def _info():
    if not os.path.exists(INFO_FILE):
        return None
    try:
        with open(INFO_FILE, encoding="utf-8") as fh:
            return json.load(fh)
    except (OSError, ValueError):
        return None


def _call(_endpoint: str, timeout: float = 20, **params):
    info = _info()
    if not info:
        return {"ok": False, "error": "agent not running (no ocm-agent.json). Use ocm_launch."}
    q = {k: str(v) for k, v in params.items() if v is not None}
    url = f"http://127.0.0.1:{info.get('port', AGENT_PORT)}{_endpoint}"
    if q:
        url += "?" + urllib.parse.urlencode(q)
    req = urllib.request.Request(url, headers={"X-Token": info["token"]})
    try:
        with urllib.request.urlopen(req, timeout=timeout) as r:
            return json.loads(r.read().decode("utf-8"))
    except urllib.error.HTTPError as e:
        try:
            return json.loads(e.read().decode("utf-8"))
        except ValueError:
            return {"ok": False, "error": f"HTTP {e.code}"}
    except (urllib.error.URLError, OSError) as e:
        return {"ok": False, "error": f"agent unreachable: {e}"}


def _last_seq() -> int:
    r = _call("/events", since=10 ** 12)
    return int(r.get("last_seq", 0)) if r.get("ok") else 0


def _new_events(since: int, wait: float, settle: float = 0.6) -> list:
    """Poll for events after `since`; stop `settle` s after the last new event or at `wait`."""
    end = time.time() + wait
    seen, last_change = [], time.time()
    while time.time() < end:
        r = _call("/events", since=since)
        evs = r.get("events", []) if r.get("ok") else []
        if len(evs) != len(seen):
            seen, last_change = evs, time.time()
        elif seen and time.time() - last_change >= settle:
            break
        time.sleep(0.25)
    return seen


def _is_wait(e: dict) -> bool:
    """OCM's 'Please wait...' progress dialog is not a pop-up the user must act on."""
    return (e.get("class") or "").endswith("OCMWaitDialog")


def _popups(events: list) -> list:
    return [e for e in events if e.get("kind") == "window_opened" and e.get("text") and not _is_wait(e)]


def _target(path, name, text, cls, window):
    return {"path": path, "name": name, "text": text, "class": cls, "window": window}


# ---------------------------------------------------------------- data-changing actions guard
# Buttons/checkboxes whose click can change customer data in OCM. They need confirm=True.
GUARDED_RE = re.compile(
    r"\b(save|delete|remove|create|edit|assign|deassign|activate|deactivate|change|submit|send|apply|"
    r"approve|reject|terminate|block|unblock|suspend|resume|transfer|takeover|new address|access to save|"
    r"contract received|print call details|resold|refund|pay|payment|register|reserve|release)\b", re.I)


def _guard(text: str, confirm: bool):
    if text and GUARDED_RE.search(text) and not confirm:
        return {"ok": False, "blocked": True,
                "error": f"'{text}' can change data in OCM. Ask the user, then call again with confirm=true "
                         "(only on agreed test numbers)."}
    return None


# ---------------------------------------------------------------- layout helpers
HTML_RE = re.compile(r"<[^>]+>")
INPUT_CLASSES = ("JTextField", "JTextArea", "JComboBox", "JPasswordField", "JFormattedTextField",
                 "JTextPane", "JEditorPane", "JSpinner")
SKIP_CLASS_PARTS = ("ComboBoxEditor", "ComboBoxButton", "ArrowButton")


def _clean(t: str) -> str:
    return re.sub(r"\s+", " ", HTML_RE.sub(" ", t or "")).strip()


def _cls(c) -> str:
    return (c.get("class") or "").rsplit(".", 1)[-1]


def _is_input(c) -> bool:
    k = c.get("class") or ""
    if any(p in k for p in SKIP_CLASS_PARTS):
        return False
    return _cls(c).endswith(INPUT_CLASSES) or "DateLP" in k or "pvNum" in k


def _components(window: int = 0) -> list:
    r = _call("/tree", window=window, depth=80)
    return r.get("components", []) if r.get("ok") else []


def _content_area(comps: list):
    """Right-hand working area: below the header and to the right of the left menu JTree."""
    menu = next((c for c in comps if _cls(c) == "JTree"), None)
    if not menu or "abs" not in menu:
        return comps
    mx = menu["abs"][0] + menu["abs"][2]
    my = menu["abs"][1]
    return [c for c in comps if "abs" in c and c["abs"][0] >= mx - 2 and c["abs"][1] >= my - 40
            and c["path"] != menu["path"]]


def _pair(comps: list) -> dict:
    """Pair labels with the inputs on their right (same row) or directly below."""
    labels = [c for c in comps if _cls(c) == "JLabel" and _clean(c.get("text"))]
    inputs = [c for c in comps if _is_input(c)]
    owner = {}
    for inp in inputs:
        ix, iy, iw, ih = inp["abs"]
        icy = iy + ih / 2
        best, best_d = None, None
        for lb in labels:
            lx, ly, lw, lh = lb["abs"]
            lcy = ly + lh / 2
            if lx < ix and abs(lcy - icy) <= max(12, ih / 2 + 4):
                d = ix - (lx + min(lw, 160))
                if d > -150 and (best_d is None or d < best_d):
                    best, best_d = lb, d
        if best is None:  # label above the field
            for lb in labels:
                lx, ly, lw, lh = lb["abs"]
                if ly + lh <= iy + 2 and iy - (ly + lh) <= 30 and lx <= ix + iw and lx + lw >= ix:
                    d = 1000 + iy - (ly + lh)
                    if best_d is None or d < best_d:
                        best, best_d = lb, d
        owner.setdefault(best["path"] if best else None, []).append(inp)
    return {"labels": labels, "inputs": inputs, "owner": owner}


def _value(c):
    t = c.get("text")
    return "" if t is None else str(t).strip()


def _form(comps: list, max_rows: int = 50) -> dict:
    p = _pair(comps)
    fields, used = {}, set()
    for lb in p["labels"]:
        ins = p["owner"].get(lb["path"])
        if not ins:
            continue
        used.add(lb["path"])
        key = _clean(lb["text"]).rstrip(":").strip()
        base, n = key, 2
        while key in fields:
            key, n = f"{base} ({n})", n + 1
        ins = sorted(ins, key=lambda c: (c["abs"][1] // 10, c["abs"][0]))
        vals = [_value(c) for c in ins]
        entry = " / ".join(v for v in vals) if len(vals) > 1 else vals[0]
        meta = [c for c in ins if c.get("editable") is False or not c.get("enabled", True)]
        fields[key] = entry if not meta else {"value": entry, "read_only": True}
    for c in p["owner"].get(None, []):
        key = f"(unlabelled {_cls(c)} @{c['abs'][0]},{c['abs'][1]})"
        fields[key] = _value(c)
    checks = {_clean(c.get("text")): c.get("selected") for c in comps
              if _cls(c) in ("JCheckBox", "JRadioButton") and _clean(c.get("text"))}
    buttons = [{"text": _clean(c.get("text")), "enabled": c.get("enabled", True),
                **({"guarded": True} if GUARDED_RE.search(_clean(c.get("text"))) else {})}
               for c in comps if _cls(c) in ("JButton", "OCMJLinkButton", "JLinkButton") and _clean(c.get("text"))]
    texts = []
    for lb in p["labels"]:
        if lb["path"] in used:
            continue
        t = _clean(lb["text"])
        if t:
            texts.append(t + (" [red]" if (lb.get("fg") or "").lower() in ("#ff0000", "#cc0000") else ""))
    tables = []
    for c in comps:
        if _cls(c) == "JTable":
            t = _call("/table", path=c["path"], max=max_rows)
            if t.get("ok"):
                tables.append({"path": c["path"], "columns": t["columns"], "row_count": t["row_count"],
                               "rows": [dict(zip(t["columns"], r)) for r in t["rows"]]})
    return {"fields": fields, "checkboxes": checks, "buttons": buttons, "texts": texts, "tables": tables}


def _field_path(label: str, window: int = 0, comps: list = None):
    """Path of the input next to a label (exact text, ':' optional). For combo boxes, the editor."""
    comps = comps if comps is not None else _components(window)
    want = _clean(label).rstrip(":").strip().lower()
    p = _pair(comps)
    for lb in p["labels"]:
        if _clean(lb["text"]).rstrip(":").strip().lower() == want and p["owner"].get(lb["path"]):
            inp = sorted(p["owner"][lb["path"]], key=lambda c: c["abs"][0])[0]
            if _cls(inp).endswith("JComboBox"):
                ed = next((c for c in comps if c["path"].startswith(inp["path"] + "/")
                           and "ComboBoxEditor" in (c.get("class") or "")), None)
                if ed:
                    return ed["path"]
            return inp["path"]
    return None


def _open_popups() -> list:
    """Visible dialogs other than the main window and the 'Please wait...' dialog."""
    out = []
    for w in _call("/windows").get("windows", []) or []:
        if w["index"] == 0 or (w.get("class") or "").endswith("OCMWaitDialog"):
            continue
        txt = _call("/read", path=f"w{w['index']}").get("text", "")
        out.append({"window": w["index"], "title": w.get("title"), "class": w.get("class"),
                    "message_type": w.get("message_type"), "text": txt})
    return out


def _wait_idle(timeout: float = 30) -> bool:
    """Wait until OCM's 'Please wait...' dialog is gone or a pop-up needs attention."""
    end, quiet_since = time.time() + timeout, None
    while time.time() < end:
        wins = _call("/windows").get("windows", []) or []
        busy = any((w.get("class") or "").endswith("OCMWaitDialog") for w in wins)
        popup = any(w["index"] > 0 and not (w.get("class") or "").endswith("OCMWaitDialog") for w in wins)
        if popup:
            return True
        if not busy:
            quiet_since = quiet_since or time.time()
            if time.time() - quiet_since >= 0.6:
                return True
        else:
            quiet_since = None
        time.sleep(0.3)
    return False


# ---------------------------------------------------------------- tools
@mcp.tool()
def ocm_status() -> dict:
    """Agent/OCM state: is the agent up, open windows, logged in or not."""
    ping = _call("/ping", timeout=5)
    if not ping.get("ok"):
        return {"agent": "down", "detail": ping.get("error")}
    wins = _call("/windows")
    return {"agent": "up", "java": ping.get("java"), "pid": ping.get("pid"),
            "windows": wins.get("windows"), "logged_in": _logged_in(),
            "test_numbers": len(_allowlist())}


def _logged_in() -> bool:
    """After login OCM shows a '<USER> [logout]' link in the header (OCMGeneral)."""
    tree = _call("/tree", window=0, depth=12)
    for c in tree.get("components", []) or []:
        if (c.get("text") or "").strip().endswith("[logout]"):
            return True
    return False


@mcp.tool()
def ocm_test_numbers() -> dict:
    """The only numbers allowed in OCM (from OCM_TEST_NUMBERS in src/secrets.env)."""
    return {"test_numbers": _allowlist()}


@mcp.tool()
def ocm_launch(wait_seconds: int = 120) -> dict:
    """Start OCM via Java Web Start with the UI agent attached, and wait until the agent is up."""
    if _call("/ping", timeout=3).get("ok"):
        return {"started": False, "detail": "agent already running", **ocm_status()}
    javaws = next((p for p in JAVAWS if os.path.exists(p)), None)
    if not javaws:
        return {"started": False, "error": "javaws.exe not found"}
    staged = AGENT_JAR.replace(".jar", ".new.jar")
    if os.path.exists(staged):
        try:
            os.replace(staged, AGENT_JAR)
        except OSError as e:
            return {"started": False, "error": f"cannot install new agent jar (is OCM still running?): {e}"}
    if not os.path.exists(AGENT_JAR):
        return {"started": False, "error": f"agent jar missing: {AGENT_JAR} (run ocm/agent/build.ps1)"}
    if os.path.exists(INFO_FILE):
        os.remove(INFO_FILE)
    env = dict(os.environ)
    env["JAVA_TOOL_OPTIONS"] = f"-javaagent:{AGENT_JAR}={AGENT_PORT}"
    subprocess.Popen([javaws, JNLP_URL], env=env, close_fds=True)
    end = time.time() + wait_seconds
    while time.time() < end:
        if _info() and _call("/ping", timeout=3).get("ok"):
            if _call("/find", text="Log in", window=0).get("ok"):
                _log({"action": "launch", "ok": True})
                return {"started": True, **ocm_status()}
        time.sleep(2)
    return {"started": False, "error": f"agent/login screen not ready after {wait_seconds}s "
                                       "(check for a Java security prompt on screen)"}


@mcp.tool()
def ocm_login(wait_seconds: int = 60) -> dict:
    """Log in with OCM_USERNAME / OCM_PASSWORD from src/secrets.env. Returns pop-ups shown during login."""
    user, pwd = os.environ.get("OCM_USERNAME", ""), os.environ.get("OCM_PASSWORD", "")
    if not user or not pwd:
        return {"ok": False, "error": "OCM_USERNAME / OCM_PASSWORD missing in src/secrets.env"}
    if _logged_in():
        return {"ok": True, "detail": "already logged in"}
    btn = _call("/find", text="Log in", window=0)
    if not btn.get("ok"):
        return {"ok": False, "error": "login button not found", "detail": btn}
    parent = btn["component"]["path"].rsplit("/", 1)[0]
    tree = _call("/tree", window=0)
    comps = [c for c in tree.get("components", []) if c["path"].rsplit("/", 1)[0] == parent]
    u = next((c for c in comps if c["class"] == "javax.swing.JTextField"), None)
    p = next((c for c in comps if c["class"] == "javax.swing.JPasswordField"), None)
    if not u or not p:
        return {"ok": False, "error": "username/password fields not found next to the Log in button"}
    r1 = _call("/fill", path=u["path"], value=user)
    r2 = _call("/fill", path=p["path"], value=pwd)
    if not (r1.get("ok") and r2.get("ok")):
        return {"ok": False, "error": "could not fill login fields"}
    since = _last_seq()
    _call("/click", path=btn["component"]["path"])
    end = time.time() + wait_seconds
    logged = False
    while time.time() < end:
        if _logged_in():
            logged = True
            break
        evs = _call("/events", since=since).get("events", [])
        if any(e.get("kind") == "window_opened" and e.get("text") and not _is_wait(e) for e in evs):
            break  # a real dialog (office chooser / error) needs attention
        time.sleep(1)
    events = _new_events(since, 2)
    if logged:
        _call("/trace_install")
    info = _call("/read", path=parent)
    _log({"action": "login", "user": user, "ok": logged})
    return {"ok": logged, "user": user, "popups": _popups(events),
            "login_panel_text": info.get("text") if not logged else None}


@mcp.tool()
def ocm_windows() -> dict:
    """List visible OCM windows/dialogs (index, title, class, message_type for JOptionPane)."""
    return _call("/windows")


@mcp.tool()
def ocm_tree(window: int = 0, depth: int = 60, all_components: bool = False) -> dict:
    """Component tree of a window. Default lists only components with text/name, tables, trees and tabs.
    Each item has a `path` (e.g. w0/0/1/3) to pass to other tools."""
    return _call("/tree", window=window, depth=depth, all=1 if all_components else 0)


@mcp.tool()
def ocm_find(text: str = None, name: str = None, cls: str = None, window: int = None) -> dict:
    """Find the first visible component by exact text, Swing name, or class-name suffix (e.g. 'JTable')."""
    return _call("/find", **_target(None, name, text, cls, window))


@mcp.tool()
def ocm_read(path: str = None, text: str = None, name: str = None, window: int = None) -> dict:
    """All visible text inside a component/window (passwords are masked)."""
    return _call("/read", **_target(path, name, text, None, window))


@mcp.tool()
def ocm_click(path: str = None, text: str = None, name: str = None, window: int = None,
              wait_seconds: float = 30, confirm: bool = False, occurrence: int = None) -> dict:
    """Click a button/checkbox/link (by exact text or path) and wait until OCM is idle.
    Returns pop-ups and the server calls it caused. If several components have the same text
    (e.g. two 'Save' buttons) pass occurrence=1..n (top-to-bottom, left-to-right).
    Buttons that can change data (Save, Delete, Create/edit Contract, Access to Save, ...) are
    refused unless confirm=true; ask the user first."""
    if text and not path and not name:
        clickable = ("JButton", "JCheckBox", "JRadioButton", "JToggleButton", "JMenuItem", "LinkButton")
        same = sorted([c for c in _components(window or 0)
                       if _clean(c.get("text")) == _clean(text) and _cls(c).endswith(clickable)],
                      key=lambda c: (c["abs"][1] // 10, c["abs"][0]) if "abs" in c else (0, 0))
        if not same:
            return {"ok": False, "error": f"no clickable component with text '{text}'"}
        if len(same) > 1 and not occurrence:
            return {"ok": False, "error": f"{len(same)} components have text '{text}'; pass occurrence=1..{len(same)}",
                    "candidates": [{"occurrence": i + 1, "enabled": c.get("enabled"), "position": c.get("abs", [])[:2]}
                                   for i, c in enumerate(same)]}
        if occurrence and not 1 <= occurrence <= len(same):
            return {"ok": False, "error": f"occurrence must be 1..{len(same)}"}
        path = same[(occurrence or 1) - 1]["path"]
    target = _call("/find", **_target(path, name, None if path else text, None, window))
    if not target.get("ok"):
        return target
    comp = target["component"]
    blocked = _guard(_clean(comp.get("text") or text or ""), confirm)
    if blocked:
        _log({"action": "click_blocked", "text": comp.get("text")})
        return blocked
    since = _last_seq()
    tseq = _trace_seq()
    r = _call("/click", path=comp["path"])
    if not r.get("ok"):
        return r
    _wait_idle(wait_seconds)
    events = _new_events(since, 1.5)
    _log({"action": "click", "path": r.get("path"), "text": comp.get("text"), "confirm": confirm})
    return {"ok": True, "path": r.get("path"), "clicked": comp.get("text"),
            "popups": _popups(events), "open_popups": _open_popups(), "server_calls": _trace_since(tseq)}


@mcp.tool()
def ocm_fill(value: str, label: str = None, path: str = None, name: str = None, window: int = None) -> dict:
    """Type text into a field (replaces its content). Address the field by its label text
    (e.g. label="MSISDN:" or "First name") or by path. Numbers must be in OCM_TEST_NUMBERS."""
    try:
        _check_value(value)
    except ValueError as e:
        _log({"action": "fill_blocked", "path": path, "label": label})
        return {"ok": False, "error": str(e)}
    if label and not path:
        path = _field_path(label, window or 0)
        if not path:
            return {"ok": False, "error": f"no input field next to label '{label}'"}
    r = _call("/fill", **_target(path, name, None, None, window), value=value)
    _log({"action": "fill", "path": r.get("path"), "label": label, "ok": r.get("ok")})
    return r


@mcp.tool()
def ocm_form(window: int = 0, whole_window: bool = False, max_rows: int = 50) -> dict:
    """Read the current OCM screen as data: fields {label: value}, checkboxes {text: selected},
    buttons (enabled, guarded=can change data), free texts (messages, red warnings) and tables.
    By default only the working area right of the menu is read."""
    comps = _components(window)
    if not comps:
        return {"ok": False, "error": "no components (is the agent up?)"}
    area = comps if whole_window or window != 0 else _content_area(comps)
    root = _call("/tree_items").get("rows", [{}])
    return {"ok": True, "selected_msisdn": (root[0].get("text") if root else None),
            **_form(area, max_rows), "open_popups": _open_popups()}


@mcp.tool()
def ocm_open(section: str, wait_seconds: float = 30) -> dict:
    """Open a section from the left OCM menu (e.g. 'Contact', 'Services', 'Balance Info') and
    return its content like ocm_form. A customer must be selected first (ocm_search)."""
    since = _last_seq()
    tseq = _trace_seq()
    r = _call("/tree_click", text=section)
    if not r.get("ok"):
        items = [x["text"] for x in _call("/tree_items").get("rows", [])]
        return {"ok": False, "error": f"menu item '{section}' not found", "menu": items}
    _wait_idle(wait_seconds)
    events = _new_events(since, 1.0)
    _log({"action": "open", "section": section})
    return {"section": section, "popups": _popups(events), **ocm_form(), "server_calls": _trace_since(tseq)}


@mcp.tool()
def ocm_popup(action: str = "read", button: str = None, window: int = None) -> dict:
    """Handle OCM pop-ups. action='read' lists open dialogs with their text; action='ok' / 'cancel'
    presses that button (or `button` = exact button text) in the dialog (`window`, default: topmost)."""
    pops = _open_popups()
    if action == "read" or not pops:
        return {"ok": True, "open_popups": pops}
    target = next((p for p in pops if p["window"] == window), None) if window is not None else pops[-1]
    if not target:
        return {"ok": False, "error": f"no pop-up in window {window}", "open_popups": pops}
    names = [button] if button else (["Ok", "OK", "Yes", "Close"] if action == "ok" else ["Cancel", "No", "Close"])
    blocked = _guard(button or "", False) if button else None
    if blocked:
        return blocked
    for n in names:
        f = _call("/find", text=n, window=target["window"])
        if f.get("ok"):
            since = _last_seq()
            _call("/click", path=f["component"]["path"])
            _wait_idle(30)
            events = _new_events(since, 1.0)
            _log({"action": "popup", "button": n, "title": target.get("title")})
            return {"ok": True, "pressed": n, "dialog": target, "popups": _popups(events),
                    "open_popups": _open_popups()}
    return {"ok": False, "error": f"none of {names} found in the dialog", "dialog": target}


@mcp.tool()
def ocm_search(number: str, search_by: str = "Directory Number", prepaid: bool = None,
               close_info_popups: bool = True, wait_seconds: float = 60) -> dict:
    """Search a customer by number (must be in OCM_TEST_NUMBERS) in one call: opens Search, fills
    the search field, presses Search, waits, and returns the result rows and every pop-up shown.
    search_by = radio button text. Default 'Directory Number' = MSISDN (label 'MSISDN:').
    'Subscriber' searches by Custcode; others: Storage Medium, Port, Contract #, Passport, ...
    Informational pop-ups ('Attention!!!' etc.) are reported and closed with Ok when
    close_info_popups=true, so the customer becomes the selected one."""
    try:
        _check_value(number)
    except ValueError as e:
        return {"ok": False, "error": str(e)}
    if not re.sub(r"\D", "", number):
        return {"ok": False, "error": "number is empty"}
    if not _logged_in():
        return {"ok": False, "error": "not logged in (use ocm_login)"}
    tseq = _trace_seq()
    r = _call("/tree_click", text="Search")
    if not r.get("ok"):
        return {"ok": False, "error": "Search menu item not found"}
    _wait_idle(20)
    comps = _components(0)
    if search_by:
        radio = next((c for c in comps if _cls(c) == "JRadioButton" and _clean(c.get("text")) == search_by), None)
        if not radio:
            return {"ok": False, "error": f"search option '{search_by}' not found",
                    "options": [_clean(c.get("text")) for c in comps if _cls(c) == "JRadioButton"]}
        if not radio.get("enabled", True):
            return {"ok": False, "error": f"search option '{search_by}' is disabled for this user"}
        if not radio.get("selected"):
            _call("/click", path=radio["path"])
            time.sleep(0.4)
    if prepaid is not None:
        cb = next((c for c in comps if _cls(c) == "JCheckBox" and _clean(c.get("text")) == "PrePaid number"), None)
        if cb and bool(cb.get("selected")) != bool(prepaid):
            _call("/click", path=cb["path"])
            time.sleep(0.4)
        comps = _components(0)
    comps = _components(0)  # the field label changes with the selected radio button
    btn = next((c for c in comps if _cls(c) == "JButton" and _clean(c.get("text")) == "Search"), None)
    btn_y = btn["abs"][1] if btn else 0
    combos = sorted([c for c in comps if _cls(c) == "JComboBox" and "abs" in c and c["abs"][1] <= btn_y + 5],
                    key=lambda c: -c["abs"][1])
    field, field_label = None, None
    if combos:
        ed = next((c for c in comps if c["path"].startswith(combos[0]["path"] + "/")
                   and "ComboBoxEditor" in (c.get("class") or "")), None)
        field = ed["path"] if ed else combos[0]["path"]
        lab = [lb for lb in _pair(comps)["labels"] if combos[0] in _pair(comps)["owner"].get(lb["path"], [])]
        field_label = _clean(lab[0]["text"]) if lab else None
    if not field or not btn:
        return {"ok": False, "error": "search field or Search button not found"}
    f = _call("/fill", path=field, value=number.strip())
    if not f.get("ok"):
        return {"ok": False, "error": f"could not fill MSISDN: {f.get('error')}"}
    since = _last_seq()
    _call("/click", path=btn["path"])
    started = time.time()
    _wait_idle(wait_seconds)
    shown, closed = [], []
    for _ in range(5):  # several info dialogs can follow each other
        pops = _open_popups()
        if not pops:
            break
        shown.extend(pops)
        top = pops[-1]
        is_info = "InformationDialog" in (top.get("class") or "") or (top.get("message_type") in ("info", "warning", "plain"))
        if not (close_info_popups and is_info):
            break
        res = ocm_popup("ok", window=top["window"])
        if not res.get("ok"):
            break
        closed.append(top.get("title"))
        _wait_idle(wait_seconds)
    events = _new_events(since, 1.0)
    table = None
    for c in _components(0):
        if _cls(c) == "JTable":
            t = _call("/table", path=c["path"], max=50)
            if t.get("ok") and "GSM" in t.get("columns", []):
                table = t
                break
    rows = [dict(zip(table["columns"], [str(v).strip() for v in r])) for r in table["rows"]] if table else []
    root = _call("/tree_items").get("rows", [{}])
    _log({"action": "search", "number": number, "rows": len(rows), "popups": len(shown)})
    msg = [t for t in _form(_content_area(_components(0)), 0)["texts"] if t not in ("OK",)]
    return {"ok": True, "number": number, "search_by": search_by, "field_label": field_label,
            "message": msg[0] if msg else None, "seconds": round(time.time() - started, 1),
            "result_count": len(rows), "results": rows,
            "selected_msisdn": root[0].get("text") if root else None,
            "popups": [{k: p.get(k) for k in ("title", "class", "message_type", "text")} for p in shown]
                      or [{k: e.get(k) for k in ("title", "class", "text")} for e in _popups(events)],
            "closed_popups": closed, "still_open_popups": _open_popups(),
            "server_calls": _trace_since(tseq)}


@mcp.tool()
def ocm_select(value: str = None, index: int = None, path: str = None, name: str = None,
               window: int = None) -> dict:
    """Select a combo-box item by exact text or index. On a miss returns the available items."""
    if value:
        try:
            _check_value(value)
        except ValueError as e:
            return {"ok": False, "error": str(e)}
    return _call("/select", **_target(path, name, None, None, window), value=value, index=index)


@mcp.tool()
def ocm_tab(title: str = None, index: int = None, path: str = None, window: int = None) -> dict:
    """Switch a tabbed pane (path of the JTabbedPane) to a tab by title or index."""
    return _call("/tab", **_target(path, None, None, None, window), title=title, index=index)


@mcp.tool()
def ocm_table(path: str = None, window: int = None, max_rows: int = 200) -> dict:
    """Read a JTable: columns and rows (as displayed values)."""
    if not path:
        t = next((c for c in _components(window or 0) if _cls(c) == "JTable"), None)
        if not t:
            return {"ok": False, "error": "no JTable on screen"}
        path = t["path"]
    return _call("/table", path=path, max=max_rows)


@mcp.tool()
def ocm_tree_items(path: str = None, expand_all: bool = False) -> dict:
    """Rows of a JTree (e.g. the left OCM menu): row index, text, depth, leaf/expanded/selected."""
    return _call("/tree_items", path=path, expand_all=1 if expand_all else 0)


@mcp.tool()
def ocm_tree_click(text: str = None, row: int = None, path: str = None, clicks: int = 1,
                   wait_seconds: float = 4) -> dict:
    """Click a JTree row (by exact text or row index) with real mouse events. Returns new pop-ups."""
    since = _last_seq()
    r = _call("/tree_click", path=path, text=text, row=row, clicks=clicks)
    if not r.get("ok"):
        return r
    events = _new_events(since, wait_seconds)
    _log({"action": "tree_click", "text": text, "row": row})
    return {"ok": True, "popups": _popups(events), "events": events}


@mcp.tool()
def ocm_table_click(row: int, col: int = 0, path: str = None, clicks: int = 1, window: int = None,
                    wait_seconds: float = 4) -> dict:
    """Click (clicks=2 for double-click) a JTable cell. Returns new pop-ups."""
    since = _last_seq()
    if not path:
        f = _call("/find", cls="JTable", window=window)
        if not f.get("ok"):
            return f
        path = f["component"]["path"]
    r = _call("/table_click", path=path, row=row, col=col, clicks=clicks)
    if not r.get("ok"):
        return r
    events = _new_events(since, wait_seconds)
    return {"ok": True, "path": path, "popups": _popups(events), "events": events}


@mcp.tool()
def ocm_events(since: int = 0) -> dict:
    """Window/dialog events (pop-ups with title, message_type and text) after sequence `since`."""
    return _call("/events", since=since)


SHOTS_DIR = os.environ.get("OCM_SHOT_DIR") or os.path.join(ROOT, "artifacts", "shots", "ocm")


@mcp.tool()
def ocm_screenshot(window: int = None, name: str = None, mark_labels: list = None, mark_texts: list = None,
                   mark_paths: list = None) -> dict:
    """Screenshot of an OCM window (default: focused), saved under artifacts/screenshots.
    To produce a *_marked* image for TFS, pass what to frame in red:
    mark_labels = field labels (frames label + its input, e.g. ["Last name", "Name"]),
    mark_texts = exact texts of buttons/labels/messages, mark_paths = component paths.
    Plain and marked versions are both saved when something is marked."""
    win = window or 0
    paths = list(mark_paths or [])
    if mark_labels or mark_texts:
        comps = _components(win)
        pr = _pair(comps)
        for lab in mark_labels or []:
            want = _clean(lab).rstrip(":").strip().lower()
            for lb in pr["labels"]:
                if _clean(lb["text"]).rstrip(":").strip().lower() == want:
                    paths.append(lb["path"])
                    paths.extend(c["path"] for c in pr["owner"].get(lb["path"], []))
                    break
        for t in mark_texts or []:
            want = _clean(t).lower()
            hit = next((c for c in comps if _clean(c.get("text")).lower() == want
                        or (want and want in _clean(c.get("text")).lower() and _cls(c) == "JLabel")), None)
            if hit:
                paths.append(hit["path"])
    base = re.sub(r"[^A-Za-z0-9_.-]", "_", name or time.strftime("ocm_%Y%m%d_%H%M%S"))[:70]
    plain = _call("/screenshot", timeout=30, window=window, name=base)
    if not plain.get("ok"):
        return plain
    out = {"ok": True}
    os.makedirs(SHOTS_DIR, exist_ok=True)
    import shutil
    dst = os.path.join(SHOTS_DIR, os.path.basename(plain["file"]))
    shutil.copyfile(plain["file"], dst)
    out["file"] = dst
    if paths:
        marked = _call("/screenshot", timeout=30, window=window, name=base + "_marked", mark=",".join(paths))
        if marked.get("ok"):
            mdst = os.path.join(SHOTS_DIR, os.path.basename(marked["file"]))
            shutil.copyfile(marked["file"], mdst)
            out["marked_file"] = mdst
            out["marked_components"] = len(paths)
    elif mark_labels or mark_texts:
        out["warning"] = "nothing found to mark"
    return out


# ---------------------------------------------------------------- server call trace
@mcp.tool()
def ocm_trace(since: int = 0, command: str = None, only_errors: bool = False, limit: int = 30) -> dict:
    """OCM client->server calls (Java-serialized requests to the CAServerSide servlet): time, endpoint,
    HTTP status, duration, command (e.g. SeachCustomerByGSMNum, GetCustomerContact), arguments,
    response summary. Passwords and the session key are masked. Use for 'Supporting Logs/Trace'.
    Tracing is installed automatically; pass since=<last_seq> to get only new calls."""
    inst = _call("/trace_install")
    r = _call("/trace", since=since)
    if not r.get("ok"):
        return r
    calls = r.get("calls", [])
    if command:
        calls = [c for c in calls if (c.get("command") or "").lower() == command.lower()]
    if only_errors:
        calls = [c for c in calls if c.get("error") or c.get("server_error") or (c.get("http_status") or 200) >= 400]
    return {"ok": True, "last_seq": r.get("last_seq"), "installed": inst.get("installed"),
            "count": len(calls), "calls": calls[-limit:]}


def _trace_seq() -> int:
    _call("/trace_install")
    return int(_call("/trace", since=10 ** 12).get("last_seq", 0) or 0)


def _trace_since(seq: int) -> list:
    calls = _call("/trace", since=seq).get("calls", []) or []
    return [{k: c.get(k) for k in ("command", "args", "ms", "http_status", "server_error", "error") if c.get(k) is not None}
            for c in calls]


if __name__ == "__main__":
    mcp.run()
