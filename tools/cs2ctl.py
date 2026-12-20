"""cs2ctl - the supported way to drive Cities: Skylines II for P1-H checks.

Why this exists: launching Cities2.exe directly bypasses Steam and the Paradox
launcher and leaves a permanent black-frame process. This CLI only ever launches
through Steam, and only ever stops the game through a close request first.

v4 (P2 stale-proof fix):
  - `launch` rotates bridge.log to bridge.log.prev and records the UTC launch
    time to `.last_launch` next to bridge.log, before handing off to Steam.
  - `await-mod` accepts only an `OnLoad exit` line whose ISO timestamp is >= the
    recorded launch time. No marker -> fail closed (exit 3).
  - `stop` refuses to close or kill any Cities2.exe pid that did not start at or
    after the recorded launch time, unless `--kill-foreign` is given.

Subcommands
  status                  process, steam, mod-log and heartbeat state
  launch                  start via steam://rungameid/949230 (never the exe)
  play                    click Play in the Paradox launcher window
  await-mod [--timeout s] wait for a post-launch OnLoad exit line (fresh proof)
  evidence                print the mod log tail and heartbeat counts
  stop [--force] [--kill-foreign]
                          close the game, escalating only if asked

Exit codes: 0 ok, 2 wrong state, 3 timeout / no launch marker, 4 not found.
"""
import argparse
import json
import os
import re
import subprocess
import sys
import time
from datetime import datetime, timezone

APP_ID = "949230"
STEAM_URL = "steam://rungameid/" + APP_ID
DATA_DIR = os.path.expandvars(r"%LOCALAPPDATA%Low\Colossal Order\Cities Skylines II")
MOD_DIR = os.path.join(DATA_DIR, "Mods", "Cs2StarWarsCivisBridge")
MOD_LOG = os.path.join(MOD_DIR, "bridge.log")
MOD_LOG_PREV = MOD_LOG + ".prev"
LAUNCH_MARKER = os.path.join(MOD_DIR, ".last_launch")

ISO_TS = re.compile(r"^(\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d+)?)Z\s")


def run(cmd):
    try:
        out = subprocess.run(cmd, capture_output=True, text=True, timeout=60)
        return out.returncode, out.stdout + out.stderr
    except Exception as exc:  # noqa: BLE001
        return 1, str(exc)


def game_pids():
    rc, out = run(["tasklist", "/fi", "imagename eq Cities2.exe", "/fo", "csv", "/nh"])
    pids = []
    for line in out.splitlines():
        parts = [p.strip('"') for p in line.split('","')]
        if parts and parts[0].lower().startswith("cities2"):
            try:
                pids.append(int(parts[1]))
            except (IndexError, ValueError):
                pass
    return pids


def steam_running():
    rc, out = run(["tasklist", "/fi", "imagename eq steam.exe", "/fo", "csv", "/nh"])
    return "steam.exe" in out.lower()


def parse_iso_utc(text):
    """Parse 'YYYY-MM-DDTHH:MM:SS[.fff]' (UTC, no suffix) to an aware datetime."""
    for fmt in ("%Y-%m-%dT%H:%M:%S.%f", "%Y-%m-%dT%H:%M:%S"):
        try:
            return datetime.strptime(text, fmt).replace(tzinfo=timezone.utc)
        except ValueError:
            continue
    return None


def read_launch_marker():
    """Return the recorded launch time (aware UTC datetime) or None."""
    if not os.path.exists(LAUNCH_MARKER):
        return None
    with open(LAUNCH_MARKER, "r", encoding="utf-8") as fh:
        return parse_iso_utc(fh.read().strip().rstrip("Z"))


def pid_start_utc(pid):
    """Process start time as an aware UTC datetime, or None if unknown."""
    rc, out = run(["powershell", "-NoProfile", "-Command",
                   "(Get-Process -Id %d).StartTime.ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ss.fff')" % pid])
    if rc != 0:
        return None
    return parse_iso_utc(out.strip())


def counts():
    sim = late = 0
    if os.path.exists(MOD_LOG):
        with open(MOD_LOG, "r", encoding="utf-8", errors="replace") as fh:
            for line in fh:
                if "phase=GameSimulation ticks" in line:
                    sim += 1
                elif "phase=LateUpdate ticks" in line:
                    late += 1
    return sim, late


def cmd_status(args):
    pids = game_pids()
    sim, late = counts()
    marker = read_launch_marker()
    state = {
        "steam": steam_running(),
        "game_pids": pids,
        "launch_marker_utc": marker.strftime("%Y-%m-%dT%H:%M:%S.%f")[:-3] + "Z" if marker else None,
        "mod_log": MOD_LOG,
        "mod_log_present": os.path.exists(MOD_LOG),
        "mod_log_bytes": os.path.getsize(MOD_LOG) if os.path.exists(MOD_LOG) else 0,
        "heartbeat_lateupdate": late,
        "heartbeat_gamesimulation": sim,
    }
    print(json.dumps(state, indent=2))
    return 0


