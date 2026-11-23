import unittest

from p1r import commands as C
from p1r.engine import CITY_ID, P1Engine
from p1r.freight import FreightError, FreightService
from p1r.profile import Profile


class FreightFixture(unittest.TestCase):
    """Shared scenario builder: seller stock at the port, buyer with cash."""

    def build(self, quantity=4, resource="steel", vehicle="F33_truck_1", buyer="F17"):
        profile = Profile.load()
        engine = P1Engine.from_profile(profile)
        store = engine.store
        store.add(
            owner_id="F31",
            custodian_id="F31",
            location_id="port_warehouse",
            resource_id=resource,
            quantity=10,
            unit_cost_minor=profile.goods[resource].base_price_minor,
            receipt_tick=0,
        )
        # Keep the books honest about the extra stock we just created.
        engine.ledger.post(
            __import__("p1r.ledger", fromlist=["Posting"]).Posting(
                "F31", "inventory", "opening_equity",
                10 * profile.goods[resource].base_price_minor,
            )
        )
        engine.freight.add_contract(
            __import__("p1r.freight", fromlist=["Contract"]).Contract(
                id="contract/1",
                buyer_id=buyer,
                seller_id="F31",
                resource_id=resource,
                quantity=quantity,
                unit_price_minor=profile.goods[resource].base_price_minor,
                source_node="port",
                dest_node="north_warehouse",
            )
        )
        engine.freight.vehicles[vehicle].node = "port"
        return engine


class RouteTests(FreightFixture):
    def test_route_is_shortest_then_deterministic(self):
        engine = self.build()
        path = engine.freight.network.route("port", "north_warehouse", "heavy")
        self.assertEqual(path, ["external_heavy"])
        self.assertEqual(engine.freight.network.path_ticks(path), 2)

    def test_light_uses_the_detour_not_the_heavy_corridor(self):
        engine = self.build()
        path = engine.freight.network.route("port", "north_warehouse", "light")
        self.assertIn("external_light_detour", path)
        self.assertNotIn("external_heavy", path)

    def test_closure_can_remove_the_only_route(self):
        engine = self.build()
        with self.assertRaises(FreightError) as ctx:
            engine.freight.network.route(
                "industrial_warehouse",
                "north_warehouse",
                "heavy",
                closed_edges={"domestic_north"},
            )
        self.assertEqual(ctx.exception.code, "no_route")


class DispatchTests(FreightFixture):
    def test_dispatch_moves_stock_into_custody(self):
        engine = self.build()
        shipment = engine.freight.dispatch(
            contract_id="contract/1", vehicle_id="F33_truck_1", route_id="external_heavy",
            quantity=4, tick=0,
        )
        self.assertEqual(shipment.state, "dispatched")
        self.assertEqual(
            engine.store.available("steel", owner_id="F31", location_id="port_warehouse"), 6
        )
        self.assertEqual(engine.store.available("steel", location_id="warehouse_north"), 0)
        self.assertEqual(engine.store.value_minor("F31"), 6 * 2_000)

    def test_driver_is_bound_to_the_vehicle(self):
        engine = self.build()
        shipment = engine.freight.dispatch(
            contract_id="contract/1", vehicle_id="F33_truck_1", route_id="external_heavy",
            quantity=4, tick=0,
        )
        driver = engine.freight.drivers[shipment.driver_id]
        self.assertEqual(driver.assigned_vehicle_id, "F33_truck_1")
        self.assertTrue(engine.freight.vehicles["F33_truck_1"].busy)

    def test_insufficient_stock_rejected(self):
        engine = self.build()
        with self.assertRaises(FreightError) as ctx:
            engine.freight.dispatch(
                contract_id="contract/1", vehicle_id="F33_truck_1",
                route_id="external_heavy", quantity=11, tick=0,
            )
        self.assertEqual(ctx.exception.code, "invalid_command")  # exceeds outstanding

    def test_incompatible_vehicle_rejected(self):
        engine = self.build(resource="transformer", quantity=1)
        with self.assertRaises(FreightError) as ctx:
            engine.freight.dispatch(
                contract_id="contract/1", vehicle_id="F35_truck_1",
                route_id="external_light_detour", quantity=1, tick=0,
            )
        self.assertEqual(ctx.exception.code, "incompatible_vehicle")

    def test_strike_removes_drivers(self):
        engine = self.build()
        engine.freight.set_strike("F33", True)
        with self.assertRaises(FreightError) as ctx:
            engine.freight.dispatch(
                contract_id="contract/1", vehicle_id="F33_truck_1",
                route_id="external_heavy", quantity=4, tick=0,
            )
        self.assertEqual(ctx.exception.code, "no_crew")
        engine.freight.set_strike("F33", False)
        shipment = engine.freight.dispatch(
            contract_id="contract/1", vehicle_id="F33_truck_1", route_id="external_heavy",
            quantity=4, tick=0,
        )
        self.assertEqual(shipment.quantity, 4)

    def test_vehicle_must_reposition_from_its_actual_node(self):
        engine = self.build()
        engine.freight.vehicles["F33_truck_1"].node = "north"
        shipment = engine.freight.dispatch(
            contract_id="contract/1", vehicle_id="F33_truck_1", route_id="external_heavy",
            quantity=4, tick=0,
        )
        # 1 tick north -> north warehouse, 2 ticks on to the port, then 2 back.
        self.assertEqual(shipment.remaining_ticks, 5)

    def test_quote_includes_return_leg(self):
        engine = self.build()
        vehicle = engine.freight.vehicles["F33_truck_1"]
        contract = engine.freight.contracts["contract/1"]
        quote = engine.freight.quote(contract, vehicle, ["external_heavy"], 4)
        # handling 1000 + 2 edges x 1 fuel x 500 + 4 ticks x 100
        self.assertEqual(quote, 1000 + 1000 + 400)


