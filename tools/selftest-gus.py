r"""Self-test for tools/gus.py: URL building, JSON decode, unreachable path exit 2, speed payload shape.

Run: py tools\selftest-gus.py
Exit: 0 all checks pass, 1 a check failed.
"""
import io
import json
import os
import sys
import urllib.error

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(HERE)
sys.path.insert(0, HERE)

import gus  # noqa: E402

FAILS = []


def check(name, actual, expected):
    if actual == expected:
        print("ok   " + name + " = " + repr(actual))
    else:
        print("FAIL " + name + " expected=" + repr(expected) + " actual=" + repr(actual))
        FAILS.append(name)


def fake_response(status=200, body=b"{}"):
    class R:
        def __init__(self):
            self.status = status
            self._body = body

        def read(self):
            return self._body

        def getcode(self):
            return self.status

        def __enter__(self):
            return self

        def __exit__(self, *a):
            return False

    return R()


# URL building
check("build-url-trailing-slash", gus.build_url("http://127.0.0.1:8642/", "/api/workplaces"),
      "http://127.0.0.1:8642/api/workplaces")
check("build-url-no-slash", gus.build_url("http://127.0.0.1:8642", "/api/trade"),
      "http://127.0.0.1:8642/api/trade")
check("build-url-custom-base", gus.build_url("http://localhost:9000", "/api/speed"),
      "http://localhost:9000/api/speed")

# JSON decode of canned response
canned = b'{"workplaces": [{"name": "A", "jobs": 12}]}'
obj = gus.decode_json(canned)
check("decode-json-bytes", obj, {"workplaces": [{"name": "A", "jobs": 12}]})
check("decode-json-str", gus.decode_json('{"x": 5}'), {"x": 5})

# Speed payload shape
check("speed-payload-0", gus.speed_payload(0), {"speed": 0})
check("speed-payload-3", gus.speed_payload(3), {"speed": 3})
check("speed-body-shape", gus.speed_body(2), b'{"speed": 2}')

# Unreachable path returns exit 2 (via fetch_endpoint + cmd_probe)
class Args:
    base = "http://127.0.0.1:8642"
    timeout = 0.1


def unreachable_urlopen(req, timeout=None):
    raise urllib.error.URLError("connection refused")


gus.urlopen = unreachable_urlopen
r = gus.fetch_endpoint("workplaces", "/api/workplaces", "http://127.0.0.1:8642", 0.1)
check("fetch-unreachable-reachable", r.get("reachable"), False)
check("fetch-unreachable-has-error", "error" in r, True)

# cmd_probe must not raise and must return 2
probe_rc = gus.cmd_probe(Args())
check("probe-unreachable-rc", probe_rc, 2)

# Speed POST on unreachable returns 2
def unreachable_speed():
    return gus.cmd_speed(type("A", (), {"base": "http://127.0.0.1:8642", "timeout": 0.1, "value": 1})())

gus.urlopen = unreachable_urlopen
check("speed-unreachable-rc", unreachable_speed(), 2)

# HTTP error path returns 3
def http_error_urlopen(req, timeout=None):
    raise urllib.error.HTTPError(req.full_url, 500, "boom", {}, io.BytesIO(b"err"))


gus.urlopen = http_error_urlopen
check("endpoint-http-error-rc", gus.cmd_endpoint(type("A", (), {"base": "http://127.0.0.1:8642", "timeout": 0.1}), "workplaces", "/api/workplaces"), 3)

# Restore
gus.urlopen = __import__("urllib.request", fromlist=["urlopen"]).urlopen

# Speed payload delivered over the wire shape check
captured = {}


def capturing_urlopen(req, timeout=None):
    captured["method"] = req.get_method()
    captured["data"] = req.data
    captured["content_type"] = req.get_header("Content-type")
    return fake_response(200, b'{"ok": true}')


gus.urlopen = capturing_urlopen
rc = gus.cmd_speed(type("A", (), {"base": "http://127.0.0.1:8642", "timeout": 0.1, "value": 2})())
check("speed-ok-rc", rc, 0)
check("speed-method", captured.get("method"), "POST")
check("speed-body-sent", json.loads(captured.get("data")), {"speed": 2})
check("speed-content-type", captured.get("content_type"), "application/json")

gus.urlopen = __import__("urllib.request", fromlist=["urlopen"]).urlopen


def main():
    if FAILS:
        print("SELFTEST-FAIL " + str(len(FAILS)) + " check(s): " + ", ".join(FAILS))
        return 1
    print("SELFTEST-PASS gus url building, json decode, unreachable exit 2, speed payload")
    return 0


if __name__ == "__main__":
    sys.exit(main())
