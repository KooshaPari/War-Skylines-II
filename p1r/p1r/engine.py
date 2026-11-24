"""P1-R engine: tick state, genesis, command admission.

This is the offline semantic prototype (P1-R), deliberately independent of
Cities: Skylines. It proves the connected rules before anything binds to the
game host (P1-H).
"""

from __future__ import annotations

from dataclasses import dataclass, field
from typing import Any

from . import commands as C
from .freight import FreightError, FreightService
from .inventory import Store
from .ledger import Ledger, Posting
from .profile import Profile
from .production import ProductionService

CITY_ID = "civitas.p1:city/metropolis_under_strain"


@dataclass
class ApplyOutcome:
    effects: dict[str, Any] = field(default_factory=dict)


class P1Engine:
    def __init__(self, profile: Profile, city_id: str = CITY_ID) -> None:
        self.profile = profile
        self.city_id = city_id
        self.tick = profile.raw.get("start_tick", 0)
        self.revision = 0
        self.doctrine = "civil_resilience"
        self.power_policy: dict[str, str] = {
            district_id: "balanced" for district_id in profile.districts
        }
        self.ledger = Ledger()
        self.store = Store(profile.goods)
        self.freight = FreightService(profile, self.store, self.ledger)
        self.production = ProductionService(profile, self.store, self.ledger)
        self.closed_edges: set[str] = set()
        self.events: list[dict[str, Any]] = []
        self._seen: dict[str, tuple[str, C.Result]] = {}
        self._history: list[dict[str, Any]] = []

    # -- construction ---------------------------------------------------

    @classmethod
    def from_profile(cls, profile: Profile | None = None) -> "P1Engine":
        profile = profile or Profile.load()
        engine = cls(profile)
        engine._apply_genesis()
        return engine

    def _apply_genesis(self) -> None:
        """Post opening equity and load opening stock exactly once."""
        for p in self.profile.genesis_postings:
            self.ledger.post(
                Posting(
                    owner_id=p.owner_id,
                    debit_account=p.debit_account,
                    credit_account=p.credit_account,
                    amount_minor=p.amount_minor,
                    memo="opening_genesis",
                    tick=self.tick,
                )
            )
        for lot in self.profile.opening_lots:
            self.store.add(
                owner_id=lot.owner_id,
                custodian_id=lot.custodian_id,
                location_id=lot.location_id,
                resource_id=lot.resource_id,
                quantity=lot.quantity,
                unit_cost_minor=lot.opening_unit_cost_minor,
                receipt_tick=self.tick,
                age_ticks=lot.age_ticks,
                warm_age_ticks=lot.warm_age_ticks,
            )

    # -- invariants -----------------------------------------------------

    def invariant_problems(self) -> list[str]:
        problems = list(self.ledger.check_balanced())
        for owner in self._ledger_owners():
            for account in ("escrow", "escrow/health"):
                held = self.ledger.balance(owner, account)
                if held < 0:
                    problems.append(f"{owner}.{account} escrow is negative: {held}")
        # Inventory asset value must equal the sum of lot values per owner.
        owners = {lot.owner_id for lot in self.store.lots}
        for owner in sorted(owners):
            # Work in progress is deliberately excluded: it has no lot yet.
            book = self.ledger.balance(owner, "inventory")
            actual = self.store.value_minor(owner)
            if book != actual:
                problems.append(
                    f"{owner}: inventory account {book} != lot value {actual}"
                )
        return problems

    def _ledger_owners(self) -> set[str]:
        return {owner for owner, _account in self.ledger._balances}

    # -- command admission ----------------------------------------------

    def admit(self, command: dict[str, Any]) -> C.Result:
        """Validate and, if acceptable, apply a command exactly once."""
        problem = C.shape_problem(command)
        if problem:
            return self._result(None, C.REJECTED, C.INVALID_COMMAND, problem)

        command_id = command["command_id"]
        if command["version"] != C.PROTOCOL_VERSION:
            return self._result(
                command_id, C.REJECTED, C.UNSUPPORTED_VERSION,
                f"version {command['version']} is not {C.PROTOCOL_VERSION}",
            )
        if command["city_id"] != self.city_id:
            return self._result(command_id, C.REJECTED, C.CITY_MISMATCH, "different city")

        fingerprint = C.canonical(command)
        seen = self._seen.get(command_id)
        if seen is not None:
            original_fingerprint, original_result = seen
            if original_fingerprint == fingerprint:
                return original_result
            return self._result(
                command_id, C.REJECTED, C.COMMAND_ID_CONFLICT,
                "command id reused with a different payload",
            )

        if command["requested_tick"] < self.tick:
            return self._result(
                command_id, C.REJECTED, C.PAST_TICK,
                f"requested tick {command['requested_tick']} precedes {self.tick}",
            )
        if command["expected_revision"] != self.revision:
            return self._result(
                command_id, C.REJECTED, C.STALE_REVISION,
                f"expected revision {command['expected_revision']}, current {self.revision}",
            )

        command_type = command["type"]
        if command_type not in C.IMPLEMENTED_TYPES:
            return self._result(
                command_id, C.UNSUPPORTED, C.UNKNOWN_REFERENCE,
                f"command type {command_type} is not implemented in P1-R yet",
            )
        payload_error = C.payload_problem(command_type, command["payload"])
        if payload_error:
            return self._result(command_id, C.REJECTED, C.INVALID_COMMAND, payload_error)

        try:
            outcome = self._apply(command_type, command["payload"])
        except C.CommandRejected as rejection:
            return self._result(
                command_id, C.REJECTED, rejection.code, rejection.detail
            )
        self.revision += 1
        result = self._result(
            command_id, C.ACCEPTED, C.OK, "", effects=outcome.effects
        )
        self._seen[command_id] = (fingerprint, result)
        self._history.append(
            {
                "tick": self.tick,
                "revision": self.revision,
                "command_id": command_id,
                "type": command_type,
                "actor": command["actor"],
                "payload": command["payload"],
            }
        )
        return result

    def _apply(self, command_type: str, payload: dict[str, Any]) -> ApplyOutcome:
        if command_type == "set_doctrine":
            previous = self.doctrine
            self.doctrine = payload["doctrine_id"]
            return ApplyOutcome({"doctrine": {"from": previous, "to": self.doctrine}})
        if command_type == "set_power_priority":
            district = payload["district_id"]
            if district not in self.profile.districts:
                raise ValueError(f"unknown district {district}")
            previous = self.power_policy[district]
            self.power_policy[district] = payload["policy"]
            return ApplyOutcome(
                {"power_policy": {"district": district, "from": previous, "to": payload["policy"]}}
            )
        if command_type == "dispatch_shipment":
            try:
                shipment = self.freight.dispatch(
                    contract_id=payload["contract_id"],
                    vehicle_id=payload["vehicle_id"],
                    route_id=payload["route_id"],
                    quantity=payload["quantity"],
                    tick=self.tick,
                    closed_edges=self.closed_edges,
                )
            except FreightError as exc:
                raise C.CommandRejected(exc.code, exc.detail) from exc
            return ApplyOutcome(
                {
                    "shipment": {
                        "id": shipment.id,
                        "vehicle": shipment.vehicle_id,
                        "driver": shipment.driver_id,
                        "quantity": shipment.quantity,
                        "escrow_minor": shipment.escrow_minor,
                        "path": shipment.edge_path,
                        "remaining_ticks": shipment.remaining_ticks,
                    }
                }
            )
        if command_type == "cancel_shipment":
            try:
                shipment = self.freight.cancel(payload["shipment_id"], self.tick)
            except FreightError as exc:
                raise C.CommandRejected(exc.code, exc.detail) from exc
            return ApplyOutcome({"cancelled": shipment.id})
        if command_type == "reroute_shipment":
            try:
                shipment = self.freight.reroute(
                    payload["shipment_id"],
                    payload["route_id"],
                    closed_edges=self.closed_edges,
                    tick=self.tick,
                )
            except FreightError as exc:
                raise C.CommandRejected(exc.code, exc.detail) from exc
            return ApplyOutcome(
                {
                    "shipment": {
                        "id": shipment.id,
                        "path": shipment.edge_path,
                        "escrow_minor": shipment.escrow_minor,
                    }
                }
            )
        raise ValueError(f"unhandled command {command_type}")

    def _result(
        self,
        command_id: str | None,
        status: str,
        code: str,
        detail: str,
        effects: dict[str, Any] | None = None,
    ) -> C.Result:
        return C.Result(
            city_id=self.city_id,
            command_id=command_id,
            status=status,
            code=code,
            detail=detail,
            revision=self.revision,
            effects=effects or {},
        )

    # -- time -----------------------------------------------------------

    def advance(self, ticks: int = 1, closures: dict[int, set[str]] | None = None) -> None:
        for _ in range(ticks):
            self.tick += 1
            self.revision += 1
            self.closed_edges = set((closures or {}).get(self.tick, set()))
            self.events.extend(self.freight.advance_tick(self.tick, self.closed_edges))
            self.events.extend(self.production.advance_tick(self.tick))

    @property
    def history(self) -> tuple[dict[str, Any], ...]:
        return tuple(self._history)

    def snapshot(self) -> dict[str, Any]:
        return {
            "city_id": self.city_id,
            "tick": self.tick,
            "revision": self.revision,
            "doctrine": self.doctrine,
            "power_policy": dict(self.power_policy),
            "ledger": self.ledger.snapshot(),
            "inventory": self.store.snapshot(),
            "commands": [h["command_id"] for h in self._history],
        }
