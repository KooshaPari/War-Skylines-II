r"""Self-test for tools/civis_bdd_runner.py.

Starts a stub CivisTestBridgeSystem on a random localhost port, runs the real
CLI against it, and proves the dry-run, tag filter, JSON report, PASS/FAIL and
UNREACHABLE exit-code distinctions. No game process is launched.

Run: python3 tools/selftest-civis-bdd.py
Exit: 0 all checks pass, 1 a check failed.
"""
import copy
import http.server
import json
import os
import subprocess
import sys
import tempfile
import threading

HERE = os.path.dirname(os.path.abspath(__file__))
RUNNER = os.path.join(HERE, "civis_bdd_runner.py")

FAILS = []

FEATURE = """@smoke @slice-1
Feature: BDD runner stub contract
  Scenario: health and state
    Given a running CS2 map with Player Main City (polity_id 0) at tile (11,11)
    Then pairwise DiplomaticRelation between polity 0 and polity 1 remains "Cooperative" with standing 0
    And the Ledger invariant holds with per-owner zero-sum and book-to-lot inventory equality

  @smoke @slice-1
  Scenario: WorldBox commands
    When Player invokes GodCommand "WhisperOfWar" with source_polity_id 1 and target_polity_id 2
    Then pairwise DiplomaticRelation (1,2) transitions to "ActiveConflict" with casus_belli "GodIntervention"
    When Player invokes GodCommand "ForcePeace" with source_polity_id 1 and target_polity_id 2
    Then pairwise DiplomaticRelation (1,2) transitions to "Cooperative" with standing >= 200
    And saving and reloading the ".cok" save preserves all Polity, BaseSite, and DiplomaticRelation states

  @smoke @slice-2
  Scenario: simulation advance
    When the simulation advances 10 in-game minutes with AI Autonomy enabled
    Then zero wave-timer or countdown spawn events occur
"""


def check(name, actual, expected):
    if actual == expected:
        print("ok   " + name + " = " + repr(actual))
    else:
        print("FAIL " + name + " expected=" + repr(expected) + " actual=" + repr(actual))
        FAILS.append(name)


def base_state():
    return {
        "polities": [],
        "diplomatic_relations": [
            {"source_polity_id": 0, "target_polity_id": 1,
             "state": "Cooperative", "standing": 0},
            {"source_polity_id": 1, "target_polity_id": 2,
             "state": "Neutral", "standing": 0},
        ],
        "convoys": [{"id": 1}],
        "combat_damage_events": [],
        "wave_timer_events": [],
        "unhandled_exceptions": [],
        "ledger_invariant_ok": True,
        "state_checksum": "stub-checksum",
        "match_end_screen": False,
        "soak_bounded": True,
        "find_it_installed": False,
    }


def set_relation(snapshot, source, target, **fields):
    for relation in snapshot["diplomatic_relations"]:
        if relation["source_polity_id"] == source and relation["target_polity_id"] == target:
            relation.update(fields)
            return True
    return False


class StubHandler(http.server.BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def log_message(self, fmt, *args):
        pass

    def reply(self, body, status=200):
        raw = json.dumps(body).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(raw)))
        self.end_headers()
        self.wfile.write(raw)

    def do_GET(self):
        if self.path == "/civis/health":
            self.reply({"mod_version": "stub-1.0", "tick": 7, "save_name": "stub.cok"})
            return
        if self.path == "/civis/state":
            self.reply(self.server.state)
            return
        self.reply({"error": "not found"}, 404)

    def do_POST(self):
        size = int(self.headers.get("Content-Length", "0"))
        raw = self.rfile.read(size)
        self.server.requests.append((self.path, json.loads(raw) if raw else None))
        if self.path in ("/civis/god", "/civis/command"):
            kind = (json.loads(raw).get("type", "") if raw else "")
            if "whisper_of_war" in kind:
                set_relation(self.server.state, 1, 2, state="ActiveConflict",
                             casus_belli="GodIntervention")
                reply = {"status": "Accepted",
                         "diplomatic_relations": self.server.state["diplomatic_relations"]}
            elif "force_peace" in kind:
                set_relation(self.server.state, 1, 2, state="Cooperative", standing=250)
                reply = {"status": "Accepted",
                         "diplomatic_relations": self.server.state["diplomatic_relations"]}
            else:
                reply = {"status": "Accepted", "command_id": "stub"}
            self.reply(reply)
            return
        if self.path == "/civis/sim/speed":
            self.reply({"ok": True, "ticks": 600})
            return
        if self.path == "/civis/save-roundtrip":
            self.reply({"checksum_match": True, "post_load_validation": "ok"})
            return
        self.reply({"error": "not found"}, 404)


