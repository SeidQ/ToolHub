"""Outlook MCP server: send e-mail from the user's own mailbox.

Why classic Outlook COM: the Graph token of the Teams session has no Mail.Send scope, and
the new Outlook (olk.exe) has no automation API. Classic Outlook (OUTLOOK.EXE, profile
"Outlook") is installed and drives the same Exchange mailbox, so sent mail also appears in
the new Outlook "Sent Items". Calendar operations live in the teams MCP server (Graph).

send_email defaults to dry_run=True: it returns a preview and sends nothing.
The COM call runs in a child process with a timeout, so a hanging Outlook (open dialog,
login prompt) cannot block the server (same approach as defect_monitor.send_outlook).
"""
import json
import os
import re
import subprocess
import sys
import tempfile

from mcp.server.fastmcp import FastMCP

TIMEOUT = int(os.environ.get("OUTLOOK_TIMEOUT", "90"))
EMAIL_RE = re.compile(r"^[^@\s;,]+@[^@\s;,]+\.[^@\s;,]+$")

mcp = FastMCP(
    "outlook",
    instructions=(
        "Send e-mail from the user's Outlook mailbox. send_email is dry_run=True by default: "
        "show the preview to the user, then call again with dry_run=False only after they confirm. "
        "Answer in the user's language."
    ),
)

_CHILD = r'''
import json, sys
def mark(s): sys.stderr.write("STEP " + s + "\n"); sys.stderr.flush()
mark("start")
import win32com.client
mark("imported")
d = json.load(open(sys.argv[1], encoding="utf-8"))
app = win32com.client.Dispatch("Outlook.Application")
mark("dispatched")
if d["action"] == "status":
    ns = app.GetNamespace("MAPI")
    print(json.dumps({"version": app.Version, "accounts": [a.SmtpAddress for a in ns.Accounts]}))
    sys.exit(0)
m = app.CreateItem(0)
m.To = d["to"]
if d.get("cc"): m.CC = d["cc"]
if d.get("bcc"): m.BCC = d["bcc"]
m.Subject = d["subject"]
if d["is_html"]: m.HTMLBody = d["body"]
else: m.Body = d["body"]
for p in d.get("attachments", []): m.Attachments.Add(p)
if d["action"] == "draft":
    m.Save(); print(json.dumps({"saved_as_draft": True}))
else:
    m.Send(); print(json.dumps({"sent": True}))
'''


LOG = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "artifacts", "outlook_mcp.log")


def _log(entry: dict):
    try:
        import datetime
        os.makedirs(os.path.dirname(LOG), exist_ok=True)
        with open(LOG, "a", encoding="utf-8") as fh:
            fh.write(json.dumps({"time": datetime.datetime.now().isoformat(timespec="seconds"), **entry},
                                ensure_ascii=False) + "\n")
    except OSError:
        pass


def _split(value):
    if not value:
        return []
    items = value if isinstance(value, list) else re.split(r"[;,]", value)
    return [x.strip() for x in items if x and x.strip()]


def _run(payload: dict) -> dict:
    fd, path = tempfile.mkstemp(suffix=".json", prefix="outlook_mcp_")
    try:
        with os.fdopen(fd, "w", encoding="utf-8") as fh:
            json.dump(payload, fh, ensure_ascii=False)
        # stdin=DEVNULL: the child must not inherit the MCP stdio pipe (otherwise it can hang
        # when started from inside the MCP server). CREATE_NO_WINDOW: no console flash.
        r = subprocess.run([sys.executable, "-c", _CHILD, path], capture_output=True, text=True,
                           timeout=TIMEOUT, encoding="utf-8", errors="replace",
                           stdin=subprocess.DEVNULL,
                           creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
    except subprocess.TimeoutExpired as e:
        partial = e.stderr or ""
        if isinstance(partial, bytes):
            partial = partial.decode("utf-8", "replace")
        steps = [ln[5:] for ln in partial.splitlines() if ln.startswith("STEP ")]
        _log({"event": "timeout", "action": payload.get("action"), "steps": steps,
              "stderr_tail": partial[-500:], "env_has": {k: bool(os.environ.get(k)) for k in
                                                         ("USERPROFILE", "APPDATA", "TEMP", "SYSTEMROOT")}})
        raise RuntimeError(f"Outlook did not answer in {TIMEOUT}s (last step: {steps[-1] if steps else 'none'}). "
                           "Nothing may have been sent; check classic Outlook. Details: artifacts/outlook_mcp.log")
    finally:
        try:
            os.remove(path)
        except OSError:
            pass
    if r.returncode != 0:
        raise RuntimeError("Outlook error: " + (r.stderr.strip().splitlines() or ["unknown"])[-1][:400])
    return json.loads(r.stdout.strip() or "{}")


@mcp.tool()
def outlook_status() -> dict:
    """Check that classic Outlook can be driven (version and mailbox accounts). Read-only."""
    return _run({"action": "status"})


@mcp.tool()
def send_email(to: str, subject: str, body: str, cc: str = "", bcc: str = "",
               is_html: bool = False, attachments: list[str] | None = None,
               save_as_draft: bool = False, dry_run: bool = True) -> dict:
    """Send an e-mail from the user's mailbox (classic Outlook).

    to / cc / bcc: e-mail addresses separated by ';' or ','.
    body: plain text, or HTML when is_html=True.
    attachments: absolute file paths.
    save_as_draft=True: put it in Drafts instead of sending.
    dry_run=True (default): only return a preview, nothing is sent.
    """
    to_l, cc_l, bcc_l = _split(to), _split(cc), _split(bcc)
    bad = [a for a in to_l + cc_l + bcc_l if not EMAIL_RE.match(a)]
    if not to_l:
        raise ValueError("'to' is empty")
    if bad:
        raise ValueError(f"Invalid e-mail address(es): {bad}")
    if not subject.strip():
        raise ValueError("subject is empty")
    files = [os.path.abspath(p) for p in (attachments or [])]
    missing = [p for p in files if not os.path.isfile(p)]
    if missing:
        raise ValueError(f"Attachment not found: {missing}")
    payload = {"to": "; ".join(to_l), "cc": "; ".join(cc_l), "bcc": "; ".join(bcc_l),
               "subject": subject, "body": body, "is_html": is_html, "attachments": files,
               "action": "draft" if save_as_draft else "send"}
    if dry_run:
        preview = dict(payload, body=body if len(body) <= 4000 else body[:4000] + " ...[truncated]")
        return {"dry_run": True, "would": payload["action"], "preview": preview,
                "note": "Nothing was sent. Show this to the user; call again with dry_run=False to send."}
    result = _run(payload)
    return {**result, "to": payload["to"], "cc": payload["cc"], "subject": subject}


if __name__ == "__main__":
    mcp.run()
