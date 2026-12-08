"""Small read-only-ish CLI client for GusCityMod's local telemetry API.

Standard library only. Endpoints are localhost-only and read-only except /api/speed.
"""
import argparse
import json
import sys
import urllib.error
import urllib.request

ENDPOINTS = [
    ("workplaces", "/api/workplaces"),
    ("utilities", "/api/utilities"),
    ("pollution", "/api/pollution"),
    ("education", "/api/education"),
    ("city-services", "/api/city-services"),
    ("affordability", "/api/affordability"),
    ("trade", "/api/trade"),
]

DEFAULT_BASE = "http://127.0.0.1:8642"
DEFAULT_TIMEOUT = 5.0

# Indirection so tests can monkeypatch without touching urllib globally.
urlopen = urllib.request.urlopen


def build_url(base, path):
    return base.rstrip("/") + path


def speed_payload(value):
    return {"speed": int(value)}


def speed_body(value):
    return json.dumps(speed_payload(value)).encode("utf-8")


def decode_json(raw):
    if isinstance(raw, (bytes, bytearray)):
        raw = raw.decode("utf-8")
    return json.loads(raw)


def _request(method, url, data=None, timeout=DEFAULT_TIMEOUT, headers=None):
    req = urllib.request.Request(url, data=data, method=method)
    if headers:
        for k, v in headers.items():
            req.add_header(k, v)
    if data is not None and "Content-Type" not in (headers or {}):
        req.add_header("Content-Type", "application/json")
    with urlopen(req, timeout=timeout) as resp:
        body = resp.read()
        status = getattr(resp, "status", None)
        if status is None:
            status = resp.getcode()
        return status, body


def fetch_endpoint(name, path, base, timeout):
    url = build_url(base, path)
    try:
        status, body = _request("GET", url, timeout=timeout)
    except urllib.error.HTTPError as e:
        return {"reachable": False, "status": e.code, "error": str(e)}
    except urllib.error.URLError as e:
        return {"reachable": False, "error": str(e.reason)}
    except Exception as e:  # pragma: no cover - defensive
        return {"reachable": False, "error": str(e)}
    if 200 <= status < 300:
        try:
            data = decode_json(body)
        except Exception:
            data = body.decode("utf-8", errors="replace")
        return {"reachable": True, "status": status, "data": data}
    return {"reachable": False, "status": status, "error": "HTTP %d" % status}


def cmd_endpoint(args, name, path):
    base = args.base
    timeout = args.timeout
    url = build_url(base, path)
    try:
        status, body = _request("GET", url, timeout=timeout)
    except urllib.error.HTTPError as e:
        print(json.dumps({"status": e.code, "body": e.read().decode("utf-8", errors="replace")}))
        return 3
    except urllib.error.URLError as e:
        print(json.dumps({"error": str(e.reason), "url": url}))
        return 2
    except Exception as e:
        print(json.dumps({"error": str(e), "url": url}))
        return 2
    if not (200 <= status < 300):
        print(json.dumps({"status": status, "body": body.decode("utf-8", errors="replace")}))
        return 3
    try:
        data = decode_json(body)
    except Exception:
        data = body.decode("utf-8", errors="replace")
    print(json.dumps({"status": status, "data": data}))
    return 0


def cmd_all(args):
    base = args.base
    timeout = args.timeout
    out = {}
    rc = 0
    for name, path in ENDPOINTS:
        url = build_url(base, path)
        try:
            status, body = _request("GET", url, timeout=timeout)
        except urllib.error.HTTPError as e:
            out[name] = {"error": "HTTP %d" % e.code, "status": e.code}
            rc = 3
            continue
        except urllib.error.URLError as e:
            out[name] = {"error": str(e.reason)}
            rc = 2
            continue
        except Exception as e:
            out[name] = {"error": str(e)}
            rc = 2
            continue
        if not (200 <= status < 300):
            out[name] = {"error": "HTTP %d" % status, "status": status}
            rc = 3
            continue
        try:
            out[name] = decode_json(body)
        except Exception:
            out[name] = body.decode("utf-8", errors="replace")
    print(json.dumps(out, indent=2))
    return rc


def cmd_probe(args):
    base = args.base
    timeout = args.timeout
    results = {}
    reachable_all = True
    http_error = False
    unreachable = False
    for name, path in ENDPOINTS:
        r = fetch_endpoint(name, path, base, timeout)
        results[name] = r
        if not r.get("reachable"):
            reachable_all = False
            if "status" in r and isinstance(r["status"], int):
                http_error = True
            else:
                unreachable = True
    out = {"base_url": base, "endpoints": results}
    print(json.dumps(out, indent=2))
    if http_error:
        return 3
    if unreachable or not reachable_all:
        return 2
    return 0


def cmd_speed(args):
    base = args.base
    timeout = args.timeout
    value = args.value
    if value not in (0, 1, 2, 3):
        print(json.dumps({"error": "speed value must be 0,1,2,3"}))
        return 3
    url = build_url(base, "/api/speed")
    data = speed_body(value)
    try:
        status, body = _request("POST", url, data=data, timeout=timeout)
    except urllib.error.HTTPError as e:
        print(json.dumps({"status": e.code, "body": e.read().decode("utf-8", errors="replace")}))
        return 3
    except urllib.error.URLError as e:
        print(json.dumps({"error": str(e.reason), "url": url}))
        return 2
    except Exception as e:
        print(json.dumps({"error": str(e), "url": url}))
        return 2
    if not (200 <= status < 300):
        print(json.dumps({"status": status, "body": body.decode("utf-8", errors="replace")}))
        return 3
    try:
        parsed = decode_json(body)
    except Exception:
        parsed = body.decode("utf-8", errors="replace")
    print(json.dumps({"status": status, "body": parsed}))
    return 0


def main(argv=None):
    parser = argparse.ArgumentParser(prog="gus", description="GusCityMod local telemetry API client")
    parser.add_argument("--base", default=DEFAULT_BASE, help="base URL (default %(default)s)")
    parser.add_argument("--timeout", type=float, default=DEFAULT_TIMEOUT, help="timeout seconds (default %(default)s)")
    sub = parser.add_subparsers(dest="command", required=True)

    for name, path in ENDPOINTS:
        sp = sub.add_parser(name, help="GET " + path)
        sp.set_defaults(func=lambda a, n=name, p=path: cmd_endpoint(a, n, p))

    sub.add_parser("all", help="fetch every GET endpoint").set_defaults(func=cmd_all)
    sub.add_parser("probe", help="probe every endpoint").set_defaults(func=cmd_probe)

    sp = sub.add_parser("speed", help="POST /api/speed")
    sp.add_argument("value", type=int, choices=[0, 1, 2, 3])
    sp.set_defaults(func=cmd_speed)

    args = parser.parse_args(argv)
    return args.func(args)


if __name__ == "__main__":
    sys.exit(main())

