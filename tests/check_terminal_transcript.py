"""Verify script output remains visible when stdout is an actual Linux terminal."""

import errno
import os
import pty
import select
import subprocess
import sys
import time


def capture_terminal(command: list[str], *, scripted: bool) -> str:
    master, slave = pty.openpty()
    try:
        with subprocess.Popen(
            [*command, "--demo"],
            stdin=subprocess.PIPE if scripted else slave,
            stdout=slave,
            stderr=slave,
            env={**os.environ, "TERM": "xterm"},
        ) as process:
            os.close(slave)
            slave = -1
            # List the demo tasks, acknowledge the list, then exit.
            scenario = b"1\n\n7\n"
            if process.stdin is not None:
                process.stdin.write(scenario)
                process.stdin.close()
            else:
                os.write(master, scenario)

            chunks = []
            deadline = time.monotonic() + 10
            try:
                while True:
                    ready, _, _ = select.select([master], [], [], max(0, deadline - time.monotonic()))
                    if not ready:
                        raise TimeoutError("ToDo Manager did not finish the terminal scenario")
                    try:
                        chunk = os.read(master, 4096)
                    except OSError as error:
                        if error.errno != errno.EIO:
                            raise
                        break  # Linux signals that the slave side closed.
                    if not chunk:
                        break
                    chunks.append(chunk)
                if process.wait(timeout=1) != 0:
                    raise RuntimeError(b"".join(chunks).decode("utf-8", errors="replace"))
            finally:
                if process.poll() is None:
                    process.kill()
            return b"".join(chunks).decode("utf-8")
    finally:
        if slave >= 0:
            os.close(slave)
        os.close(master)


def main() -> None:
    command = sys.argv[1:]
    if not command:
        raise SystemExit("usage: check_terminal_transcript.py dotnet path/to/TodoManagerConsole.dll")
    scripted = capture_terminal(command, scripted=True)
    interactive = capture_terminal(command, scripted=False)
    for output in (scripted, interactive):
        assert "ToDos:" in output, repr(output)
        assert "Programm beendet." in output, repr(output)

    # xterm's erase-display sequence: harmless in an interactive menu, but
    # it hides the result when the next menu is driven by a script.
    clear_display = "\x1b[2J"
    assert clear_display in interactive, "interactive console no longer clears the menu"
    assert clear_display not in scripted, "scripted input erased the task list from the terminal"
    print("Scripted results remain visible; interactive menu still clears.")


if __name__ == "__main__":
    main()
