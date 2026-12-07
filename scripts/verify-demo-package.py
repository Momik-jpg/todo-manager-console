"""Check the same framework-dependent preview on Windows and Linux."""

import argparse
import hashlib
import json
import os
import subprocess
import tempfile
from pathlib import Path


REQUIRED = {"TodoManagerConsole.dll", "TodoManagerConsole.deps.json", "TodoManagerConsole.runtimeconfig.json", "README.md"}
MANIFEST = "SHA256SUMS.txt"


def digests(folder):
    items = sorted(p for p in folder.iterdir() if p.name != MANIFEST)
    if any(not p.is_file() or p.is_symlink() for p in items):
        raise ValueError("The demo package must contain only regular files.")
    if not REQUIRED <= {p.name for p in items}:
        raise ValueError("The demo package is missing a runtime or documentation file.")
    return "".join(f"{hashlib.sha256(p.read_bytes()).hexdigest()}  {p.name}\n" for p in items)


def run_app(folder, cwd, inputs, *args):
    result = subprocess.run(
        ["dotnet", str(folder / "TodoManagerConsole.dll"), *args],
        input=inputs,
        text=True,
        encoding="utf-8",
        capture_output=True,
        check=True,
        timeout=25,
        cwd=cwd,
        env={**os.environ, "DOTNET_CLI_TELEMETRY_OPTOUT": "1"},
    )
    if result.stderr:
        raise RuntimeError(f"Unexpected application error: {result.stderr}")
    return result.stdout


def smoke(folder):
    if (folder / MANIFEST).read_text(encoding="ascii") != digests(folder):
        raise ValueError("The preview package failed its checksum check.")

    with tempfile.TemporaryDirectory(prefix="todo-ci-") as temp:
        isolated = Path(temp)
        title = "CI-Vorschau Zürich 🧭"
        description = "Synthetische Prüfung · résumé · 雪"
        create = f"3\n{title}\n{description}\n\n7\n"
        demo = run_app(folder, isolated, "2\nMathe B24\n\n" + create, "--demo")
        if "Mathematik üben" not in demo or "ToDo wurde erstellt." not in demo:
            raise RuntimeError("The demo did not search and create synthetic tasks.")
        fresh = run_app(folder, isolated, "1\n\n7\n", "--demo")
        if title in fresh or list(isolated.iterdir()):
            raise RuntimeError("The demo created persistent output.")

        storage = isolated / "Prüfungen früh" / "tâches.json"
        location = run_app(folder, isolated, "", "--storage", str(storage), "--show-storage").strip()
        if not location or Path(location).resolve() != storage.resolve() or list(isolated.iterdir()):
            raise RuntimeError("Showing the Unicode storage path must not create any files or folders.")

        out = run_app(folder, isolated, create, "--storage", str(storage))
        if "ToDo wurde erstellt." not in out:
            raise RuntimeError("The preview failed to save its synthetic task.")
        payload = json.loads(storage.read_text(encoding="utf-8"))
        if len(payload) != 1 or (payload[0]["Title"], payload[0]["Description"]) != (title, description):
            raise RuntimeError("The preview wrote an unexpected task file.")
        reopened = run_app(folder, isolated, "1\n\n7\n", "--storage", str(storage))
        if title not in reopened or description not in reopened:
            raise RuntimeError("The synthetic Unicode task was not restored after reopening.")

    print("Preview digest matches; demo discards edits, path lookup writes nothing, and Unicode storage survives reopening.")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("action", choices=["stamp", "smoke"])
    parser.add_argument("folder", type=Path)
    args = parser.parse_args()
    folder = args.folder.resolve()
    if args.action == "stamp":
        (folder / MANIFEST).write_text(digests(folder), encoding="ascii", newline="\n")
    else:
        smoke(folder)


if __name__ == "__main__":
    main()