def interactive_session_id():
    """Session id of the interactive explorer.exe (the desktop user's session)."""
    rc, out = run(["powershell", "-NoProfile", "-Command",
                   "(Get-Process explorer -ErrorAction SilentlyContinue | "
                   "Select-Object -First 1).SessionId"])
    if rc != 0:
        return None
    m = re.search(r"\d+", out)
    return int(m.group(0)) if m else None


def launch_in_interactive_session(command, arguments):
    """Run `command arguments` in the interactive user session via a transient
    scheduled task (InteractiveToken). This avoids os.startfile from the agent's
    non-interactive session, which spawns a second Steam client and churns the
    login state. Returns (ok, detail)."""
    sid = interactive_session_id()
    if sid is None:
        return False, "no interactive explorer session"
    name = "cs2ctl_session_launch"
    xml = (
        '<?xml version="1.0" encoding="UTF-16"?>\n'
        '<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">'
        '<RegistrationInfo><Description>cs2ctl interactive session handoff</Description></RegistrationInfo>'
        '<Triggers><TimeTrigger><StartBoundary>2026-01-01T00:00:00</StartBoundary><Enabled>false</Enabled></TimeTrigger></Triggers>'
        '<Principals><Principal id="Author"><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>'
        '<Settings><Enabled>true</Enabled><StartWhenAvailable>true</StartWhenAvailable></Settings>'
        '<Actions><Exec><Command>' + command + '</Command><Arguments>' + arguments + '</Arguments></Exec></Actions>'
        '</Task>\n'
    )
    xmlpath = os.path.join(DATA_DIR, "cs2ctl_session_launch.xml")
    try:
        os.makedirs(DATA_DIR, exist_ok=True)
        with open(xmlpath, "w", encoding="utf-16") as fh:
            fh.write(xml)
        run(["schtasks", "/delete", "/tn", name, "/f"])
        rc, out = run(["schtasks", "/create", "/tn", name, "/xml", xmlpath, "/f"])
        if rc != 0:
            return False, "task create failed: " + out.strip()
        rc, out = run(["schtasks", "/run", "/tn", name])
        if rc != 0:
            return False, "task run failed: " + out.strip()
        return True, "handed to interactive session " + str(sid)
    except Exception as exc:  # noqa: BLE001
        return False, "handoff error: " + str(exc)


def cmd_launch(args):
    if game_pids():
        print("refusing: Cities2.exe already running; stop it first", file=sys.stderr)
        return 2
    if not steam_running():
        print("steam not running; start Steam first", file=sys.stderr)
        return 2
    os.makedirs(MOD_DIR, exist_ok=True)
    # Rotate the previous run's log so nothing from before this launch can be read as proof.
    if os.path.exists(MOD_LOG):
        os.replace(MOD_LOG, MOD_LOG_PREV)
    now = datetime.now(timezone.utc)
    stamp = now.strftime("%Y-%m-%dT%H:%M:%S.%f")[:-3] + "Z"
    with open(LAUNCH_MARKER, "w", encoding="utf-8") as fh:
        fh.write(stamp + "\n")
    # If Steam is already running, hand the URL to the interactive session so
    # the existing signed-in client handles it. os.startfile() from a
    # non-interactive session spawns a second steam.exe and churns the login.
    ok, detail = launch_in_interactive_session(
        os.path.join(os.environ.get("PROGRAMFILES(X86)", r"C:\Program Files (x86)"),
                     "Steam", "steam.exe"),
        "-- " + STEAM_URL)
    if not ok:
        print("interactive handoff failed: " + detail, file=sys.stderr)
        return 2
    print("launch marker " + stamp + "; handed " + STEAM_URL +
          " to existing Steam in interactive session (" + detail + ")")
    return 0


def launcher_window():
    from pywinauto import Application
    try:
        app = Application(backend="uia").connect(path="bootstrapper-v2.exe", timeout=3)
    except Exception:  # noqa: BLE001
        try:
            app = Application(backend="uia").connect(title_re=".*(Paradox|Cities).*", timeout=3)
        except Exception:  # noqa: BLE001
            return None, None
    for win in app.windows():
        try:
            if win.is_visible():
                return app, win
        except Exception:  # noqa: BLE001
            continue
    return app, None


