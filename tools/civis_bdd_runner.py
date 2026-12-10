"""civis_bdd_runner - execute the Civis MVP Gherkin scenarios against the local bridge.

Stdlib only. Parses docs/civis-mvp/05_BDD_ACCEPTANCE.feature, filters by tag,
turns each step into a call against CivisTestBridgeSystem on 127.0.0.1:8643,
and prints one JSON report. It never launches or controls the game process;
that remains the job of tools/cs2ctl.py.

Exit codes: 0 pass or dry-run, 1 assertion/HTTP failure, 2 bridge unreachable,
3 parse or plan error.
"""
import argparse
import json
import os
import re
import sys
import urllib.error
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(HERE)
DEFAULT_FEATURE = os.path.join(REPO, "docs", "civis-mvp", "05_BDD_ACCEPTANCE.feature")
DEFAULT_BASE_URL = "http://127.0.0.1:8643"
STEP_RE = re.compile(r"^(Given|When|Then|And|But)\s+(.+)$")
GOD_TYPES = {
    "SpawnPolity": "god.spawn_polity",
    "PlaceBaseSite": "god.place_base_site",
    "PaintTile": "god.paint_tile",
    "SpawnUnit": "god.spawn_unit",
    "WhisperOfWar": "god.whisper_of_war",
    "ForcePeace": "god.force_peace",
    "TriggerRebellion": "god.trigger_rebellion",
    "SetRelation": "god.set_relation",
    "SetPolityFlags": "god.set_polity_flags",
}


def parse_feature(path):
    """Parse the supported Gherkin subset: tags, Feature, Scenario, steps."""
    feature = None
    seen_feature = False
    scenarios = []
    current = None
    tags = []
    with open(path, "r", encoding="utf-8") as fh:
        for raw in fh:
            line = raw.strip()
            if not line or line.startswith("#"):
                continue
            if line.startswith("@"):
                tags.extend(token for token in line.split() if token.startswith("@"))
                continue
            if line.lower().startswith("feature:"):
                feature = line.split(":", 1)[1].strip()
                seen_feature = True
                continue
            # Narrative lines under Feature (As a / I want / So that,
            # including wrapped continuation lines) are not steps.
            if line.lower().startswith("scenario:"):
                current = {
                    "name": line.split(":", 1)[1].strip(),
                    "tags": list(tags),
                    "steps": [],
                }
                scenarios.append(current)
                tags = []
                continue
            if seen_feature is True and current is None:
                continue
            match = STEP_RE.match(line)
            if match:
                if current is None:
                    raise ValueError("step before scenario: " + line)
                current["steps"].append({"keyword": match.group(1), "text": match.group(2)})
                continue
            raise ValueError("unrecognized Gherkin line: " + line)
    if not feature or not scenarios:
        raise ValueError("feature has no Feature or Scenario")
    return {"feature": feature, "source": path, "scenarios": scenarios}


def quotes(text):
    return re.findall(r'"([^"]+)"', text)


def numbers(text, pattern):
    values = re.findall(pattern, text, re.IGNORECASE)
    return [int(value if isinstance(value, str) else value[0]) for value in values]


def polity_ids(text):
    found = numbers(text, r"(?:polity_id|polity)\s+(\d+)")
    found += numbers(text, r"\(\s*(\d+)\s*,\s*(\d+)\s*\)")
    result = []
    for value in found:
        if value not in result:
            result.append(value)
    return result


def tile(text):
    match = re.search(r"tile\s*\(\s*(\d+)\s*,\s*(\d+)\s*\)", text, re.IGNORECASE)
    return (int(match.group(1)), int(match.group(2))) if match else None


def call(method, path, payload=None, checks=None, note=None):
    return {
        "method": method,
        "path": path,
        "payload": payload,
        "checks": checks or [],
        "note": note or "",
    }


