"""Install the pinned msteams-mcp into vendor/msteams-mcp/node_modules and apply local patches.

Idempotent and fast when nothing changed, so run.bat calls it before every start of the teams server.
- npm ci runs only if node_modules is missing or package-lock.json changed since the last install.
- Files from vendor/msteams-mcp/patches/ are copied over node_modules/msteams-mcp/ when they differ.
Exit code 0 = ready, 1 = Node.js/npm missing or install failed (details printed).
"""
import filecmp
import hashlib
import os
import shutil
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
VENDOR = os.path.join(ROOT, "vendor", "msteams-mcp")
PKG = os.path.join(VENDOR, "node_modules", "msteams-mcp")
PATCHES = os.path.join(VENDOR, "patches")
LOCK = os.path.join(VENDOR, "package-lock.json")
STAMP = os.path.join(VENDOR, "node_modules", ".lock.sha256")


def _sha(path):
    with open(path, "rb") as fh:
        return hashlib.sha256(fh.read()).hexdigest()


def _install():
    npm = shutil.which("npm.cmd") or shutil.which("npm")
    if not shutil.which("node") or not npm:
        print("ERROR: Node.js 20+ not found on PATH. Install it from https://nodejs.org (LTS).")
        return False
    print("Installing msteams-mcp (npm ci) ...")
    r = subprocess.run([npm, "ci", "--no-audit", "--no-fund", "--loglevel=error"], cwd=VENDOR,
                       stdin=subprocess.DEVNULL, capture_output=True, text=True)
    if r.returncode != 0:
        print("ERROR: npm ci failed:\n" + (r.stdout + r.stderr)[-1500:])
        return False
    with open(STAMP, "w", encoding="ascii") as fh:
        fh.write(_sha(LOCK))
    return True


def _apply_patches():
    changed = 0
    for base, _dirs, files in os.walk(PATCHES):
        for name in files:
            src = os.path.join(base, name)
            dst = os.path.join(PKG, os.path.relpath(src, PATCHES))
            if os.path.exists(dst) and filecmp.cmp(src, dst, shallow=False):
                continue
            os.makedirs(os.path.dirname(dst), exist_ok=True)
            shutil.copy2(src, dst)
            changed += 1
    return changed


def main():
    stamp = open(STAMP, encoding="ascii").read().strip() if os.path.exists(STAMP) else ""
    if not os.path.exists(os.path.join(PKG, "dist", "index.js")) or stamp != _sha(LOCK):
        if not _install():
            return 1
    n = _apply_patches()
    print(f"teams MCP ready ({n} patched file(s) updated).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
