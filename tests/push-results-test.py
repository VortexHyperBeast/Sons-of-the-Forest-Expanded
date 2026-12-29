"""Tests tools/push-results.py against a made-up repository in a temporary folder."""
import subprocess
import sys
import tempfile
import zipfile
from pathlib import Path

SCRIPT = Path(__file__).resolve().parent.parent / "tools" / "push-results.py"
MARK = "Searched for private details before writing: nothing found."
failed = 0


def overview(run, clock="22:00"):
    return f"# Round of test-run{run}, commit abc\n- Core 1, 2026-01-01 {clock}:00 to 2026-01-01 23:00:00\n{MARK}\n"


def check(what, expect, archive, *more):
    global failed
    result = subprocess.run([sys.executable, str(SCRIPT), str(archive), "--remote", str(remote), *more], capture_output=True, text=True)
    said = (result.stdout + result.stderr).strip()
    good = expect in said and (result.returncode == 0) == expect.startswith("PASS")
    failed += not good
    print("ok  " if good else "BAD ", what, "->", said)


def make(name, files):
    path = root / name
    with zipfile.ZipFile(path, "w") as z:
        for file, text in files.items():
            z.writestr(file, text)
    return path


def git(*args):
    return subprocess.run(["git", "-C", str(remote), *args], capture_output=True, text=True).stdout


with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as temp:
    root = Path(temp)
    remote = root / "remote.git"
    subprocess.run(["git", "init", "-q", "--bare", str(remote)], check=True)
    import os
    os.environ.update(GIT_AUTHOR_NAME="t", GIT_AUTHOR_EMAIL="t@t", GIT_COMMITTER_NAME="t", GIT_COMMITTER_EMAIL="t@t")

    good = {"results/overview.md": overview(1), "results/a-solo.md": "fine 1", "results/b-solo.md": "fine", "console.log": "76561190000000001"}
    leaks = {
        "Steam ID": "id 76561190000000001", "Steam ID ": "12345678901234567", "user folder": r"C:\Users\somebody\x", "address": "from 10.0.0.12",
        "mail address": "a@b.com", "PC name": "DESKTOP-ABC1234", "PC name ": "on ABC-DEFG-1", "token": "ghp_abcdefgh",
    }
    for what, text in leaks.items():
        check(what, f"FAIL private details: {what.strip()} in a-solo.md line 2", make("leak.zip", {**good, "results/a-solo.md": f"x\n{text}"}))
    (root / "names.txt").write_text("Somebody\nBo\n")
    check("a name", "FAIL private details: private name 1", make("leak.zip", {**good, "results/a-solo.md": "xsomebodyx"}), "--names", str(root / "names.txt"))
    check("a short name", "FAIL private details: private name 2", make("leak.zip", {**good, "results/a-solo.md": "to bo."}), "--names", str(root / "names.txt"))
    check("another file", "FAIL results/ holds", make("leak.zip", {**good, "results/x.save": "x"}))
    check("a path out of the folder", "FAIL results/ holds", make("leak.zip", {**good, "results/../x.md": "x"}))
    check("no results", "FAIL no results", make("leak.zip", {"console.log": "x"}))
    check("not searched on the PC", "FAIL the overview", make("leak.zip", {"results/overview.md": "# x"}))
    if git("branch", "--list"):
        failed += 1
        print("BAD  something was uploaded although it had to be refused")

    check("only look", "PASS 3 files are clean", make("1.zip", good), "--dry", "--names", str(root / "names.txt"))
    check("first upload", "PASS test-run1-2026-01-01-2200 is on", root / "1.zip")
    check("again", "PASS test-run1-2026-01-01-2200 was there already", root / "1.zip")
    check("a short round", "PASS test-run2-2026-01-01-2230 is on", make("2.zip", {"results/overview.md": overview(2, "22:30"), "results/a-solo.md": "fine 2"}))
    # The part that was not in the short round keeps its last result.
    files = git("ls-tree", "-r", "--name-only", "test-results").split()
    if len(files) != 9 or git("show", "test-results:latest/a-solo.md") != "fine 2" or git("show", "test-results:latest/b-solo.md") != "fine":
        failed += 1
        print("BAD  the branch holds", files)
    if "[skip ci]" not in git("log", "-1", "--format=%s", "test-results") or git("log", "--format=%h", "test-results").count("\n") != 2:
        failed += 1
        print("BAD  the commits are not as they should be")
print(f"{failed} failed" if failed else "all passed")
sys.exit(bool(failed))
