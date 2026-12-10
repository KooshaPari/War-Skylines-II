"""Continuous persistence soak verification harness for Wsii.Civis.

Supports two modes without ever invoking any game executable directly:
  1. --offline-core: runs Wsii.Civis.Core.Tests (which includes the 500-tick multi-polity
     continuous soak and strict KeyedCodec round-trip) via dotnet run.
  2. --live-bridge: sets CS2 simulation speed to 3x over CivisTestBridgeSystem, polls
     /civis/state across N samples verifying ledger invariants and bounded counts, and
     finishes with /civis/save-roundtrip checksum verification.
"""

from __future__ import annotations

import argparse
import json
import os
import pathlib
import re
import shutil
import subprocess
import sys
import tempfile
import time

import civis_bdd_runner as bdd

REPO_ROOT = pathlib.Path(__file__).resolve().parent.parent
TFM_ALLOWLIST = re.compile(r"^[a-z]+\d+\.\d+$")


def run_offline_core(tfm: str) -> int:
    if not TFM_ALLOWLIST.fullmatch(tfm):
        print(json.dumps({"soak_result": "SOAK-FAIL", "mode": "offline-core", "reason": "invalid-tfm", "tfm": tfm}))
        return 2

    dotnet_home = tempfile.mkdtemp(prefix="wsii-dotnet-home-")
    try:
        os.chmod(dotnet_home, 0o700)
        env = os.environ.copy()
        env["DOTNET_CLI_HOME"] = dotnet_home
        result = _run_offline_core_process(tfm, env)
    finally:
        shutil.rmtree(dotnet_home, ignore_errors=True)
    return result


def _run_offline_core_process(tfm: str, env: dict[str, str]) -> int:
    env.setdefault("DOTNET_SKIP_FIRST_TIME_EXPERIENCE", "1")
    env.setdefault("GIT_CONFIG_GLOBAL", "/dev/null")

    cmd = [
        "dotnet",
        "run",
        "--project",
        str(REPO_ROOT / "tests" / "Wsii.Civis.Core.Tests" / "Wsii.Civis.Core.Tests.csproj"),
        f"-p:CivisCoreTfm={tfm}",
        "-p:RestoreIgnoreFailedSources=true",
        "-p:EnableSourceControlManagerQueries=false",
    ]
    proc = subprocess.run(cmd, env=env, capture_output=True, text=True, check=False)
    if proc.returncode != 0 or "PASS Wsii.Civis.Core.Tests" not in proc.stdout:
        print(
            json.dumps(
                {
                    "soak_result": "SOAK-FAIL",
                    "mode": "offline-core",
                    "returncode": proc.returncode,
                    "stdout": proc.stdout,
                    "stderr": proc.stderr,
                }
            )
        )
        return 1

    print(
        json.dumps(
            {
                "soak_result": "SOAK-PASS",
                "mode": "offline-core",
                "tfm": tfm,
                "output": proc.stdout.strip(),
            }
        )
    )
    return 0


def run_live_bridge(base_url: str, samples: int, interval: float, max_units: int, max_convoys: int) -> int:
    code, speed_resp = bdd.request_json(base_url, "POST", "/civis/sim/speed", {"speed": 3})
    if code == 0:
        print(json.dumps({"soak_result": "SOAK-FAIL", "mode": "live-bridge", "error": speed_resp}))
        return 2
    if code != 200:
        print(json.dumps({"soak_result": "SOAK-FAIL", "mode": "live-bridge", "status": code, "body": speed_resp}))
        return 3

    last_tick = -1
    for i in range(samples):
        code, state = bdd.request_json(base_url, "GET", "/civis/state")
        if code != 200 or state.get("ledger_invariant_ok") is not True:
            print(json.dumps({"soak_result": "SOAK-FAIL", "sample": i, "status": code, "body": state}))
            return 3
        if len(state.get("unit_groups", [])) > max_units or len(state.get("convoys", [])) > max_convoys:
            print(json.dumps({"soak_result": "SOAK-FAIL", "sample": i, "reason": "unbounded-entities"}))
            return 3
        last_tick = int(state.get("current_tick", 0))
        if i + 1 < samples and interval > 0:
            time.sleep(interval)

    code, rt = bdd.request_json(base_url, "POST", "/civis/save-roundtrip", {})
    if code != 200 or rt.get("ok") is not True or rt.get("checksum_match") is not True:
        print(json.dumps({"soak_result": "SOAK-FAIL", "step": "save-roundtrip", "status": code, "body": rt}))
        return 3

    print(
        json.dumps(
            {
                "soak_result": "SOAK-PASS",
                "mode": "live-bridge",
                "samples": samples,
                "last_tick": last_tick,
                "checksum_match": True,
                "checksum": rt.get("checksum_after"),
            }
        )
    )
    return 0


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Continuous persistence soak harness for Wsii.Civis.")
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--offline-core", action="store_true", help="Run offline C# core continuous soak tests.")
    mode.add_argument("--live-bridge", action="store_true", help="Run live CS2 bridge continuous 3x-speed soak.")
    parser.add_argument("--tfm", default="net10.0", help="Target framework for --offline-core (default: net10.0).")
    parser.add_argument("--base-url", default=bdd.DEFAULT_BASE_URL, help="Bridge base URL.")
    parser.add_argument("--samples", type=int, default=10, help="Number of live state samples.")
    parser.add_argument("--interval", type=float, default=0.5, help="Seconds between live samples.")
    parser.add_argument("--max-units", type=int, default=5000, help="Maximum bounded UnitGroup count.")
    parser.add_argument("--max-convoys", type=int, default=2000, help="Maximum bounded Convoy count.")
    return parser.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(argv)
    if args.offline_core:
        return run_offline_core(args.tfm)
    return run_live_bridge(args.base_url, args.samples, args.interval, args.max_units, args.max_convoys)


if __name__ == "__main__":
    sys.exit(main())
