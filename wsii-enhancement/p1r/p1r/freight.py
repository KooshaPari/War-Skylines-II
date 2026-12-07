"""Freight: contracts, vehicles, drivers, routes, transit custody.

Implements the transport rules from the P1 spec:

- One driver per travelling vehicle, one fuel unit per route edge departure.
- A quote reserves handling, planned fuel and planned driver hours before dispatch.
- Cargo leaves source availability into shipment custody and is credited at the
  destination exactly once.
- A closure holds the shipment at its last safe node and stops its travel clock.
- No teleporting: a vehicle must actually travel from where it is.
"""

from __future__ import annotations

import heapq
from dataclasses import dataclass, field
from typing import Any

from .inventory import Store
from .ledger import CASH, ESCROW, EXPENSE, INVENTORY, REVENUE, Ledger, Posting
from .profile import Profile

DISPATCHED = "dispatched"
HELD = "held"
DELIVERED = "delivered"
RETURNING = "returning"
RETURNED = "returned"
CANCELLED = "cancelled"

HEAVY = "heavy"
LIGHT = "light"

# Map route graph nodes to inventory locations.
NODE_LOCATION = {
    "port": "port_warehouse",
    "north_warehouse": "warehouse_north",
    "south_warehouse": "warehouse_south",
    "industrial_warehouse": "industrial_warehouse",
    "north": "district_north",
    "south": "district_south",
}

HEAVY_CAPACITY_KG = 1_000
LIGHT_CAPACITY_KG = 400
HEAVY_HANDLING_MINOR = 1_000
LIGHT_HANDLING_MINOR = 500
FUEL_PER_EDGE = 1
DRIVER_WAGE_MINOR_PER_TICK = 100


class FreightError(ValueError):
    def __init__(self, code: str, detail: str) -> None:
        super().__init__(detail)
        self.code = code
        self.detail = detail


@dataclass(frozen=True)
class Edge:
    id: str
    a: str
    b: str
    travel_ticks: int
    heavy_slots: int
    light_slots: int

    def other(self, node: str) -> str:
        if node == self.a:
            return self.b
        if node == self.b:
            return self.a
        raise FreightError("no_route", f"edge {self.id} does not touch {node}")

    def slots(self, vehicle_class: str) -> int:
        return self.heavy_slots if vehicle_class == HEAVY else self.light_slots


@dataclass
class Vehicle:
    id: str
    owner_id: str
    vehicle_class: str
    capacity_kg: int
    storage_classes: set[str]
    node: str
    home_node: str
    busy: bool = False


@dataclass
class Driver:
    id: str
    employer_id: str
    on_strike: bool = False
    assigned_vehicle_id: str | None = None

    @property
    def available(self) -> bool:
        return not self.on_strike and self.assigned_vehicle_id is None


@dataclass
class Contract:
    id: str
    buyer_id: str
    seller_id: str
    resource_id: str
    quantity: int
    unit_price_minor: int
    source_node: str
    dest_node: str
    allow_partial: bool = True
    due_tick: int | None = None
    dispatched_units: int = 0
    delivered_units: int = 0

    @property
    def outstanding_units(self) -> int:
        return self.quantity - self.delivered_units - self.in_flight_units

    in_flight_units: int = 0


@dataclass
class Shipment:
    id: str
    contract_id: str
    vehicle_id: str
    driver_id: str
    resource_id: str
    quantity: int
    source_node: str
    dest_node: str
    edge_path: list[str]
    remaining_ticks: int
    escrow_minor: int
    custody: str
    state: str = DISPATCHED
    depart_tick: int = 0
    hold_ticks: int = 0


