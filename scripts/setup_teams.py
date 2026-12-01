"""Install the pinned msteams-mcp into vendor/msteams-mcp/node_modules and apply local patches.

Idempotent and fast when nothing changed, so run.bat calls it before every start of the teams server.
- Node.js: a system Node.js 20+ (with npm) is used when present. Otherwise a PORTABLE Node.js (zip from
  nodejs.org, pinned version, SHA-256 verified) is unpacked into vendor/node/ - no installer, no admin
  rights. run.bat prefers vendor/node/node.exe whenever that folder exists.
- npm ci runs only if node_modules is missing or package-lock.json changed since the last install.
- Files from vendor/msteams-mcp/patches/ are copied over node_modules/msteams-mcp/ when they differ.
Exit code 0 = ready, 1 = Node.js/npm unavailable or install failed (details printed).
"""
import filecmp
import hashlib
import os
import shutil
import subprocess
import sys
import urllib.request
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
VENDOR = os.path.join(ROOT, "vendor", "msteams-mcp")
PKG = os.path.join(VENDOR, "node_modules", "msteams-mcp")
PATCHES = os.path.join(VENDOR, "patches")
LOCK = os.path.join(VENDOR, "package-lock.json")
STAMP = os.path.join(VENDOR, "node_modules", ".lock.sha256")

MIN_NODE_MAJOR = 20
NODE_VERSION = os.environ.get("TEAMS_NODE_VERSION", "v26.14.0")
# SHA-256 of node-<version>-win-x64.zip from https://nodejs.org/dist/<version>/SHASUMS256.txt.
# Other versions (TEAMS_NODE_VERSION) are checked against the SHASUMS256.txt downloaded from nodejs.org.
NODE_SHA256 = {"v26.14.0": "3a86e25cddbf8d669289f91130c59ba6b0d4a0f4726a5a1d85f26ea50806920c"}
NODE_DIR = os.path.join(ROOT, "vendor", "node")
NODE_TMP = os.path.join(ROOT, "vendor", "_nz")  # short name: the zip has deep paths (Windows MAX_PATH)


def _sha(path):
    with open(path, "rb") as fh:
        return hashlib.sha256(fh.read()).hexdigest()


def _node_major(exe):
    try:
        r = subprocess.run([exe, "--version"], capture_output=True, text=True, timeout=30,
                           stdin=subprocess.DEVNULL)
        return int(r.stdout.strip().lstrip("v").split(".")[0])
    except Exception:  # noqa: BLE001
        return None


def _system_node_ok():
    node = shutil.which("node")
    npm = shutil.which("npm.cmd") or shutil.which("npm")
    if not node or not npm:
        return False
    major = _node_major(node)
    return major is not None and major >= MIN_NODE_MAJOR


def _portable_ok():
    exe = os.path.join(NODE_DIR, "node.exe")
    if not (os.path.exists(exe) and os.path.exists(os.path.join(NODE_DIR, "npm.cmd"))):
        return False
    major = _node_major(exe)
    return major is not None and major >= MIN_NODE_MAJOR


def _download_portable():
    if sys.platform != "win32":
        print("ERROR: portable Node.js is only automated for Windows. Install Node.js 20+ from https://nodejs.org")
        return False
    ver = NODE_VERSION
    name = f"node-{ver}-win-x64"
    base = f"https://nodejs.org/dist/{ver}/"
    try:
        expected = NODE_SHA256.get(ver)
        if not expected:
            sums = urllib.request.urlopen(base + "SHASUMS256.txt", timeout=60).read().decode()
            expected = next((ln.split()[0] for ln in sums.splitlines() if ln.endswith(name + ".zip")), None)
        if not expected:
            raise RuntimeError(f"no checksum published for {ver}")
        shutil.rmtree(NODE_TMP, ignore_errors=True)
        os.makedirs(NODE_TMP)
        zpath = os.path.join(NODE_TMP, "node.zip")
        print(f"Downloading portable Node.js {ver} (no admin rights needed) ...")
        h = hashlib.sha256()
        with urllib.request.urlopen(base + name + ".zip", timeout=120) as resp, open(zpath, "wb") as out:
            while True:
                chunk = resp.read(1 << 20)
                if not chunk:
                    break
                h.update(chunk)
                out.write(chunk)
        if h.hexdigest() != expected:
            raise RuntimeError("SHA-256 mismatch, the download was discarded")
        with zipfile.ZipFile(zpath) as zf:
            zf.extractall(NODE_TMP)
        shutil.rmtree(NODE_DIR, ignore_errors=True)
        shutil.move(os.path.join(NODE_TMP, name), NODE_DIR)
        return True
    except Exception as exc:  # noqa: BLE001
        print(f"ERROR: portable Node.js download failed: {exc}\n"
              f"Check access to nodejs.org, or install Node.js 20+ from https://nodejs.org (LTS).")
        return False
    finally:
        shutil.rmtree(NODE_TMP, ignore_errors=True)


def _ensure_node():
    """Return the environment for npm/node, or None if no usable Node.js could be provided.

    Rule shared with run.bat: vendor/node is used whenever it exists, so a broken or too old
    portable copy is removed before deciding.
    """
    if os.path.exists(NODE_DIR) and not _portable_ok():
        shutil.rmtree(NODE_DIR, ignore_errors=True)
    if _portable_ok():
        env = dict(os.environ)
        env["PATH"] = NODE_DIR + os.pathsep + env.get("PATH", "")
        return env
    if _system_node_ok():
        return dict(os.environ)
    if _download_portable() and _portable_ok():
        env = dict(os.environ)
        env["PATH"] = NODE_DIR + os.pathsep + env.get("PATH", "")
        return env
    return None


def _install(env):
    npm = shutil.which("npm.cmd", path=env["PATH"]) or shutil.which("npm", path=env["PATH"])
    if not npm:
        print("ERROR: npm not found.")
        return False
    print("Installing msteams-mcp (npm ci) ...")
    r = subprocess.run([npm, "ci", "--no-audit", "--no-fund", "--loglevel=error"], cwd=VENDOR, env=env,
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
    env = _ensure_node()
    if env is None:
        return 1
    stamp = open(STAMP, encoding="ascii").read().strip() if os.path.exists(STAMP) else ""
    if not os.path.exists(os.path.join(PKG, "dist", "index.js")) or stamp != _sha(LOCK):
        if not _install(env):
            return 1
    n = _apply_patches()
    print(f"teams MCP ready ({n} patched file(s) updated).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
