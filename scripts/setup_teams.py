"""Install the pinned msteams-mcp into vendor/msteams-mcp/node_modules and apply local patches.

Idempotent and fast when nothing changed, so run.bat calls it before every start of the teams server.
- Node.js: a system Node.js 20+ (with npm) is used when present. Otherwise a PORTABLE Node.js (zip from
  nodejs.org, pinned version, SHA-256 verified) is unpacked into vendor/node/ - no installer, no admin
  rights. run.bat prefers vendor/node/node.exe whenever that folder exists.
- npm ci runs only if node_modules is missing or package-lock.json changed since the last install.
- Files from vendor/msteams-mcp/patches/ are copied over node_modules/msteams-mcp/ when they differ.
- Safe to run several times at once (Kiro starts the server in the background while a user may run this
  by hand): a lock directory serialises the work, the later process waits and then finds everything ready.
Exit code 0 = ready, 1 = Node.js/npm unavailable or install failed (details printed).
"""
import filecmp
import glob
import hashlib
import os
import shutil
import subprocess
import sys
import tempfile
import time
import urllib.request
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
VENDOR = os.path.join(ROOT, "vendor", "msteams-mcp")
PKG = os.path.join(VENDOR, "node_modules", "msteams-mcp")
PATCHES = os.path.join(VENDOR, "patches")
LOCK = os.path.join(VENDOR, ".teams-setup.lock")                       # lock DIRECTORY (mkdir is atomic)
LOCK_STALE_S = int(os.environ.get("TEAMS_SETUP_LOCK_STALE_S", "900"))   # a crashed run frees the lock after 15 min
LOCK_WAIT_S = int(os.environ.get("TEAMS_SETUP_LOCK_WAIT_S", "900"))
STAMP = os.path.join(VENDOR, "node_modules", ".lock.sha256")            # sha256 of package-lock.json at install time
LOCK_JSON = os.path.join(VENDOR, "package-lock.json")

MIN_NODE_MAJOR = 20
NODE_VERSION = os.environ.get("TEAMS_NODE_VERSION", "v26.14.0")
# SHA-256 of node-<version>-win-x64.zip from https://nodejs.org/dist/<version>/SHASUMS256.txt.
# Other versions (TEAMS_NODE_VERSION) are checked against the SHASUMS256.txt downloaded from nodejs.org.
NODE_SHA256 = {"v26.14.0": "3a86e25cddbf8d669289f91130c59ba6b0d4a0f4726a5a1d85f26ea50806920c"}
NODE_DIR = os.path.join(ROOT, "vendor", "node")
TMP_PARENT = os.path.join(ROOT, "vendor")  # temp dirs are short (_nzXXXXXXXX): the zip has deep paths (MAX_PATH)


def _sha(path):
    with open(path, "rb") as fh:
        return hashlib.sha256(fh.read()).hexdigest()


# ----------------------------------------------------------------------------- lock
def _acquire_lock():
    os.makedirs(os.path.dirname(LOCK), exist_ok=True)
    deadline = time.time() + LOCK_WAIT_S
    announced = False
    while True:
        try:
            os.mkdir(LOCK)
            with open(os.path.join(LOCK, "pid"), "w", encoding="ascii") as fh:
                fh.write(str(os.getpid()))
            return True
        except (FileExistsError, PermissionError):
            try:
                age = time.time() - os.path.getmtime(LOCK)
            except OSError:
                continue   # released between mkdir and getmtime: try again
            if age > LOCK_STALE_S:
                print("Removing a stale setup lock ...")
                shutil.rmtree(LOCK, ignore_errors=True)
                continue
            if time.time() > deadline:
                print("ERROR: another teams setup is still running; gave up waiting.")
                return False
            if not announced:
                print("Another teams setup is running, waiting for it ...")
                announced = True
            time.sleep(2)


def _release_lock():
    shutil.rmtree(LOCK, ignore_errors=True)


# ----------------------------------------------------------------------------- node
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
    for old in glob.glob(os.path.join(TMP_PARENT, "_nz*")):   # leftovers of crashed runs (we hold the lock)
        shutil.rmtree(old, ignore_errors=True)
    tmp = None
    try:
        expected = NODE_SHA256.get(ver)
        if not expected:
            sums = urllib.request.urlopen(base + "SHASUMS256.txt", timeout=60).read().decode()
            expected = next((ln.split()[0] for ln in sums.splitlines() if ln.endswith(name + ".zip")), None)
        if not expected:
            raise RuntimeError(f"no checksum published for {ver}")
        tmp = tempfile.mkdtemp(prefix="_nz", dir=TMP_PARENT)
        zpath = os.path.join(tmp, "node.zip")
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
            zf.extractall(tmp)
        shutil.rmtree(NODE_DIR, ignore_errors=True)
        shutil.move(os.path.join(tmp, name), NODE_DIR)
        return True
    except Exception as exc:  # noqa: BLE001
        print(f"ERROR: portable Node.js download failed: {exc}\n"
              f"Check access to nodejs.org, or install Node.js 20+ from https://nodejs.org (LTS).")
        return False
    finally:
        if tmp:
            shutil.rmtree(tmp, ignore_errors=True)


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


# ----------------------------------------------------------------------------- package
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
        fh.write(_sha(LOCK_JSON))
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


def _setup():
    env = _ensure_node()
    if env is None:
        return 1
    stamp = open(STAMP, encoding="ascii").read().strip() if os.path.exists(STAMP) else ""
    if not os.path.exists(os.path.join(PKG, "dist", "index.js")) or stamp != _sha(LOCK_JSON):
        if not _install(env):
            return 1
    n = _apply_patches()
    print(f"teams MCP ready ({n} patched file(s) updated).")
    return 0


def main():
    # Fast path without the lock: everything already in place (the common case on every start).
    try:
        node_ok = _portable_ok() if os.path.exists(NODE_DIR) else _system_node_ok()   # same rule as run.bat
        if node_ok \
                and os.path.exists(os.path.join(PKG, "dist", "index.js")) \
                and os.path.exists(STAMP) and open(STAMP, encoding="ascii").read().strip() == _sha(LOCK_JSON) \
                and not os.path.exists(LOCK):
            n = _apply_patches()
            print(f"teams MCP ready ({n} patched file(s) updated).")
            return 0
    except Exception:  # noqa: BLE001
        pass
    if not _acquire_lock():
        return 1
    try:
        return _setup()
    finally:
        _release_lock()


if __name__ == "__main__":
    sys.exit(main())