class RouteNetwork:
    """Small bidirectional graph with deterministic route selection."""

    def __init__(self, edges: list[Edge]) -> None:
        self.edges = {e.id: e for e in edges}
        self.adjacency: dict[str, list[Edge]] = {}
        for e in edges:
            self.adjacency.setdefault(e.a, []).append(e)
            self.adjacency.setdefault(e.b, []).append(e)

    def route(
        self,
        source: str,
        dest: str,
        vehicle_class: str,
        *,
        closed_edges: set[str] | None = None,
    ) -> list[str]:
        """Shortest total travel ticks, ties broken by edge id, then path."""
        closed = closed_edges or set()
        if source == dest:
            return []
        # Dijkstra over (ticks, path_signature) with deterministic relaxation.
        best: dict[str, tuple[int, tuple[str, ...]]] = {source: (0, ())}
        queue: list[tuple[int, tuple[str, ...], str]] = [(0, (), source)]
        while queue:
            ticks, signature, node = heapq.heappop(queue)
            if node == dest:
                return list(signature)
            if (ticks, signature) > best.get(node, (ticks + 1, ())):
                continue
            for edge in sorted(self.adjacency.get(node, []), key=lambda e: e.id):
                if edge.id in closed or edge.slots(vehicle_class) <= 0:
                    continue
                nxt = edge.other(node)
                candidate = (ticks + edge.travel_ticks, signature + (edge.id,))
                if candidate < best.get(nxt, (10**9, ())):
                    best[nxt] = candidate
                    heapq.heappush(queue, (candidate[0], candidate[1], nxt))
        raise FreightError("no_route", f"no route {source} -> {dest} for {vehicle_class}")

    def path_ticks(self, edge_path: list[str]) -> int:
        return sum(self.edges[e].travel_ticks for e in edge_path)


