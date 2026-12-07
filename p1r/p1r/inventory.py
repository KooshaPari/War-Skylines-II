"""Physical inventory: FIFO lots, storage classes, capacity and spoilage.

Rules implemented here come from the P1 profile and spec:
- FIFO consumption ordered by receipt tick then stable lot id.
- Storage class compatibility per location and per vehicle.
- Medicine cold-chain damage after two consecutive warm hours, then 10% per hour.
- Food expires at 168 hours, then 5% per hour.
"""

from __future__ import annotations

import math
from dataclasses import dataclass, field

from .profile import Good

FOOD_EXPIRY_TICKS = 168
FOOD_LOSS_BP = 500
COLD_GRACE_TICKS = 2
COLD_LOSS_BP = 1000

# Storage classes that may share a slot family.
CLASS_SLOT = {
    "dry": "dry",
    "protected electronics": "dry",
    "construction": "dry",
    "heavy": "dry",
    "salvage": "dry",
    "fuel": "fuel",
    "segregated chemical": "chemical",
    "controlled": "controlled",
    "cold": "cold",
}


class InventoryError(ValueError):
    pass


@dataclass
class Lot:
    id: str
    owner_id: str
    custodian_id: str
    location_id: str
    resource_id: str
    quantity: int
    unit_cost_minor: int
    receipt_tick: int = 0
    reserved: int = 0
    age_ticks: int = 0
    warm_age_ticks: int = 0

    @property
    def available(self) -> int:
        return self.quantity - self.reserved

    def mass_kg(self, goods: dict[str, Good]) -> int:
        return self.quantity * goods[self.resource_id].mass_kg

    def value_minor(self) -> int:
        return self.quantity * self.unit_cost_minor


@dataclass
class LocationCapacity:
    """Declared capacity per location: total mass plus per-slot limits."""

    total_kg: int
    slot_kg: dict[str, int] = field(default_factory=dict)

    def limit_for(self, storage_class: str) -> int | None:
        slot = CLASS_SLOT.get(storage_class)
        if slot is None:
            return None
        return self.slot_kg.get(slot)


