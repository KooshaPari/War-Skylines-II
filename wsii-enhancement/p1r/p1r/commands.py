"""P1 command envelopes and results, matching p1-protocol-v1.schema.json.

Only the parts the engine currently enforces are modelled here. The schema file
remains the authority; this module keeps the envelope shape and rejection codes
byte-compatible with it.
"""

from __future__ import annotations

import json
from dataclasses import dataclass, field
from typing import Any

COMMAND_SCHEMA = "civitas.p1.command"
RESULT_SCHEMA = "civitas.p1.result"
PROTOCOL_VERSION = 1

ACCEPTED = "accepted"
REJECTED = "rejected"
UNSUPPORTED = "unsupported"
UNCERTAIN = "uncertain"

OK = "ok"
INVALID_COMMAND = "invalid_command"
UNSUPPORTED_VERSION = "unsupported_version"
CITY_MISMATCH = "city_mismatch"
COMMAND_ID_CONFLICT = "command_id_conflict"
STALE_REVISION = "stale_revision"
PAST_TICK = "past_tick"
UNKNOWN_REFERENCE = "unknown_reference"

REQUIRED_COMMAND_KEYS = {
    "schema",
    "version",
    "city_id",
    "command_id",
    "actor",
    "expected_revision",
    "requested_tick",
    "type",
    "payload",
}

# Command types implemented so far. Everything else is rejected as unsupported
# rather than silently ignored.
IMPLEMENTED_TYPES = {
    "set_doctrine",
    "set_power_priority",
    "dispatch_shipment",
    "cancel_shipment",
    "reroute_shipment",
}


class CommandRejected(Exception):
    """Raised by handlers to reject a well-formed command with a protocol code."""

    def __init__(self, code: str, detail: str) -> None:
        super().__init__(detail)
        self.code = code
        self.detail = detail


def canonical(payload: Any) -> str:
    """Stable serialisation used for command-idempotency comparison."""
    return json.dumps(payload, sort_keys=True, separators=(",", ":"), ensure_ascii=True)


@dataclass(frozen=True)
class Result:
    city_id: str | None
    command_id: str | None
    status: str
    code: str
    detail: str = ""
    revision: int = 0
    effects: dict[str, Any] = field(default_factory=dict)

    def to_dict(self) -> dict[str, Any]:
        return {
            "schema": RESULT_SCHEMA,
            "version": PROTOCOL_VERSION,
            "city_id": self.city_id,
            "command_id": self.command_id,
            "status": self.status,
            "code": self.code,
            "detail": self.detail,
            "revision": self.revision,
            "effects": self.effects,
        }


def shape_problem(command: Any) -> str:
    """Return a description of why a command envelope is malformed, or ''."""
    if not isinstance(command, dict):
        return "command must be an object"
    missing = REQUIRED_COMMAND_KEYS - set(command)
    if missing:
        return f"missing keys: {sorted(missing)}"
    extra = set(command) - REQUIRED_COMMAND_KEYS
    if extra:
        return f"unexpected keys: {sorted(extra)}"
    if command["schema"] != COMMAND_SCHEMA:
        return f"schema must be {COMMAND_SCHEMA}"
    if not isinstance(command["payload"], dict):
        return "payload must be an object"
    actor = command["actor"]
    if not isinstance(actor, dict) or set(actor) != {"kind", "id"}:
        return "actor must be {kind, id}"
    if actor["kind"] not in {"player", "delegate"}:
        return "actor.kind must be player or delegate"
    if not isinstance(command["expected_revision"], int) or command["expected_revision"] < 0:
        return "expected_revision must be a non-negative integer"
    if not isinstance(command["requested_tick"], int) or command["requested_tick"] < 0:
        return "requested_tick must be a non-negative integer"
    return ""


@dataclass(frozen=True)
class PayloadRules:
    """Per-type payload validation."""

    required: dict[str, type]
    enums: dict[str, set[Any]] = field(default_factory=dict)


PAYLOAD_RULES: dict[str, PayloadRules] = {
    "set_doctrine": PayloadRules(
        required={"doctrine_id": str},
        enums={
            "doctrine_id": {
                "civil_resilience",
                "domestic_restoration",
                "external_mutual_aid",
            }
        },
    ),
    "set_power_priority": PayloadRules(
        required={"district_id": str, "policy": str},
        enums={"policy": {"balanced", "critical_first"}},
    ),
    "dispatch_shipment": PayloadRules(
        required={"contract_id": str, "vehicle_id": str, "route_id": str, "quantity": int}
    ),
    "cancel_shipment": PayloadRules(required={"shipment_id": str}),
    "reroute_shipment": PayloadRules(required={"shipment_id": str, "route_id": str}),
}


def payload_problem(command_type: str, payload: dict[str, Any]) -> str:
    rules = PAYLOAD_RULES.get(command_type)
    if rules is None:
        return ""  # unsupported type is handled earlier
    for key, expected in rules.required.items():
        if key not in payload:
            return f"payload missing {key}"
        if not isinstance(payload[key], expected):
            return f"payload {key} must be {expected.__name__}"
    for key, allowed in rules.enums.items():
        if payload.get(key) not in allowed:
            return f"payload {key} must be one of {sorted(allowed)}"
    extra = set(payload) - set(rules.required)
    if extra:
        return f"payload has unexpected keys: {sorted(extra)}"
    return ""
