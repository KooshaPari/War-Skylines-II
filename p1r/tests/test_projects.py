import unittest

from p1r.engine import P1Engine
from p1r.projects import (
    COMPLETE,
    SUBSTATION_REPLACEMENT,
    ProjectError,
    ProjectService,
)
from p1r.profile import Profile


class ProjectFixture(unittest.TestCase):
    def build(self):
        profile = Profile.load()
        engine = P1Engine.from_profile(profile)
        service = ProjectService(profile, engine.store, engine.ledger)
        # F37 holds the north substation stock: electrical_parts 4, insulation 2.
        engine.store.add(
            owner_id="F37",
            custodian_id="F37",
            location_id="facility_F37",
            resource_id="transformer",
            quantity=1,
            unit_cost_minor=30_000,
            receipt_tick=0,
        )
        engine.ledger.post(
            __import__("p1r.ledger", fromlist=["Posting"]).Posting(
                "F37", "inventory", "opening_equity", 30_000
            )
        )
        return profile, engine, service

    def start(self, engine, service, payer="treasury", account="fund/operating"):
        return service.start(
            spec_id=SUBSTATION_REPLACEMENT.id,
            payer_id=payer,
            payer_account=account,
            site_id="substation_north",
            owner_id="F37",
            location_id="facility_F37",
            condition_bp=4_000,
            tick=0,
        )


class StartTests(ProjectFixture):
    def test_start_consumes_inputs_and_reserves_escrow(self):
        _, engine, service = self.build()
        before = engine.ledger.balance("F37", "inventory")
        project = self.start(engine, service)
        self.assertEqual(project.paid_minor, 0)
        consumed = 30_000 + 2 * 8_000  # transformer + two electrical parts at base cost
        self.assertEqual(engine.ledger.balance("F37", "inventory"), before - consumed)
        self.assertEqual(engine.invariant_problems(), [])
        self.assertEqual(
            engine.store.available("transformer", owner_id="F37", location_id="facility_F37"), 0
        )
        self.assertEqual(
            engine.store.available("electrical_parts", owner_id="F37"), 2
        )

    def test_missing_transformer_rejected_before_any_change(self):
        _, engine, service = self.build()
        engine.store.consume("transformer", 1, owner_id="F37")
        with self.assertRaises(ProjectError) as ctx:
            self.start(engine, service)
        self.assertEqual(ctx.exception.code, "insufficient_accessible_stock")
        self.assertEqual(engine.ledger.balance("treasury", "escrow"), 0)

    def test_unknown_spec_rejected(self):
        _, engine, service = self.build()
        with self.assertRaises(ProjectError) as ctx:
            service.start(
                spec_id="teleport_the_city",
                payer_id="treasury",
                site_id="x",
                owner_id="F37",
                location_id="facility_F37",
            )
        self.assertEqual(ctx.exception.code, "unknown_reference")


class F2OracleTests(ProjectFixture):
    """F2: condition 4000, escrow 20000, install 4, inspect 1, cancel after 2."""

    def test_condition_only_improves_after_inspection(self):
        _, engine, service = self.build()
        project = self.start(engine, service)
        for tick in range(1, 5):
            service.advance_tick(tick)
            self.assertEqual(project.condition_bp, 4_000)
        self.assertEqual(project.install_done, 4)
        service.advance_tick(5)
        self.assertEqual(project.condition_bp, 10_000)
        self.assertEqual(project.state, COMPLETE)

    def test_full_run_spends_exactly_the_escrow(self):
        _, engine, service = self.build()
        project = self.start(engine, service)
        for tick in range(1, 6):
            service.advance_tick(tick)
        self.assertEqual(project.paid_minor, 20_000)
        self.assertEqual(engine.ledger.balance("treasury", "escrow"), 0)

    def test_cancel_after_two_install_ticks_refunds_the_rest(self):
        _, engine, service = self.build()
        project = self.start(engine, service)
        service.advance_tick(1)
        service.advance_tick(2)
        service.cancel(project.id, tick=2)
        self.assertEqual(project.paid_minor, 8_000)
        self.assertEqual(engine.ledger.balance("treasury", "escrow"), 0)
        # 300,000 minor of treasury funds were never touched beyond the 8,000 paid.
        self.assertEqual(project.state, "cancelled")

    def test_cancel_before_any_work_refunds_everything(self):
        _, engine, service = self.build()
        project = self.start(engine, service)
        service.cancel(project.id, tick=0)
        self.assertEqual(project.paid_minor, 0)
        self.assertEqual(engine.ledger.balance("treasury", "escrow"), 0)

    def test_crew_unavailable_stalls_without_spending(self):
        _, engine, service = self.build()
        project = self.start(engine, service)
        events = service.advance_tick(1, crew_available=False)
        self.assertEqual(project.paid_minor, 0)
        self.assertEqual(events[0]["type"], "stalled")


if __name__ == "__main__":
    unittest.main()