def relation_checks(text):
    """Turn explicit relation assertions into JSON checks over /civis/state."""
    checks = []
    pair = polity_ids(text)
    if "diplomaticrelation" not in text.lower() or len(pair) < 2:
        return checks
    source, target = pair[0], pair[1]
    state = re.search(r'(?:remains|transitions to)\s+"([^"]+)"', text, re.IGNORECASE)
    if state:
        checks.append({"kind": "pair", "source": source, "target": target,
                       "field": "state", "op": "eq", "value": state.group(1)})
    standing = re.search(r"standing\s*(>=|<=|=)?\s*(\d+)", text, re.IGNORECASE)
    if standing:
        op = {">=": "gte", "<=": "lte", "=": "eq", None: "eq"}[standing.group(1)]
        checks.append({"kind": "pair", "source": source, "target": target,
                       "field": "standing", "op": op, "value": int(standing.group(2))})
    casus = re.search(r'casus_belli\s+"([^"]+)"', text, re.IGNORECASE)
    if casus:
        checks.append({"kind": "pair", "source": source, "target": target,
                       "field": "casus_belli", "op": "eq", "value": casus.group(1)})
    return checks


def state_checks(text):
    checks = relation_checks(text)
    low = text.lower()
    if "ledger invariant" in low:
        checks.append({"kind": "path", "path": "ledger_invariant_ok", "op": "truthy"})
    if "combat damage" in low:
        checks.append({"kind": "empty", "key": "combat_damage_events"})
    if "wave-timer" in low or "countdown spawn" in low:
        checks.append({"kind": "empty", "key": "wave_timer_events"})
    if "match-end" in low or "map-reset" in low:
        checks.append({"kind": "path", "path": "match_end_screen", "op": "falsy"})
    if "remain bounded" in low:
        checks.append({"kind": "path", "path": "soak_bounded", "op": "truthy"})
        checks.append({"kind": "empty", "key": "unhandled_exceptions"})
    if "physical tradeconvoy" in low and "spawns" in low:
        checks.append({"kind": "nonempty", "key": "convoys"})
    if "find it" in low and "not installed" in low:
        checks.append({"kind": "path", "path": "find_it_installed", "op": "falsy"})
    return checks


def envelope(opts, kind, payload, scenario_index, step_index):
    actor = "god" if kind.startswith("god.") else "player"
    return {
        "schema": "civitas.p1.command",
        "version": 1,
        "city_id": opts.city_id,
        "command_id": "bdd-%d-%d-%s" % (scenario_index, step_index, kind),
        "actor": {"kind": actor, "id": "civis-bdd-runner"},
        "expected_revision": opts.revision,
        "requested_tick": opts.tick,
        "type": kind,
        "payload": payload,
    }


def god_call(text, opts, si, step_index):
    names = quotes(text)
    name = names[0] if names else ""
    kind = GOD_TYPES.get(name, "god.set_polity_flags")
    payload = {}
    ids = polity_ids(text)
    for key in ("source_polity_id", "target_polity_id"):
        match = re.search(key + r"\s+(\d+)", text, re.IGNORECASE)
        if match:
            payload[key] = int(match.group(1))
    if len(ids) >= 2 and "source_polity_id" not in payload:
        payload["source_polity_id"], payload["target_polity_id"] = ids[0], ids[1]
    position = tile(text)
    if position:
        payload["tile_x"], payload["tile_y"] = position
    if name and kind in ("god.spawn_polity", "god.spawn_unit", "god.place_base_site"):
        payload["prefab_id"] = name
    body = envelope(opts, kind, payload, si, step_index)
    checks = [{"kind": "status_in", "values": ["Accepted", "Replayed"]}]
    return call("POST", "/civis/god", body, checks, "WorldBox / GodCommand admission")


def command_call(text, opts, si, step_index):
    low = text.lower()
    payload = {}
    ids = polity_ids(text)
    if ids:
        payload["source_polity_id"] = ids[0]
        if len(ids) > 1:
            payload["target_polity_id"] = ids[1]
    names = [name.lower() for name in quotes(text)]
    if "capture" in low or "suppress" in low or "order" in low:
        kind = "unit.issue_order"
        payload["order"] = names[0] if names else "CaptureSite"
    elif "convoy" in low and ("dispatch" in low or "reroute" in low):
        kind = "logistics.dispatch_convoy"
    elif "war" in low and "peace" not in low:
        kind = "diplomacy.declare_war"
    elif "peace" in low:
        kind = "diplomacy.negotiate_peace"
    else:
        kind = "diplomacy.propose_treaty"
        treaty = next((name for name in names if name in ("trade", "nonaggression", "peace")), "Trade")
        payload["treaty_type"] = treaty.title()
    body = envelope(opts, kind, payload, si, step_index)
    checks = [{"kind": "status_in", "values": ["Accepted", "Replayed"]}]
    return call("POST", "/civis/command", body, checks, "player/diplomacy/unit command admission")