def run_play_in_interactive_session(timeout, prefer):
    """Execute `cs2ctl.py play` in the interactive session and relay its result.

    UIA in the agent's session 0 cannot see session-1 launcher windows. A
    transient InteractiveToken scheduled task runs play where the window lives,
    and we poll a small output file for the result.
    """
    import uuid
    tag = uuid.uuid4().hex[:8]
    out_file = os.path.join(DATA_DIR, "cs2ctl_play_" + tag + ".txt")
    ps = os.path.abspath(sys.executable)
    script = os.path.abspath(__file__)
    prefer_arg = (" --prefer " + prefer) if prefer else ""
    bat = ('@echo off\r\ncd /d "' + os.path.dirname(script) + '"\r\n'
           '"' + ps + '" "' + script + '" play --timeout ' + str(timeout) +
           prefer_arg + ' --session-task > "' + out_file + '" 2>&1\r\n'
           'echo __RC__=%ERRORLEVEL% >> "' + out_file + '"\r\n')
    bat_path = os.path.join(DATA_DIR, "cs2ctl_play_" + tag + ".cmd")
    with open(bat_path, "w", encoding="ascii") as fh:
        fh.write(bat)
    name = "cs2ctl_play_" + tag
    xml = (
        '<?xml version="1.0" encoding="UTF-16"?>\n'
        '<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">'
        '<RegistrationInfo><Description>cs2ctl play interactive session</Description></RegistrationInfo>'
        '<Triggers><TimeTrigger><StartBoundary>2026-01-01T00:00:00</StartBoundary><Enabled>false</Enabled></TimeTrigger></Triggers>'
        '<Principals><Principal id="Author"><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>'
        '<Settings><Enabled>true</Enabled><StartWhenAvailable>true</StartWhenAvailable></Settings>'
        '<Actions><Exec><Command>' + bat_path + '</Command></Exec></Actions>'
        '</Task>\n'
    )
    xmlpath = os.path.join(DATA_DIR, "cs2ctl_play_" + tag + ".xml")
    with open(xmlpath, "w", encoding="utf-16") as fh:
        fh.write(xml)
    rc, out = run(["schtasks", "/create", "/tn", name, "/xml", xmlpath, "/f"])
    if rc != 0:
        return 4, "play task create failed: " + out.strip()
    rc, out = run(["schtasks", "/run", "/tn", name])
    if rc != 0:
        return 4, "play task run failed: " + out.strip()
    deadline = time.time() + timeout + 60
    rc = None
    lines = []
    while time.time() < deadline:
        if os.path.exists(out_file):
            try:
                with open(out_file, "r", encoding="utf-8", errors="replace") as fh:
                    lines = fh.read().splitlines()
            except Exception:  # noqa: BLE001
                lines = []
            for ln in lines:
                if ln.startswith("__RC__="):
                    try:
                        rc = int(ln.split("=", 1)[1].strip())
                    except ValueError:
                        rc = 4
                    break
            if rc is not None:
                break
        time.sleep(2)
    run(["schtasks", "/delete", "/tn", name, "/f"])
    for f in (bat_path, xmlpath, out_file):
        try:
            os.remove(f)
        except OSError:
            pass
    if rc is None:
        return 3, "play task timed out"
    for ln in lines:
        if not ln.startswith("__RC__="):
            print(ln)
    return rc, ""


def _invoked_from_session_task():
    return "--session-task" in sys.argv


def cmd_play(args):
    if not _invoked_from_session_task():
        rc, err = run_play_in_interactive_session(args.timeout, args.prefer)
        if err:
            print(err, file=sys.stderr)
        return rc
    deadline = time.time() + args.timeout
    win = None
    while time.time() < deadline:
        app, win = launcher_window()
        if win is not None:
            break
        time.sleep(5)
    if win is None:
        print("launcher window not found", file=sys.stderr)
        return 3

    buttons = []
    names = []
    while time.time() < deadline:
        try:
            buttons = list(win.descendants(control_type="Button"))
        except Exception:  # noqa: BLE001
            buttons = []
        names = [(b.window_text() or "").strip() for b in buttons]
        if any(n.upper() in ("RESUME", "PLAY", "PLAY ANYWAY") for n in names):
            break
        time.sleep(3)

    order = ["RESUME", "PLAY", "PLAY ANYWAY"] if not args.prefer else [args.prefer.upper(), "PLAY ANYWAY"]
    for label in order:
        # Exact match first; PLAY ANYWAY may have leading/trailing whitespace.
        target = next((b for b, n in zip(buttons, names) if n.upper() == label), None)
        if target is None and label == "PLAY ANYWAY":
            target = next((b for b, n in zip(buttons, names) if n.upper().replace("  ", " ").strip() == label), None)
        if target is None:
            continue
        try:
            # Invoke pattern drives the control without moving the cursor or taking focus.
            target.invoke()
            print("invoked " + label)
        except Exception as exc:  # noqa: BLE001
            print("invoke failed for " + label + " (" + str(exc) + "); falling back to click",
                  file=sys.stderr)
            target.click_input()
            print("clicked " + label)
        return 0

    print("no RESUME or PLAY button; launcher buttons=" + json.dumps(names[:20]), file=sys.stderr)
    return 4