class F1OracleTests(FreightFixture):
    """F1: source 10, destination 0, quantity 4, travel 2 ticks."""

    def dispatch(self, engine):
        return engine.freight.dispatch(
            contract_id="contract/1", vehicle_id="F33_truck_1", route_id="external_heavy",
            quantity=4, tick=0,
        )

    def test_open_corridor_arrives_on_tick_2(self):
        engine = self.build()
        shipment = self.dispatch(engine)
        engine.freight.advance_tick(1)
        self.assertEqual(shipment.state, "dispatched")
        events = engine.freight.advance_tick(2)
        self.assertIn("delivered", [e["type"] for e in events])
        self.assertEqual(
            engine.store.available("steel", location_id="warehouse_north"), 4
        )

    def test_closure_holds_shipment_until_reopen(self):
        engine = self.build()
        shipment = self.dispatch(engine)
        engine.freight.advance_tick(1, {"external_heavy"})
        self.assertEqual(shipment.state, "held")
        engine.freight.advance_tick(2, {"external_heavy"})
        self.assertEqual(shipment.state, "held")
        self.assertEqual(shipment.hold_ticks, 2)
        self.assertEqual(
            engine.store.available("steel", location_id="warehouse_north"), 0
        )
        engine.freight.advance_tick(3, set())
        self.assertEqual(shipment.state, "dispatched")
        events = engine.freight.advance_tick(4, set())
        self.assertIn("delivered", [e["type"] for e in events])
        self.assertEqual(
            engine.store.available("steel", location_id="warehouse_north"), 4
        )

    def test_arrival_credits_exactly_once(self):
        engine = self.build()
        self.dispatch(engine)
        engine.freight.advance_tick(1)
        engine.freight.advance_tick(2)
        before = engine.store.available("steel", location_id="warehouse_north")
        for tick in range(3, 12):
            engine.freight.advance_tick(tick)
        after = engine.store.available("steel", location_id="warehouse_north")
        self.assertEqual(before, after)


class SettlementTests(FreightFixture):
    def test_delivery_settles_commodity_and_freight(self):
        engine = self.build()
        self.dispatch_and_deliver(engine)
        buyer_cash = engine.ledger.balance("F17", "cash")
        # F17 starts with 100_000 minor; pays 4 x 2000 commodity + 2400 freight.
        self.assertEqual(buyer_cash, 100_000 - 8_000 - 2_400)
        self.assertEqual(engine.ledger.balance("F31", "cash"), 100_000 + 8_000)
        self.assertEqual(engine.ledger.balance("F17", "escrow"), 0)

    def test_return_leg_frees_the_vehicle(self):
        engine = self.build()
        self.dispatch_and_deliver(engine)
        shipment = next(iter(engine.freight.shipments.values()))
        self.assertEqual(shipment.state, "returning")
        engine.freight.advance_tick(3)
        engine.freight.advance_tick(4)
        self.assertEqual(shipment.state, "returned")
        self.assertFalse(engine.freight.vehicles["F33_truck_1"].busy)
        self.assertIsNone(
            engine.freight.drivers[shipment.driver_id].assigned_vehicle_id
        )

    def dispatch_and_deliver(self, engine):
        engine.freight.dispatch(
            contract_id="contract/1", vehicle_id="F33_truck_1", route_id="external_heavy",
            quantity=4, tick=0,
        )
        engine.freight.advance_tick(1)
        engine.freight.advance_tick(2)