def speed_call(text):
    minutes = re.search(r"(\d+)\s*(?:in-game\s+)?minutes", text, re.IGNORECASE)
    speed = re.search(r"(\d+)\s*x\s*simulation speed", text, re.IGNORECASE)
    payload = {
        "speed": int(speed.group(1)) if speed else 1,
        "ticks": int(minutes.group(1)) * 60 if minutes else 60,
    }
    return call("POST", "/civis/sim/speed", payload,
                [{"kind": "path", "path": "ok", "op": "truthy"}], "deterministic sim advance")


def compile_step(text, opts, si, step_index):
    low = text.lower()
    if "godcommand" in low or "god toolbar" in low:
        plan = god_call(text, opts, si, step_index)
        plan["checks"].extend(state_checks(text))
        return plan
    if ("saving" in low and "reload" in low) or "round-trip" in low:
        return call("POST", "/civis/save-roundtrip", {},
                    [{"kind": "path", "path": "checksum_match", "op": "truthy"}],
                    "save/load checksum gate")
    if "simulation advances" in low or "simulation speed" in low:
        return speed_call(text)
    if ("treaty" in low or "trade pact" in low or "declare war" in low
            or captures_order(low)):
        return command_call(text, opts, si, step_index)
    if ("health" in low or "running cs2 map" in low or "selftest" in low
            or "compiles" in low or "log" in low or "launched" in low):
        return call("GET", "/civis/health", None,
                    [{"kind": "field", "field": "mod_version"}],
                    "bridge/mod handshake; Tier 0 log gates are separate")
    return call("GET", "/civis/state", None, state_checks(text), "state snapshot assertion")


def captures_order(low):
    return ("orders" in low and ("capture" in low or "suppress" in low)) or (
        "dispatches" in low and ("convoy" in low or "sortie" in low or "craft" in low))


def plan_feature(doc, opts, tags):
    plans = []
    for si, scenario in enumerate(doc["scenarios"]):
        if tags and not tags.intersection(scenario["tags"]):
            continue
        steps = []
        for step_index, step in enumerate(scenario["steps"]):
            plan = compile_step(step["text"], opts, si, step_index)
            plan["text"] = step["text"]
            plan["keyword"] = step["keyword"]
            steps.append(plan)
        plans.append({"name": scenario["name"], "tags": scenario["tags"], "steps": steps})
    return plans


def nested_objects(value):
    if isinstance(value, dict):
        yield value
        for child in value.values():
            yield from nested_objects(child)
    elif isinstance(value, list):
        for child in value:
            yield from nested_objects(child)


def pair_objects(body, source, target):
    for obj in nested_objects(body):
        a = obj.get("source_polity_id", obj.get("from_polity_id", obj.get("source_id")))
        b = obj.get("target_polity_id", obj.get("to_polity_id", obj.get("target_id")))
        if {a, b} == {source, target}:
            yield obj


def compare(actual, op, expected):
    if op == "eq":
        return actual == expected
    if isinstance(actual, (int, float)) and isinstance(expected, (int, float)):
        if op == "gte":
            return actual >= expected
        if op == "lte":
            return actual <= expected
    return False


def check_one(item, body):
    kind = item["kind"]
    if kind == "path":
        actual = body.get(item["path"]) if isinstance(body, dict) else None
        op = item["op"]
        if op == "truthy":
            return None if actual else "expected truthy " + item["path"]
        if op == "falsy":
            return None if not actual else "expected falsy " + item["path"]
        return None if compare(actual, op, item["value"]) else "bad " + item["path"]
    if kind == "field":
        found = any(obj.get(item["field"]) is not None for obj in nested_objects(body))
        return None if found else "missing field " + item["field"]
    if kind == "status_in":
        found = any(str(obj.get("status", "")).split(":")[0] in item["values"]
                    for obj in nested_objects(body) if "status" in obj)
        return None if found else "status not in " + str(item["values"])
    if kind in ("empty", "nonempty"):
        found = [obj[item["key"]] for obj in nested_objects(body) if item["key"] in obj]
        if not found:
            return "missing key " + item["key"]
        value = found[0]
        if kind == "empty":
            return None if not value else "expected empty " + item["key"]
        return None if value else "expected nonempty " + item["key"]
    if kind == "pair":
        found = list(pair_objects(body, item["source"], item["target"]))
        if not found:
            return "no relation for (%d,%d)" % (item["source"], item["target"])
        actual = found[0].get(item["field"])
        return None if compare(actual, item["op"], item["value"]) else (
            "%s=%r, expected %s %r" % (item["field"], actual, item["op"], item["value"]))
    return "unknown check kind " + kind