def fresh_onload_exit_lines(marker):
    """OnLoad exit lines in bridge.log whose timestamp is >= marker."""
    hits = []
    if not os.path.exists(MOD_LOG):
        return hits
    with open(MOD_LOG, "r", encoding="utf-8", errors="replace") as fh:
        for line in fh:
            if "[Cs2Bridge] OnLoad exit" not in line:
                continue
            m = ISO_TS.match(line)
            if not m:
                continue
            ts = parse_iso_utc(m.group(1))
            if ts is not None and ts >= marker:
                hits.append(line.rstrip())
    return hits


def cmd_await_mod(args):
    marker = read_launch_marker()
    if marker is None:
        print("no launch marker (" + LAUNCH_MARKER + "); run `launch` first. Refusing to accept old proof.",
              file=sys.stderr)
        return 3
    deadline = time.time() + args.timeout
    while time.time() < deadline:
        hits = fresh_onload_exit_lines(marker)
        if hits:
            print("mod loaded; menu reached (fresh, after launch marker " + marker.isoformat() + ")")
            print(hits[-1])
            return 0
        time.sleep(10)
    print("timeout waiting for fresh mod OnLoad after " + marker.isoformat(), file=sys.stderr)
    return 3


def cmd_evidence(args):
    sim, late = counts()
    print("heartbeat GameSimulation=" + str(sim) + " LateUpdate=" + str(late))
    if os.path.exists(MOD_LOG):
        with open(MOD_LOG, "r", encoding="utf-8", errors="replace") as fh:
            lines = fh.readlines()
        for line in lines[-args.tail:]:
            print(line.rstrip())
    return 0


def classify_pids(pids):
    """Split pids into (ours, foreign) by start time relative to the launch marker."""
    marker = read_launch_marker()
    ours, foreign = [], []
    for pid in pids:
        started = pid_start_utc(pid)
        if marker is not None and started is not None and started >= marker:
            ours.append(pid)
        else:
            foreign.append((pid, started))
    return ours, foreign


def cmd_stop(args):
    pids = game_pids()
    if not pids:
        print("not running")
        return 0
    ours, foreign = classify_pids(pids)
    if foreign and not args.kill_foreign:
        print("refusing: pid(s) " + ", ".join(str(p) + " (started " + str(s) + ")" for p, s in foreign)
              + " were not started after the launch marker; pass --kill-foreign to override",
              file=sys.stderr)
        return 2
    target = pids if args.kill_foreign else ours
    import win32con
    import win32gui
    import win32process

    def close_game_window(h, _):
        try:
            _, pid = win32process.GetWindowThreadProcessId(h)
        except Exception:  # noqa: BLE001
            return
        if pid in target and win32gui.IsWindowVisible(h):
            try:
                win32gui.PostMessage(h, win32con.WM_CLOSE, 0, 0)
            except Exception:  # noqa: BLE001
                pass

    win32gui.EnumWindows(close_game_window, None)
    for _ in range(24):
        if not game_pids():
            print("closed")
            return 0
        time.sleep(5)
    if not args.force:
        print("still running; pass --force to kill", file=sys.stderr)
        return 2
    for pid in [p for p in game_pids() if p in target]:
        run(["taskkill", "/PID", str(pid), "/F", "/T"])
    time.sleep(5)
    print("killed" if not game_pids() else "still running after kill", file=sys.stderr)
    return 0 if not game_pids() else 2


def main(argv):
    parser = argparse.ArgumentParser(prog="cs2ctl", description=__doc__,
                                     formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="cmd", required=True)

    sub.add_parser("status").set_defaults(func=cmd_status)
    sub.add_parser("launch").set_defaults(func=cmd_launch)

    p = sub.add_parser("play")
    p.add_argument("--timeout", type=int, default=600)
    p.add_argument("--prefer", choices=["resume", "play"], default=None,
                   help="which launcher button to activate (default: RESUME, else PLAY)")
    p.add_argument("--session-task", action="store_true", help=argparse.SUPPRESS)
    p.set_defaults(func=cmd_play)

    p = sub.add_parser("await-mod")
    p.add_argument("--timeout", type=int, default=1800)
    p.set_defaults(func=cmd_await_mod)

    p = sub.add_parser("evidence")
    p.add_argument("--tail", type=int, default=20)
    p.set_defaults(func=cmd_evidence)

    p = sub.add_parser("stop")
    p.add_argument("--force", action="store_true")
    p.add_argument("--kill-foreign", action="store_true",
                   help="also close/kill game pids not started after the launch marker")
    p.set_defaults(func=cmd_stop)

    args = parser.parse_args(argv)
    return args.func(args)


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