class CancelTests(FreightFixture):
    def test_cancel_before_departure_restores_stock_and_escrow(self):
        engine = self.build()
        shipment = engine.freight.dispatch(
            contract_id="contract/1", vehicle_id="F33_truck_1", route_id="external_heavy",
            quantity=4, tick=0,
        )
        escrow_before = engine.ledger.balance("F17", "escrow")
        engine.freight.cancel(shipment.id, tick=0)
        self.assertEqual(
            engine.store.available("steel", owner_id="F31", location_id="port_warehouse"), 10
        )
        self.assertEqual(engine.ledger.balance("F17", "escrow"), 0)
        self.assertEqual(engine.ledger.balance("F17", "cash"), 100_000)
        self.assertGreater(escrow_before, 0)


class RerouteTests(FreightFixture):
    def test_reroute_requires_a_different_path(self):
        engine = self.build()
        shipment = engine.freight.dispatch(
            contract_id="contract/1", vehicle_id="F33_truck_1", route_id="external_heavy",
            quantity=4, tick=0,
        )
        engine.freight.advance_tick(1, {"external_heavy"})
        with self.assertRaises(FreightError):
            engine.freight.reroute(shipment.id, None, closed_edges={"external_heavy"})


class EngineCommandTests(FreightFixture):
    def cmd(self, **overrides):
        base = {
            "schema": C.COMMAND_SCHEMA,
            "version": C.PROTOCOL_VERSION,
            "city_id": CITY_ID,
            "command_id": "civitas.p1:command/dispatch",
            "actor": {"kind": "player", "id": "player"},
            "expected_revision": 0,
            "requested_tick": 0,
            "type": "dispatch_shipment",
            "payload": {
                "contract_id": "contract/1",
                "vehicle_id": "F33_truck_1",
                "route_id": "external_heavy",
                "quantity": 4,
            },
        }
        base.update(overrides)
        return base

    def test_dispatch_command_accepted_with_effects(self):
        engine = self.build()
        result = engine.admit(self.cmd())
        self.assertEqual(result.status, C.ACCEPTED)
        self.assertEqual(result.effects["shipment"]["quantity"], 4)
        self.assertEqual(result.effects["shipment"]["path"], ["external_heavy"])

    def test_dispatch_rejected_when_vehicle_unavailable(self):
        engine = self.build()
        engine.admit(self.cmd())
        engine.freight.add_contract(
            __import__("p1r.freight", fromlist=["Contract"]).Contract(
                id="contract/2",
                buyer_id="F17",
                seller_id="F31",
                resource_id="steel",
                quantity=4,
                unit_price_minor=2_000,
                source_node="port",
                dest_node="north_warehouse",
            )
        )
        engine.advance(1)
        result = engine.admit(
            self.cmd(
                command_id="civitas.p1:command/dispatch2",
                expected_revision=engine.revision,
                requested_tick=engine.tick,
                payload={
                    "contract_id": "contract/2",
                    "vehicle_id": "F33_truck_1",
                    "route_id": "external_heavy",
                    "quantity": 4,
                },
            )
        )
        self.assertEqual(result.status, C.REJECTED)
        self.assertEqual(result.code, "no_crew")

    def test_cancel_command_accepted(self):
        engine = self.build()
        dispatch = engine.admit(self.cmd())
        shipment_id = dispatch.effects["shipment"]["id"]
        result = engine.admit(
            {
                "schema": C.COMMAND_SCHEMA,
                "version": C.PROTOCOL_VERSION,
                "city_id": CITY_ID,
                "command_id": "civitas.p1:command/cancel",
                "actor": {"kind": "player", "id": "player"},
                "expected_revision": engine.revision,
                "requested_tick": 0,
                "type": "cancel_shipment",
                "payload": {"shipment_id": shipment_id},
            }
        )
        self.assertEqual(result.status, C.ACCEPTED)
        self.assertEqual(result.effects["cancelled"], shipment_id)

    def test_ledger_and_inventory_stay_consistent_after_delivery(self):
        engine = self.build()
        engine.admit(self.cmd())
        engine.advance(3)
        problems = engine.invariant_problems()
        self.assertEqual(problems, [])


if __name__ == "__main__":
    unittest.main()
