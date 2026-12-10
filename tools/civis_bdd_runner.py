"""Zero-dependency live BDD CLI runner for CivisTestBridgeSystem (127.0.0.1:8643).

Drives the localhost HTTP bridge modeled on CS2MCP without ever touching or launching
the game executable directly (game lifecycle remains owned by tools/cs2ctl.py).
"""

from __future__ import annotations

import argparse
import json
import pathlib
import sys
import urllib.error
import urllib.request
from typing import Any

DEFAULT_BASE_URL = "http://127.0.0.1:8643"
LORD_BARONESS_VANE = "Baroness Vane"
CMD_SPAWN_UNIT = "god.spawn_unit"
DEFAULT_CITY_ID = "civitas.p1:city/metropolis_under_strain"
GOD_PATH = "/civis/god"
COMMAND_PATH = "/civis/command"
SAVE_ROUNDTRIP_PATH = "/civis/save-roundtrip"
ACCEPTED_COMMAND_STATUSES = {"Accepted", "Replayed"}
urlopen = urllib.request.urlopen


def build_url(base_url: str, path: str) -> str:
    return base_url.rstrip("/") + "/" + path.lstrip("/")


def request_json(
    base_url: str,
    method: str,
    path: str,
    payload: dict[str, Any] | None = None,
    timeout: float = 5.0,
) -> tuple[int, dict[str, Any]]:
    url = build_url(base_url, path)
    data = None if payload is None else json.dumps(payload).encode("utf-8")
    headers = {"Accept": "application/json"}
    if data is not None:
        headers["Content-Type"] = "application/json"

    req = urllib.request.Request(url, data=data, headers=headers, method=method)
    try:
        with urlopen(req, timeout=timeout) as resp:
            raw = resp.read().decode("utf-8")
            return resp.status, json.loads(raw) if raw else {}
    except urllib.error.HTTPError as err:
        raw = err.read().decode("utf-8", errors="replace")
        try:
            parsed = json.loads(raw) if raw else {"error": str(err)}
        except json.JSONDecodeError:
            parsed = {"error": raw or str(err)}
        return err.code, parsed
    except urllib.error.URLError as err:
        return 0, {"error": str(err.reason), "url": url}


def cmd_health(base_url: str) -> int:
    status, body = request_json(base_url, "GET", "/civis/health")
    print(json.dumps({"status": status, "body": body}, indent=2))
    if status == 0:
        return 2
    return 0 if status == 200 and body.get("ok") is True else 3


def cmd_state(base_url: str) -> int:
    status, body = request_json(base_url, "GET", "/civis/state")
    print(json.dumps({"status": status, "body": body}, indent=2))
    if status == 0:
        return 2
    return 0 if status == 200 else 3


def cmd_post_envelope(base_url: str, path: str, json_file: str) -> int:
    envelope = json.loads(pathlib.Path(json_file).read_text(encoding="utf-8"))
    status, body = request_json(base_url, "POST", path, envelope)
    print(json.dumps({"status": status, "body": body}, indent=2))
    if status == 0:
        return 2
    return 0 if status == 200 else 3


def cmd_save_roundtrip(base_url: str) -> int:
    status, body = request_json(base_url, "POST", "/civis/save-roundtrip", {})
    print(json.dumps({"status": status, "body": body}, indent=2))
    if status == 0:
        return 2
    if status == 200 and body.get("ok") is True and body.get("checksum_match") is True:
        return 0
    return 3