class StubServer(http.server.ThreadingHTTPServer):
    daemon_threads = True


def cli(args):
    proc = subprocess.run([sys.executable, RUNNER] + args, capture_output=True,
                          text=True, timeout=30)
    try:
        report = json.loads(proc.stdout)
    except ValueError:
        report = {"parse_error": proc.stdout[:200], "stderr": proc.stderr[:200]}
    return proc.returncode, report


def main():
    work = tempfile.mkdtemp(prefix="civis-bdd-selftest-")
    feature = os.path.join(work, "stub.feature")
    with open(feature, "w", encoding="utf-8") as fh:
        fh.write(FEATURE)
    document = None
    try:
        document = parse_only(feature)
    except Exception as exc:  # noqa: BLE001
        check("parse-feature", "EXC " + str(exc), "ok")
    if document is not None:
        check("parse-scenario-count", len(document["scenarios"]), 3)
        check("parse-tag-set", document["scenarios"][1]["tags"], ["@smoke", "@slice-1"])

    server = StubServer(("127.0.0.1", 0), StubHandler)
    server.state = base_state()
    server.requests = []
    thread = threading.Thread(target=server.serve_forever, daemon=True)
    thread.start()
    base_url = "http://127.0.0.1:%d" % server.server_address[1]
    try:
        rc, report = cli(["--feature", feature, "--base-url", base_url, "--dry-run"])
        check("dry-run-exit", rc, 0)
        check("dry-run-summary", report.get("summary", {}).get("PLANNED"), 3)
        check("dry-run-made-no-requests", len(server.requests), 0)
        check("dry-run-plans-are-json", report.get("dry_run"), True)

        rc, report = cli(["--feature", feature, "--base-url", base_url, "--tag", "slice-1"])
        check("tag-filter-exit", rc, 0)
        check("tag-filter-scenarios", len(report.get("scenarios", [])), 2)
        check("tag-filter-summary-pass", report.get("summary", {}).get("PASS"), 2)

        server.state = copy.deepcopy(base_state())
        server.requests = []
        rc, report = cli(["--feature", feature, "--base-url", base_url])
        check("live-exit", rc, 0)
        check("live-summary-pass", report.get("summary", {}).get("PASS"), 3)
        check("live-steps-called", len(server.requests) > 0, True)
        path_set = {path for path, _ in server.requests}
        check("live-uses-god-route", "/civis/god" in path_set, True)
        check("live-uses-sim-route", "/civis/sim/speed" in path_set, True)

        rc, report = cli(["--feature", feature, "--base-url", "http://127.0.0.1:1"])
        check("unreachable-exit", rc, 2)
        check("unreachable-summary", report.get("summary", {}).get("UNREACHABLE"), 3)
        first_step = report.get("scenarios", [{}])[0].get("steps", [{}])[0]
        check("unreachable-labelled", str(first_step.get("status")), "UNREACHABLE")

        rc, report = cli(["--feature", feature, "--base-url", base_url + "/bad-prefix"])
        check("http-failure-exit", rc, 1)
        check("http-failure-summary", report.get("summary", {}).get("FAIL"), 3)
        first_step = report.get("scenarios", [{}])[0].get("steps", [{}])[0]
        check("http-failure-labelled", str(first_step.get("status")), "FAIL")
        check("http-failure-not-unreachable", first_step.get("error", "").startswith("UNREACHABLE"), False)
    finally:
        server.shutdown()
        server.server_close()
        thread.join(timeout=5)

    if FAILS:
        print("SELFTEST-FAIL " + str(len(FAILS)) + " check(s): " + ", ".join(FAILS))
        return 1
    print("SELFTEST-PASS civis_bdd_runner parse, tags, JSON report, FAIL/UNREACHABLE gates")
    return 0


def parse_only(path):
    sys.path.insert(0, HERE)
    import civis_bdd_runner as runner
    return runner.parse_feature(path)


if __name__ == "__main__":
    sys.exit(main())
