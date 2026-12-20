"""Self-test for tools/civis_bdd_runner.py (sandbox-safe mock transport by default, or --live-http)."""

from __future__ import annotations

import argparse
import http.server
import io
import json
import pathlib
import socketserver
import threading
import tempfile
import urllib.error
import urllib.parse
from contextlib import redirect_stdout

import civis_bdd_runner as runner


class _MockState:
    revision = 0
    checksum = "deadbeef01234567"
    break_roundtrip = False


def _dispatch(method: str, path: str, body: dict) -> tuple[int, dict]:
    if method == "GET" and path == "/civis/health":
        return 200, {
            "ok": True,
            "mod": "WsiiCivis",
            "version": "0.1.0",
            "sim_ticks": 12,
            "mod_end_ticks": 24,
            "city_id": "civitas.p1:city/metropolis_under_strain",
            "state_checksum": _MockState.checksum,
        }
    if method == "GET" and path == "/civis/state":
        return 200, {
            "city_id": "civitas.p1:city/metropolis_under_strain",
            "current_tick": 12,
            "revision": _MockState.revision,
            "state_checksum": _MockState.checksum,
            "ledger_invariant_ok": True,
        }
    if method == "POST" and path in {"/civis/god", "/civis/command"}:
        if body.get("expected_revision") != _MockState.revision:
            return 400, {"status": "Rejected", "reason": "stale-revision"}
        _MockState.revision += 1
        return 200, {
            "status": "Accepted",
            "reason": "ok",
            "revision": _MockState.revision,
            "state_checksum": _MockState.checksum,
        }
    if method == "POST" and path == "/civis/save-roundtrip":
        after = "mismatch" if _MockState.break_roundtrip else _MockState.checksum
        match = after == _MockState.checksum
        return (200 if match else 500), {
            "ok": match,
            "checksum_before": _MockState.checksum,
            "checksum_after": after,
            "checksum_match": match,
        }
    return 404, {"error": "not-found"}


class _FakeResp:
    def __init__(self, status: int, body: bytes) -> None:
        self.status = status
        self._body = body

    def read(self) -> bytes:
        return self._body

    def __enter__(self) -> "_FakeResp":
        return self

    def __exit__(self, *args: object) -> bool:
        return False


def _mock_urlopen(req, timeout=None):  # noqa: ANN001
    parsed = urllib.parse.urlparse(req.full_url)
    if parsed.port == 1:
        raise urllib.error.URLError("connection refused")
    raw_body = req.data.decode("utf-8") if req.data else "{}"
    payload = json.loads(raw_body)
    code, resp_obj = _dispatch(req.get_method(), parsed.path, payload)
    encoded = json.dumps(resp_obj).encode("utf-8")
    if code >= 400:
        raise urllib.error.HTTPError(req.full_url, code, "error", {}, io.BytesIO(encoded))
    return _FakeResp(code, encoded)


class _MockHandler(http.server.BaseHTTPRequestHandler):
    def log_message(self, format: str, *args: object) -> None:  # noqa: A002
        return

    def _handle(self, method: str) -> None:
        length = int(self.headers.get("Content-Length", "0"))
        body = json.loads(self.rfile.read(length).decode("utf-8") or "{}") if length else {}
        code, payload = _dispatch(method, self.path, body)
        raw = json.dumps(payload).encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(raw)))
        self.end_headers()
        self.wfile.write(raw)

    def do_GET(self) -> None:  # noqa: N802
        self._handle("GET")

    def do_POST(self) -> None:  # noqa: N802
        self._handle("POST")


class _ReusableServer(socketserver.ThreadingMixIn, http.server.HTTPServer):
    daemon_threads = True


def _run_cli(args: list[str]) -> tuple[int, str]:
    buf = io.StringIO()
    with redirect_stdout(buf):
        rc = runner.main(args)
    return rc, buf.getvalue()


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--live-http", action="store_true", help="Bind a real localhost HTTP server instead of in-process urlopen stub")
    args = parser.parse_args(argv)

    server = None
    orig_urlopen = runner.urlopen
    try:
        if args.live_http:
            server = _ReusableServer(("127.0.0.1", 0), _MockHandler)
            port = server.server_address[1]
            threading.Thread(target=server.serve_forever, daemon=True).start()
            base = f"http://127.0.0.1:{port}"
        else:
            runner.urlopen = _mock_urlopen
            base = "http://127.0.0.1:8643"

        rc, _ = _run_cli(["--base-url", "http://127.0.0.1:1", "health"])
        assert rc == 2, f"expected rc=2 on unreachable bridge, got {rc}"
        print("ok   unreachable-health-rc = 2")

        rc, out = _run_cli(["--base-url", base, "health"])
        assert rc == 0 and '"ok": true' in out
        print("ok   health-rc = 0")

        rc, out = _run_cli(["--base-url", base, "state"])
        assert rc == 0 and '"ledger_invariant_ok": true' in out
        print("ok   state-rc = 0")

        rc, out = _run_cli(["--base-url", base, "run-slice0"])
        assert rc == 0 and "SLICE0-PASS" in out
        print("ok   run-slice0-rc = 0")

        rc, out = _run_cli(["--base-url", base, "run-slice1"])
        assert rc == 0 and "SLICE1-PASS" in out
        print("ok   run-slice1-rc = 0")

        rc, out = _run_cli(["--base-url", base, "run-slice2"])
        assert rc == 0 and "SLICE2-PASS" in out
        print("ok   run-slice2-rc = 0")

        rc, out = _run_cli(["--base-url", base, "run-slice3"])
        assert rc == 0 and "SLICE3-PASS" in out
        print("ok   run-slice3-rc = 0")

        rc, out = _run_cli(["--base-url", base, "run-slice4"])
        assert rc == 0 and "SLICE4-PASS" in out
        print("ok   run-slice4-rc = 0")

        with tempfile.NamedTemporaryFile("w", suffix=".json", delete=False) as tf:
            json.dump(
                {
                    "schema": "civitas.p1.command",
                    "version": 1,
                    "city_id": "civitas.p1:city/metropolis_under_strain",
                    "command_id": "cli-god-file-1",
                    "actor": {"kind": "god", "id": "test"},
                    "expected_revision": _MockState.revision,
                    "requested_tick": 12,
                    "type": "god.force_peace",
                    "payload": {"source_polity_id": 0, "target_polity_id": 1},
                },
                tf,
            )
            tf_path = tf.name
        try:
            rc, out = _run_cli(["--base-url", base, "god", tf_path])
            assert rc == 0 and '"status": "Accepted"' in out
            print("ok   god-file-rc = 0")
        finally:
            pathlib.Path(tf_path).unlink(missing_ok=True)

        _MockState.break_roundtrip = True
        rc, _ = _run_cli(["--base-url", base, "save-roundtrip"])
        assert rc == 3, f"expected rc=3 on checksum mismatch, got {rc}"
        print("ok   checksum-mismatch-rc = 3")
    finally:
        runner.urlopen = orig_urlopen
        if server is not None:
            server.shutdown()
            server.server_close()

    print("SELFTEST-PASS civis_bdd_runner health, state, god, run-slice0, and fault checks")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