def http_json(base_url, method, path, payload, timeout):
    url = base_url.rstrip("/") + path
    data = json.dumps(payload).encode("utf-8") if payload is not None else None
    headers = {"Accept": "application/json"}
    if data is not None:
        headers["Content-Type"] = "application/json"
    request = urllib.request.Request(url, data=data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(request, timeout=timeout) as response:
            status = response.status
            raw = response.read().decode("utf-8", errors="replace")
    except urllib.error.HTTPError as exc:
        raw = exc.read().decode("utf-8", errors="replace")
        return {"status": exc.code, "ok": False, "body": None,
                "error": "HTTP %d" % exc.code, "raw": raw[:400]}
    except (urllib.error.URLError, TimeoutError, OSError) as exc:
        return {"status": None, "ok": False, "body": None,
                "error": "UNREACHABLE: " + str(exc), "raw": ""}
    try:
        body = json.loads(raw) if raw else None
    except ValueError:
        return {"status": status, "ok": False, "body": None,
                "error": "NON_JSON_RESPONSE", "raw": raw[:400]}
    return {"status": status, "ok": 200 <= status < 300, "body": body,
            "error": "", "raw": ""}


def run_plan(plans, base_url, timeout):
    for scenario in plans:
        verdict = "PASS"
        for step in scenario["steps"]:
            response = http_json(base_url, step["method"], step["path"],
                                 step["payload"], timeout)
            if not response["ok"]:
                status = "UNREACHABLE" if response["error"].startswith("UNREACHABLE") else "FAIL"
            else:
                problems = [problem for check in step["checks"]
                            if (problem := check_one(check, response["body"]))]
                status = "FAIL" if problems else "PASS"
            step.update({"status": status, "http_status": response["status"],
                         "error": response["error"], "problems": problems if response["ok"] else [],
                         "response": response["body"]})
            if status == "UNREACHABLE":
                verdict = "UNREACHABLE"
            elif status == "FAIL" and verdict != "UNREACHABLE":
                verdict = "FAIL"
        scenario["verdict"] = verdict
    return plans


def main(argv):
    parser = argparse.ArgumentParser(prog="civis_bdd_runner", description=__doc__,
                                     formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--feature", default=DEFAULT_FEATURE)
    parser.add_argument("--base-url", default=DEFAULT_BASE_URL)
    parser.add_argument("--tag", action="append", default=[], help="scenario tag; repeatable")
    parser.add_argument("--dry-run", action="store_true", help="parse and plan; no network")
    parser.add_argument("--timeout", type=float, default=3.0)
    parser.add_argument("--city-id", default="civis-mvp")
    parser.add_argument("--revision", type=int, default=0)
    parser.add_argument("--tick", type=int, default=0)
    args = parser.parse_args(argv)
    tags = {tag if tag.startswith("@") else "@" + tag for tag in args.tag}
    report = {"feature": args.feature, "base_url": args.base_url,
              "dry_run": args.dry_run, "tags": sorted(tags)}
    try:
        doc = parse_feature(args.feature)
        plans = plan_feature(doc, args, tags)
    except (OSError, ValueError) as exc:
        report.update({"error": "PLAN_ERROR: " + str(exc), "scenarios": []})
        print(json.dumps(report, indent=2, sort_keys=True))
        return 3
    report["scenario_source"] = doc["source"]
    report["scenarios"] = plans
    if args.dry_run:
        for scenario in plans:
            scenario["verdict"] = "PLANNED"
            for step in scenario["steps"]:
                step["status"] = "PLANNED"
    else:
        plans = run_plan(plans, args.base_url, args.timeout)
    counts = {name: sum(1 for scenario in plans if scenario["verdict"] == name)
              for name in ("PASS", "FAIL", "UNREACHABLE", "PLANNED")}
    report["summary"] = counts
    print(json.dumps(report, indent=2, sort_keys=True))
    if counts["UNREACHABLE"]:
        return 2
    if counts["FAIL"]:
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