class Store:
    def __init__(self, goods: dict[str, Good]) -> None:
        self.goods = goods
        self.lots: list[Lot] = []
        self._seq = 0

    # -- adding ---------------------------------------------------------

    def add(
        self,
        *,
        owner_id: str,
        custodian_id: str,
        location_id: str,
        resource_id: str,
        quantity: int,
        unit_cost_minor: int,
        receipt_tick: int,
        age_ticks: int = 0,
        warm_age_ticks: int = 0,
    ) -> Lot:
        if quantity < 0:
            raise InventoryError("negative quantity")
        if resource_id not in self.goods:
            raise InventoryError(f"unknown resource {resource_id}")
        self._seq += 1
        lot = Lot(
            id=f"lot/{self._seq:05d}",
            owner_id=owner_id,
            custodian_id=custodian_id,
            location_id=location_id,
            resource_id=resource_id,
            quantity=quantity,
            unit_cost_minor=unit_cost_minor,
            receipt_tick=receipt_tick,
            age_ticks=age_ticks,
            warm_age_ticks=warm_age_ticks,
        )
        self.lots.append(lot)
        return lot

    # -- queries --------------------------------------------------------

    def available(
        self,
        resource_id: str,
        *,
        owner_id: str | None = None,
        location_id: str | None = None,
    ) -> int:
        return sum(
            lot.available
            for lot in self._matching(resource_id, owner_id, location_id)
        )

    def total(self, resource_id: str, location_id: str | None = None) -> int:
        return sum(
            lot.quantity
            for lot in self._matching(resource_id, None, location_id)
        )

    def value_minor(self, owner_id: str) -> int:
        return sum(lot.value_minor() for lot in self.lots if lot.owner_id == owner_id)

    def _matching(
        self,
        resource_id: str,
        owner_id: str | None = None,
        location_id: str | None = None,
    ) -> list[Lot]:
        return [
            lot
            for lot in self.lots
            if lot.resource_id == resource_id
            and lot.quantity > 0
            and (owner_id is None or lot.owner_id == owner_id)
            and (location_id is None or lot.location_id == location_id)
        ]

    def fifo_order(self, resource_id: str, **kw) -> list[Lot]:
        return sorted(
            self._matching(resource_id, kw.get("owner_id"), kw.get("location_id")),
            key=lambda l: (l.receipt_tick, l.id),
        )

    # -- capacity -------------------------------------------------------

    def mass_used_kg(self, location_id: str) -> int:
        return sum(
            lot.mass_kg(self.goods)
            for lot in self.lots
            if lot.location_id == location_id and lot.quantity > 0
        )

    def slot_used_kg(self, location_id: str, storage_class: str) -> int:
        slot = CLASS_SLOT.get(storage_class)
        return sum(
            lot.mass_kg(self.goods)
            for lot in self.lots
            if lot.location_id == location_id
            and lot.quantity > 0
            and CLASS_SLOT.get(self.goods[lot.resource_id].storage_class) == slot
        )

    def can_accept(
        self,
        capacity: LocationCapacity,
        location_id: str,
        resource_id: str,
        quantity: int,
    ) -> tuple[bool, str]:
        good = self.goods[resource_id]
        added = good.mass_kg * quantity
        if self.mass_used_kg(location_id) + added > capacity.total_kg:
            return False, "mass capacity exceeded"
        slot_limit = capacity.limit_for(good.storage_class)
        if slot_limit is not None:
            used = self.slot_used_kg(location_id, good.storage_class)
            if used + added > slot_limit:
                return False, f"{good.storage_class} slot capacity exceeded"
        return True, ""

    # -- consumption ----------------------------------------------------

    def consume(
        self,
        resource_id: str,
        quantity: int,
        *,
        owner_id: str | None = None,
        location_id: str | None = None,
    ) -> tuple[int, list[tuple[Lot, int]]]:
        """Consume FIFO. Returns (cost_minor, [(lot, qty), ...])."""
        if quantity <= 0:
            raise InventoryError("consume quantity must be positive")
        order = self.fifo_order(resource_id, owner_id=owner_id, location_id=location_id)
        remaining = quantity
        cost = 0
        taken: list[tuple[Lot, int]] = []
        for lot in order:
            if remaining == 0:
                break
            take = min(lot.available, remaining)
            if take <= 0:
                continue
            lot.quantity -= take
            cost += take * lot.unit_cost_minor
            remaining -= take
            taken.append((lot, take))
        if remaining:
            # Roll back a partial consumption so callers never see half an action.
            for lot, take in taken:
                lot.quantity += take
            raise InventoryError(
                f"insufficient {resource_id}: short by {remaining} units"
            )
        self.lots = [lot for lot in self.lots if lot.quantity > 0 or lot.reserved > 0]
        return cost, taken

    # -- spoilage -------------------------------------------------------

    def advance_spoilage(
        self,
        tick: int,
        cold_available: dict[str, bool],
    ) -> list[tuple[str, str, int, str]]:
        """Apply one tick of perishable handling.

        ``cold_available`` maps location_id to whether cold storage is working here.
        Returns loss records ``(lot_id, resource_id, units_lost, reason)``.
        """
        losses: list[tuple[str, str, int, str]] = []
        for lot in self.lots:
            if lot.quantity <= 0:
                continue
            good = self.goods[lot.resource_id]
            lot.age_ticks += 1
            if good.storage_class == "cold":
                if cold_available.get(lot.location_id, False):
                    lot.warm_age_ticks = 0
                else:
                    lot.warm_age_ticks += 1
                    if lot.warm_age_ticks > COLD_GRACE_TICKS:
                        lost = math.ceil(lot.quantity * COLD_LOSS_BP / 10_000)
                        lost = min(lost, lot.quantity)
                        if lost:
                            lot.quantity -= lost
                            losses.append((lot.id, lot.resource_id, lost, "cold_chain"))
            if lot.resource_id == "food" and lot.age_ticks > FOOD_EXPIRY_TICKS:
                lost = math.ceil(lot.quantity * FOOD_LOSS_BP / 10_000)
                lost = min(lost, lot.quantity)
                if lost:
                    lot.quantity -= lost
                    losses.append((lot.id, lot.resource_id, lost, "expiry"))
        self.lots = [lot for lot in self.lots if lot.quantity > 0 or lot.reserved > 0]
        return losses

    def snapshot(self) -> list[dict]:
        return [
            {
                "id": lot.id,
                "owner": lot.owner_id,
                "custodian": lot.custodian_id,
                "location": lot.location_id,
                "resource": lot.resource_id,
                "quantity": lot.quantity,
                "reserved": lot.reserved,
                "unit_cost_minor": lot.unit_cost_minor,
                "receipt_tick": lot.receipt_tick,
                "age_ticks": lot.age_ticks,
                "warm_age_ticks": lot.warm_age_ticks,
            }
            for lot in self.lots
        ]