def cmd_run_slice0(base_url: str) -> int:
    status, health = request_json(base_url, "GET", "/civis/health")
    if status == 0:
        print(json.dumps({"step": "health", "error": health}))
        return 2
    if status != 200 or not health.get("ok"):
        print(json.dumps({"step": "health", "status": status, "body": health}))
        return 3

    status, state = request_json(base_url, "GET", "/civis/state")
    if status != 200:
        print(json.dumps({"step": "state", "status": status, "body": state}))
        return 3

    rev = int(state.get("revision", 0))
    city_id = str(state.get("city_id", "civitas.p1:city/metropolis_under_strain"))
    tick = int(state.get("current_tick", 0))

    steps = [
        (
            "/civis/god",
            {
                "schema": "civitas.p1.command",
                "version": 1,
                "city_id": city_id,
                "command_id": f"bdd-spawn-1-{rev}",
                "actor": {"kind": "god", "id": "civis_bdd_runner"},
                "expected_revision": rev,
                "requested_tick": tick,
                "type": "god.spawn_polity",
                "payload": {"source_polity_id": 1, "tile_x": 4, "tile_y": 4},
            },
        ),
        (
            "/civis/god",
            {
                "schema": "civitas.p1.command",
                "version": 1,
                "city_id": city_id,
                "command_id": f"bdd-whisper-0-1-{rev + 1}",
                "actor": {"kind": "god", "id": "civis_bdd_runner"},
                "expected_revision": rev + 1,
                "requested_tick": tick,
                "type": "god.whisper_of_war",
                "payload": {"source_polity_id": 0, "target_polity_id": 1, "war_goal_type": "AnnexTile"},
            },
        ),
        (
            "/civis/god",
            {
                "schema": "civitas.p1.command",
                "version": 1,
                "city_id": city_id,
                "command_id": f"bdd-peace-0-1-{rev + 2}",
                "actor": {"kind": "god", "id": "civis_bdd_runner"},
                "expected_revision": rev + 2,
                "requested_tick": tick,
                "type": "god.force_peace",
                "payload": {"source_polity_id": 0, "target_polity_id": 1},
            },
        ),
    ]

    for path, envelope in steps:
        code, resp = request_json(base_url, "POST", path, envelope)
        if code != 200 or resp.get("status") not in {"Accepted", "Replayed"}:
            print(json.dumps({"step": envelope["command_id"], "status": code, "body": resp}))
            return 3

    code, rt = request_json(base_url, "POST", "/civis/save-roundtrip", {})
    if code != 200 or rt.get("ok") is not True or rt.get("checksum_match") is not True:
        print(json.dumps({"step": "save-roundtrip", "status": code, "body": rt}))
        return 3

    print(
        json.dumps(
            {
                "bdd_result": "SLICE0-PASS",
                "city_id": city_id,
                "checksum_match": True,
                "checksum": rt.get("checksum_after"),
            }
        )
    )
    return 0


def run_slice(
    base_url: str,
    slice_number: int,
    steps: list[tuple[str, dict[str, Any]]],
    *,
    actor_kind: str | None = None,
    god_path_only: bool = False,
    require_ledger_invariant: bool = True,
    verbose_errors: bool = False,
) -> int:
    """Run one slice's command steps plus a save round-trip against the bridge."""
    status, health = request_json(base_url, "GET", "/civis/health")
    if status == 0:
        if verbose_errors:
            print(json.dumps({"step": "health", "error": health}))
        return 2
    if status != 200 or not health.get("ok"):
        return 3

    status, state = request_json(base_url, "GET", "/civis/state")
    if status != 200 or (require_ledger_invariant and state.get("ledger_invariant_ok") is not True):
        return 3

    rev = int(state.get("revision", 0))
    city_id = str(state.get("city_id", DEFAULT_CITY_ID))
    tick = int(state.get("current_tick", 0))

    for idx, (cmd_type, payload) in enumerate(steps):
        is_god = cmd_type.startswith("god.")
        envelope = {
            "schema": "civitas.p1.command",
            "version": 1,
            "city_id": city_id,
            "command_id": f"bdd-s{slice_number}-{idx}-{rev + idx}",
            "actor": {"kind": actor_kind or ("god" if is_god else "player"), "id": "civis_bdd_runner"},
            "expected_revision": rev + idx,
            "requested_tick": tick,
            "type": cmd_type,
            "payload": payload,
        }
        path = GOD_PATH if (god_path_only or is_god) else COMMAND_PATH
        code, resp = request_json(base_url, "POST", path, envelope)
        if code != 200 or resp.get("status") not in ACCEPTED_COMMAND_STATUSES:
            print(json.dumps({"step": envelope["command_id"], "status": code, "body": resp}))
            return 3

    code, rt = request_json(base_url, "POST", SAVE_ROUNDTRIP_PATH, {})
    if code != 200 or rt.get("ok") is not True or rt.get("checksum_match") is not True:
        if verbose_errors:
            print(json.dumps({"step": "save-roundtrip", "status": code, "body": rt}))
        return 3

    print(
        json.dumps(
            {
                "bdd_result": f"SLICE{slice_number}-PASS",
                "city_id": city_id,
                "checksum_match": True,
                "checksum": rt.get("checksum_after"),
            }
        )
    )
    return 0


def cmd_run_slice1(base_url: str) -> int:
    steps = [
        ("god.spawn_polity", {"source_polity_id": 10, "name": LORD_BARONESS_VANE, "polity_type": "Lord", "tile_x": 4, "tile_y": 4}),
        ("god.spawn_polity", {"source_polity_id": 11, "name": "Archduke Kael", "polity_type": "Lord", "tile_x": 18, "tile_y": 18}),
        ("god.place_base_site", {"source_polity_id": 11, "site_id": 250, "site_type": "FOB", "tile_x": 16, "tile_y": 16}),
        ("god.whisper_of_war", {"source_polity_id": 10, "target_polity_id": 11, "war_goal_type": "AnnexTile"}),
        ("god.force_peace", {"source_polity_id": 10, "target_polity_id": 11}),
        ("god.trigger_rebellion", {"site_id": 250}),
    ]
    return run_slice(base_url, 1, steps, actor_kind="god", god_path_only=True, require_ledger_invariant=False, verbose_errors=True)


