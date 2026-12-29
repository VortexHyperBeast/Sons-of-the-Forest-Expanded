#!/usr/bin/env python3
"""Puts the short result files of a round on GitHub, on the branch test-results, which starts no build.

  python3 tools/push-results.py round.zip [--names names.txt] [--note "text for the commit message"] [--dry]

round.zip is the one console.ps1 makes. Only its results/*.md are used; logs, pictures and anything else stay where they are.
The repository is public, so every file is searched again first. One find and nothing is uploaded.
On the branch: latest/ has the newest result of every part, runs/<build>-<time>/ every round.
"""
import argparse
import re
import subprocess
import sys
import tempfile
import zipfile
from pathlib import Path

BRANCH = "test-results"
MARK = "Searched for private details before writing: nothing found."
NAME = re.compile(r"[a-z0-9][a-z0-9-]*\.md")
CHECKS = {
    "Steam ID": r"7656119|(?<!\d)\d{17}(?!\d)|STEAM_\d|\[U:\d",
    "user folder": r"[\\/](Users|home|Documents and Settings)[\\/]+(?!<user>)",
    "mail address": r"[^\s@]@[\w-]+\.\w",
    "address": r"\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3}|([0-9a-f]{1,4}:){5}|([0-9a-f]{2}-){5}[0-9a-f]{2}|\bfe80:",
    "PC name": r"\b(DESKTOP|LAPTOP)-\w|(?-i:\b[A-Z]{2,}-[A-Z]{2,}-\d+\b)",
    "token": r"gh[pousr]_\w|github_pat_|\beyJ[\w-]{10}|bearer\s+\w{8}|password\s*[=:]",
}


def stop(text):
    sys.exit(f"FAIL {text}. Nothing was uploaded")


def read_results(archive):
    files = {}
    with zipfile.ZipFile(archive) as z:
        for info in z.infolist():
            path = info.filename.replace("\\", "/")
            if info.is_dir() or not path.startswith("results/"):
                continue
            name = path[len("results/"):]
            if not NAME.fullmatch(name):
                stop("results/ holds a file that does not belong there")
            if info.file_size > 200_000:
                stop(f"{name} is too big for a short result")
            try:
                files[name] = z.read(info).decode("utf-8")
            except UnicodeDecodeError:
                stop(f"{name} is not plain text")
    if "overview.md" not in files:
        stop("no results in this zip. On the test PC: console.ps1 results")
    if MARK not in files["overview.md"]:
        stop("the overview does not say that the test PC searched it for private details")
    return files


def find_private(files, names):
    """What kind and where, never the thing itself."""
    checks = dict(CHECKS)
    for i, name in enumerate(names, 1):
        plain = re.escape(name)
        checks[f"private name {i}"] = plain if len(name) >= 5 else rf"(?<![A-Za-z0-9]){plain}(?![A-Za-z0-9])"
    found = []
    for file, text in files.items():
        for number, line in enumerate([file, *text.split("\n")]):
            for what, pattern in checks.items():
                if re.search(pattern, line, re.IGNORECASE):
                    found.append(f"{what} in {file} line {number}")
    return found


def run_name(overview):
    build = re.search(r"^# Round of (test-run\d+)?", overview, re.M)
    time = re.search(r"(\d{4}-\d\d-\d\d) (\d\d):(\d\d):\d\d to ", overview)
    if not time:
        stop("the overview does not say when the round was")
    return f"{build and build[1] or 'unknown'}-{time[1]}-{time[2]}{time[3]}"


def git(folder, *args, check=True):
    result = subprocess.run(["git", "-C", str(folder), *args], capture_output=True, text=True)
    if check and result.returncode:
        stop(f"git {args[0]}: {result.stderr.strip()}")
    return result


def write_index(folder):
    runs = sorted((p.name for p in (folder / "runs").iterdir()), key=lambda n: n[-15:], reverse=True)
    lines = ["# Test results", "", "Written by the test script, no code here. `latest/` has the newest result of every part, "
             "each file says from which build.", "", "- [Newest round](latest/overview.md)", "", "## All rounds", ""]
    (folder / "README.md").write_text("\n".join(lines + [f"- [{r}](runs/{r}/overview.md)" for r in runs]) + "\n", encoding="utf-8")


def upload(files, name, remote, note, identity):
    for attempt in range(3):
        with tempfile.TemporaryDirectory() as temp:
            folder = Path(temp)
            git(folder, "init", "-q")
            for key, value in identity.items():
                git(folder, "config", key, value)
            git(folder, "remote", "add", "origin", remote)
            known = git(folder, "ls-remote", "--heads", "origin", BRANCH).stdout.strip()
            if known:
                git(folder, "fetch", "-q", "--depth", "1", "origin", BRANCH)
                git(folder, "checkout", "-q", "-b", BRANCH, "FETCH_HEAD")
            else:
                git(folder, "checkout", "-q", "--orphan", BRANCH)
            for target in folder / "runs" / name, folder / "latest":
                target.mkdir(parents=True, exist_ok=True)
                for file, text in files.items():
                    (target / file).write_text(text, encoding="utf-8", newline="\n")
            write_index(folder)
            git(folder, "add", "-A")
            if not git(folder, "status", "--porcelain").stdout:
                return None
            git(folder, "commit", "-q", "-m", f"Results of {name} [skip ci]" + (f"\n\n{note}" if note else ""))
            pushed = git(folder, "push", "-q", "origin", f"HEAD:refs/heads/{BRANCH}", check=False)
            if not pushed.returncode:
                return git(folder, "rev-parse", "HEAD").stdout.strip()
    # Only after somebody else was faster three times, or without the right to push.
    stop(f"git push: {pushed.stderr.strip()}")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("zip")
    parser.add_argument("--names", help="a file outside the repository with names that must not appear, one per line")
    parser.add_argument("--note", default="")
    parser.add_argument("--dry", action="store_true", help="only search, upload nothing")
    parser.add_argument("--remote", help="for the test of this script")
    args = parser.parse_args()
    names = [n.strip() for n in Path(args.names).read_text(encoding="utf-8-sig").splitlines() if n.strip()] if args.names else []
    files = read_results(args.zip)
    found = find_private(files, names)
    if found:
        stop("private details: " + "; ".join(found[:10]))
    name = run_name(files["overview.md"])
    if args.dry:
        print(f"PASS {len(files)} files are clean, {name}. Nothing was uploaded")
        return
    here = Path(__file__).resolve().parent
    remote = args.remote or git(here, "remote", "get-url", "origin").stdout.strip()
    identity = {k: v for k in ("user.name", "user.email") if (v := git(here, "config", k, check=False).stdout.strip())}
    commit = upload(files, name, remote, args.note, identity)
    print(f"PASS {name} is on the branch {BRANCH}, {len(files)} files, commit {commit[:7]}" if commit else f"PASS {name} was there already, nothing changed")


if __name__ == "__main__":
    main()