class FreightService:
    def __init__(self, profile: Profile, store: Store, ledger: Ledger) -> None:
        self.profile = profile
        self.store = store
        self.ledger = ledger
        self.network = RouteNetwork(
            [
                Edge(
                    id=r["id"],
                    a=r["from"],
                    b=r["to"],
                    travel_ticks=r["travel_ticks"],
                    heavy_slots=r["heavy_slots_per_tick"],
                    light_slots=r["light_slots_per_tick"],
                )
                for r in profile.raw["routes"]
            ]
        )
        self.vehicles: dict[str, Vehicle] = {}
        self.drivers: dict[str, Driver] = {}
        self.contracts: dict[str, Contract] = {}
        self.shipments: dict[str, Shipment] = {}
        self._seq = 0
        self._build_fleet()

    # -- fleet ----------------------------------------------------------

    def _build_fleet(self) -> None:
        for item in self.profile.raw["equipment"]:
            kind = item.get("kind")
            if kind not in {"heavy_truck", "light_truck"}:
                continue
            self.vehicles[item["id"]] = Vehicle(
                id=item["id"],
                owner_id=item["owner_id"],
                vehicle_class=HEAVY if kind == "heavy_truck" else LIGHT,
                capacity_kg=item.get("capacity_kg", HEAVY_CAPACITY_KG),
                storage_classes=set(item.get("storage_classes", [])),
                node=item.get("current_node") or item.get("home_node") or "north",
                home_node=item.get("home_node") or "north",
            )
        for group in self.profile.raw["driver_employment_groups"]:
            for index in range(group["workers"]):
                driver_id = f"{group['employer_id']}_driver_{index + 1}"
                self.drivers[driver_id] = Driver(
                    id=driver_id,
                    employer_id=group["employer_id"],
                    on_strike=bool(group.get("on_strike_at_start")),
                )

    def vehicles_of(self, owner_id: str) -> list[Vehicle]:
        return [v for v in self.vehicles.values() if v.owner_id == owner_id]

    def drivers_of(self, employer_id: str) -> list[Driver]:
        return [d for d in self.drivers.values() if d.employer_id == employer_id]

    def set_strike(self, employer_id: str, on_strike: bool) -> None:
        for driver in self.drivers_of(employer_id):
            driver.on_strike = on_strike

    # -- contracts ------------------------------------------------------

    def add_contract(self, contract: Contract) -> Contract:
        if contract.id in self.contracts:
            raise FreightError("invalid_command", f"duplicate contract {contract.id}")
        self.contracts[contract.id] = contract
        return contract

    # -- quoting --------------------------------------------------------

    def quote(
        self,
        contract: Contract,
        vehicle: Vehicle,
        edge_path: list[str],
        quantity: int,
    ) -> int:
        """Handling plus planned fuel plus planned driver hours, including return."""
        travel = self.network.path_ticks(edge_path)
        edges = len(edge_path)
        fuel_unit = self.profile.goods["fuel"].base_price_minor
        handling = (
            HEAVY_HANDLING_MINOR if vehicle.vehicle_class == HEAVY else LIGHT_HANDLING_MINOR
        )
        # Outbound + empty return: same path back.
        total_edges = edges * 2
        total_ticks = travel * 2
        return (
            handling
            + total_edges * FUEL_PER_EDGE * fuel_unit
            + total_ticks * DRIVER_WAGE_MINOR_PER_TICK
        )

    # -- dispatch -------------------------------------------------------

    def dispatch(
        self,
        *,
        contract_id: str,
        vehicle_id: str,
        route_id: str | None,
        quantity: int,
        tick: int,
        closed_edges: set[str] | None = None,
    ) -> Shipment:
        contract = self.contracts.get(contract_id)
        if contract is None:
            raise FreightError("unknown_reference", f"unknown contract {contract_id}")
        if quantity <= 0:
            raise FreightError("invalid_command", "quantity must be positive")
        outstanding = contract.outstanding_units
        if quantity > outstanding:
            raise FreightError(
                "invalid_command",
                f"quantity {quantity} exceeds outstanding {outstanding}",
            )
        if not contract.allow_partial and quantity != outstanding:
            raise FreightError("invalid_command", "partial delivery is not allowed")

        vehicle = self.vehicles.get(vehicle_id)
        if vehicle is None:
            raise FreightError("unknown_reference", f"unknown vehicle {vehicle_id}")
        if vehicle.busy:
            raise FreightError("no_crew", f"vehicle {vehicle_id} is already committed")

        good = self.profile.goods[contract.resource_id]
        mass = good.mass_kg * quantity
        if mass > vehicle.capacity_kg:
            raise FreightError(
                "incompatible_vehicle",
                f"{quantity} x {good.mass_kg}kg exceeds {vehicle.capacity_kg}kg",
            )
        if good.storage_class not in vehicle.storage_classes:
            raise FreightError(
                "incompatible_vehicle",
                f"{vehicle_id} cannot carry {good.storage_class}",
            )

        driver = self._pick_driver(vehicle.owner_id)
        if driver is None:
            raise FreightError("no_crew", f"no available driver for {vehicle.owner_id}")

        source_location = NODE_LOCATION[contract.source_node]
        available = self.store.available(
            contract.resource_id, owner_id=contract.seller_id, location_id=source_location
        )
        if available < quantity:
            raise FreightError(
                "insufficient_accessible_stock",
                f"{available} < {quantity} at {source_location}",
            )

        # Reposition leg: the vehicle must physically reach the cargo source.
        reposition = self.network.route(
            vehicle.node, contract.source_node, vehicle.vehicle_class, closed_edges=closed_edges
        )
        edge_path = self.network.route(
            contract.source_node,
            contract.dest_node,
            vehicle.vehicle_class,
            closed_edges=closed_edges,
        )
        if route_id is not None:
            chosen = self.network.edges.get(route_id)
            if chosen is None or route_id not in edge_path:
                raise FreightError(
                    "no_route", f"route {route_id} is not on the valid path"
                )

        escrow = self.quote(contract, vehicle, edge_path, quantity)
        payer = self.contract_payer(contract)
        self._reserve_escrow(payer, escrow, tick)

        cost_minor, _ = self.store.consume(
            contract.resource_id,
            quantity,
            owner_id=contract.seller_id,
            location_id=source_location,
        )

        self._seq += 1
        shipment = Shipment(
            id=f"shipment/{self._seq:04d}",
            contract_id=contract_id,
            vehicle_id=vehicle_id,
            driver_id=driver.id,
            resource_id=contract.resource_id,
            quantity=quantity,
            source_node=contract.source_node,
            dest_node=contract.dest_node,
            edge_path=edge_path,
            remaining_ticks=self.network.path_ticks(reposition) + self.network.path_ticks(edge_path),
            escrow_minor=escrow,
            custody=f"custody/{vehicle_id}",
            depart_tick=tick,
        )
        vehicle.busy = True
        vehicle.node = contract.source_node
        driver.assigned_vehicle_id = vehicle.id
        contract.in_flight_units += quantity
        self.shipments[shipment.id] = shipment

        # Goods moved out of the source into custody, keeping their cost basis.
        self._transit_cost = getattr(self, "_transit_cost", {})
        self._transit_cost[shipment.id] = cost_minor
        return shipment

    def contract_payer(self, contract: Contract) -> str:
        return contract.buyer_id

    def _pick_driver(self, owner_id: str) -> Driver | None:
        candidates = sorted(
            (d for d in self.drivers_of(owner_id) if d.available), key=lambda d: d.id
        )
        return candidates[0] if candidates else None

    def _reserve_escrow(self, owner_id: str, amount_minor: int, tick: int) -> None:
        if self.ledger.balance(owner_id, CASH) < amount_minor:
            raise FreightError(
                "insufficient_liquidity",
                f"{owner_id} has {self.ledger.balance(owner_id, CASH)} < {amount_minor}",
            )
        self.ledger.post(
            Posting(owner_id, ESCROW, CASH, amount_minor, memo="freight_escrow", tick=tick)
        )

    # -- time -----------------------------------------------------------

    def advance_tick(
        self, tick: int, closed_edges: set[str] | None = None
    ) -> list[dict[str, Any]]:
        closed = closed_edges or set()
        events: list[dict[str, Any]] = []
        for shipment in sorted(self.shipments.values(), key=lambda s: s.id):
            if shipment.state not in {DISPATCHED, HELD, RETURNING}:
                continue
            blocked = any(edge in closed for edge in shipment.edge_path)
            if blocked:
                if shipment.state != HELD:
                    shipment.state = HELD
                    events.append({"tick": tick, "type": "held", "shipment": shipment.id})
                shipment.hold_ticks += 1
                continue
            if shipment.state == HELD:
                shipment.state = DISPATCHED
                events.append({"tick": tick, "type": "resumed", "shipment": shipment.id})
            shipment.remaining_ticks -= 1
            if shipment.remaining_ticks > 0:
                continue
            if shipment.state == DISPATCHED:
                self._deliver(shipment, tick)
                events.append({"tick": tick, "type": "delivered", "shipment": shipment.id})
                shipment.state = RETURNING
                shipment.remaining_ticks = self.network.path_ticks(shipment.edge_path)
            elif shipment.state == RETURNING:
                self._complete_return(shipment, tick)
                events.append({"tick": tick, "type": "returned", "shipment": shipment.id})
        return events

    def _deliver(self, shipment: Shipment, tick: int) -> None:
        contract = self.contracts[shipment.contract_id]
        location = NODE_LOCATION[shipment.dest_node]
        cost = getattr(self, "_transit_cost", {}).get(shipment.id, 0)
        unit_cost = cost // max(shipment.quantity, 1)
        self.store.add(
            owner_id=contract.buyer_id,
            custodian_id=contract.buyer_id,
            location_id=location,
            resource_id=shipment.resource_id,
            quantity=shipment.quantity,
            unit_cost_minor=unit_cost,
            receipt_tick=tick,
        )
        # Commodity settlement plus freight cost recognised once, on delivery.
        commodity = shipment.quantity * contract.unit_price_minor
        if commodity:
            # Buyer: goods enter inventory at cost, the markup is an expense,
            # and the seller is paid in cash.
            self.ledger.post(
                Posting(contract.buyer_id, INVENTORY, CASH, cost, memo="goods_in", tick=tick)
            )
            if commodity > cost:
                self.ledger.post(
                    Posting(
                        contract.buyer_id,
                        EXPENSE,
                        CASH,
                        commodity - cost,
                        memo="commodity_markup",
                        tick=tick,
                    )
                )
            # Seller: cost of goods sold leaves inventory, revenue is recognised.
            self.ledger.post(
                Posting(contract.seller_id, EXPENSE, INVENTORY, cost, memo="cogs", tick=tick)
            )
            self.ledger.post(
                Posting(contract.seller_id, CASH, "revenue", commodity, memo="sale", tick=tick)
            )
        self.ledger.post(
            Posting(contract.buyer_id, EXPENSE, ESCROW, shipment.escrow_minor, memo="freight", tick=tick)
        )
        shipment.state = DELIVERED
        contract.delivered_units += shipment.quantity
        contract.in_flight_units -= shipment.quantity
        shipment.custody = f"custody/{contract.buyer_id}"

    def _complete_return(self, shipment: Shipment, tick: int) -> None:
        vehicle = self.vehicles[shipment.vehicle_id]
        driver = self.drivers[shipment.driver_id]
        vehicle.busy = False
        vehicle.node = shipment.source_node
        driver.assigned_vehicle_id = None
        shipment.state = RETURNED
        shipment.custody = ""

    # -- cancellation ---------------------------------------------------

    def reroute(
        self,
        shipment_id: str,
        route_id: str | None,
        *,
        closed_edges: set[str] | None = None,
        tick: int = 0,
    ) -> Shipment:
        """Re-plan a held shipment around closures, topping up escrow if needed."""
        shipment = self.shipments.get(shipment_id)
        if shipment is None:
            raise FreightError("unknown_reference", f"unknown shipment {shipment_id}")
        if shipment.state not in {HELD, DISPATCHED}:
            raise FreightError(
                "invalid_command", f"shipment {shipment_id} is {shipment.state}"
            )
        vehicle = self.vehicles[shipment.vehicle_id]
        contract = self.contracts[shipment.contract_id]
        try:
            new_path = self.network.route(
                shipment.source_node,
                shipment.dest_node,
                vehicle.vehicle_class,
                closed_edges=closed_edges,
            )
        except FreightError as exc:
            raise FreightError("no_route", exc.detail) from exc
        if new_path == shipment.edge_path:
            raise FreightError("no_route", "no alternative path avoids the closure")
        if route_id is not None and route_id not in new_path:
            raise FreightError("no_route", f"route {route_id} is not on the new path")

        new_total = self.quote(contract, vehicle, new_path, shipment.quantity)
        extra = max(0, new_total - shipment.escrow_minor)
        payer = self.contract_payer(contract)
        if extra:
            self._reserve_escrow(payer, extra, tick)
            shipment.escrow_minor += extra
        shipment.edge_path = new_path
        shipment.remaining_ticks = self.network.path_ticks(new_path)
        shipment.state = DISPATCHED
        return shipment

    def cancel(self, shipment_id: str, tick: int) -> Shipment:
        shipment = self.shipments.get(shipment_id)
        if shipment is None:
            raise FreightError("unknown_reference", f"unknown shipment {shipment_id}")
        if shipment.state != DISPATCHED:
            raise FreightError(
                "invalid_command",
                f"shipment {shipment_id} is {shipment.state} and cannot be cancelled before departure",
            )
        contract = self.contracts[shipment.contract_id]
        payer = self.contract_payer(contract)
        source_location = NODE_LOCATION[shipment.source_node]
        cost = getattr(self, "_transit_cost", {}).pop(shipment.id, 0)
        self.store.add(
            owner_id=contract.seller_id,
            custodian_id=contract.seller_id,
            location_id=source_location,
            resource_id=shipment.resource_id,
            quantity=shipment.quantity,
            unit_cost_minor=cost // max(shipment.quantity, 1),
            receipt_tick=tick,
        )
        # Full escrow released; nothing was incurred.
        self.ledger.post(
            Posting(payer, CASH, ESCROW, shipment.escrow_minor, memo="cancel_refund", tick=tick)
        )
        vehicle = self.vehicles[shipment.vehicle_id]
        driver = self.drivers[shipment.driver_id]
        vehicle.busy = False
        driver.assigned_vehicle_id = None
        contract.in_flight_units -= shipment.quantity
        shipment.state = CANCELLED
        return shipment