def cmd_run_slice2(base_url: str) -> int:
    steps = [
        ("god.spawn_polity", {"source_polity_id": 1, "name": LORD_BARONESS_VANE, "polity_type": "Lord", "tile_x": 4, "tile_y": 4}),
        ("god.place_base_site", {"source_polity_id": 0, "site_id": 103, "site_type": "FOB", "tile_x": 13, "tile_y": 11}),
        ("diplomacy.propose_treaty", {"source_polity_id": 0, "target_polity_id": 1, "treaty_type": "Trade"}),
    ]
    return run_slice(base_url, 2, steps, actor_kind="player")


def cmd_run_slice3(base_url: str) -> int:
    steps = [
        ("god.spawn_polity", {"source_polity_id": 3, "name": "Ironhand Dominion", "polity_type": "Lord", "tile_x": 2, "tile_y": 18}),
        ("god.place_base_site", {"source_polity_id": 3, "site_id": 311, "site_type": "Port", "tile_x": 7, "tile_y": 17}),
        (CMD_SPAWN_UNIT, {"source_polity_id": 0, "unit_id": 5001, "unit_class": "Infantry", "order": "CaptureSite"}),
        (CMD_SPAWN_UNIT, {"source_polity_id": 0, "unit_id": 5004, "unit_class": "Frigate", "order": "Patrol"}),
        ("god.whisper_of_war", {"source_polity_id": 0, "target_polity_id": 3, "site_id": 311, "war_goal_type": "AnnexTile"}),
        ("diplomacy.negotiate_peace", {"source_polity_id": 0, "target_polity_id": 3, "site_id": 311, "war_goal_type": "AnnexTile"}),
    ]
    return run_slice(base_url, 3, steps)


def cmd_run_slice4(base_url: str) -> int:
    steps = [
        ("god.spawn_polity", {"source_polity_id": 1, "name": LORD_BARONESS_VANE, "polity_type": "Lord", "tile_x": 4, "tile_y": 4}),
        ("god.spawn_polity", {"source_polity_id": 3, "name": "Ironhand Dominion", "polity_type": "Lord", "tile_x": 2, "tile_y": 18}),
        ("god.place_base_site", {"source_polity_id": 0, "site_id": 120, "site_type": "Airfield", "tile_x": 11, "tile_y": 12}),
        ("god.place_base_site", {"source_polity_id": 3, "site_id": 320, "site_type": "Airfield", "tile_x": 3, "tile_y": 18}),
        (CMD_SPAWN_UNIT, {"source_polity_id": 0, "unit_id": 5101, "unit_class": "CAS", "site_id": 120, "order": "CAS"}),
        (CMD_SPAWN_UNIT, {"source_polity_id": 1, "unit_id": 5102, "unit_class": "Recon", "order": "Recon"}),
        ("diplomacy.propose_treaty", {"source_polity_id": 0, "target_polity_id": 1, "treaty_type": "NonAggression"}),
        ("diplomacy.declare_war", {"source_polity_id": 0, "target_polity_id": 1, "war_goal_type": "AnnexTile"}),
    ]
    return run_slice(base_url, 4, steps)


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Drive CivisTestBridgeSystem over localhost HTTP.")
    parser.add_argument("--base-url", default=DEFAULT_BASE_URL, help="Bridge base URL (default: http://127.0.0.1:8643)")
    sub = parser.add_subparsers(dest="subcommand", required=True)
    sub.add_parser("health")
    sub.add_parser("state")
    god_p = sub.add_parser("god")
    god_p.add_argument("json_file")
    cmd_p = sub.add_parser("command")
    cmd_p.add_argument("json_file")
    sub.add_parser("save-roundtrip")
    sub.add_parser("run-slice0")
    sub.add_parser("run-slice1")
    sub.add_parser("run-slice2")
    sub.add_parser("run-slice3")
    sub.add_parser("run-slice4")
    return parser.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(argv)
    if args.subcommand == "health":
        return cmd_health(args.base_url)
    if args.subcommand == "state":
        return cmd_state(args.base_url)
    if args.subcommand == "god":
        return cmd_post_envelope(args.base_url, "/civis/god", args.json_file)
    if args.subcommand == "command":
        return cmd_post_envelope(args.base_url, "/civis/command", args.json_file)
    if args.subcommand == "save-roundtrip":
        return cmd_save_roundtrip(args.base_url)
    if args.subcommand == "run-slice0":
        return cmd_run_slice0(args.base_url)
    if args.subcommand == "run-slice1":
        return cmd_run_slice1(args.base_url)
    if args.subcommand == "run-slice2":
        return cmd_run_slice2(args.base_url)
    if args.subcommand == "run-slice3":
        return cmd_run_slice3(args.base_url)
    if args.subcommand == "run-slice4":
        return cmd_run_slice4(args.base_url)
    return 1


if __name__ == "__main__":
    sys.exit(main())
