import unittest

from p1r.engine import P1Engine
from p1r.production import (
    CANCELLED,
    COMPLETE,
    PAUSED_LIQUIDITY,
    PAUSED_POWER,
    LaborPool,
    ProductionError,
    ProductionService,
)
from p1r.profile import Profile


class ProductionFixture(unittest.TestCase):
    def build(self, firm="F01", labor_totals=None):
        profile = Profile.load()
        engine = P1Engine.from_profile(profile)
        if labor_totals is not None:
            engine.production = ProductionService(
                profile, engine.store, engine.ledger, LaborPool(dict(labor_totals))
            )
        return profile, engine

    def stock(self, engine, firm, resource):
        return engine.store.available(
            resource, owner_id=firm, location_id=f"facility_{firm}"
        )


class StartTests(ProductionFixture):
    def test_start_consumes_inputs_once_and_opens_wip(self):
        profile, engine = self.build()
        before = {r: self.stock(engine, "F01", r) for r in ("steel", "copper", "controls", "fuel")}
        job = engine.production.start("F01", 1, tick=0)
        self.assertEqual(job.material_cost_minor, 4 * 0 + 2000 + 3000 + 2500 + 500)
        after = {r: self.stock(engine, "F01", r) for r in before}
        for resource in before:
            self.assertEqual(after[resource], before[resource] - 1)
        self.assertEqual(
            engine.ledger.balance("F01", "work_in_progress"), job.material_cost_minor
        )
        self.assertEqual(engine.invariant_problems(), [])

    def test_second_job_on_same_firm_rejected(self):
        profile, engine = self.build()
        engine.production.start("F01", 1, tick=0)
        with self.assertRaises(ProductionError) as ctx:
            engine.production.start("F01", 1, tick=0)
        self.assertEqual(ctx.exception.code, "invalid_command")

    def test_missing_inputs_rejected_before_consuming_anything(self):
        profile, engine = self.build()
        with self.assertRaises(ProductionError) as ctx:
            engine.production.start("F01", 5, tick=0)  # only 4 batches of stock
        self.assertEqual(ctx.exception.code, "insufficient_accessible_stock")
        self.assertEqual(engine.store.available("steel", owner_id="F01"), 4)
        self.assertEqual(engine.ledger.balance("F01", "work_in_progress"), 0)

    def test_labor_shortage_rejected(self):
        profile, engine = self.build(labor_totals={"technicians": 1, "general": 96})
        with self.assertRaises(ProductionError) as ctx:
            engine.production.start("F01", 1, tick=0)
        self.assertEqual(ctx.exception.code, "no_crew")


class ProgressTests(ProductionFixture):
    def test_full_power_completes_in_two_ticks(self):
        profile, engine = self.build()
        job = engine.production.start("F01", 1, tick=0)
        engine.production.advance_tick(1)
        self.assertEqual(job.work_done, 100)
        events = engine.production.advance_tick(2)
        self.assertEqual(job.state, COMPLETE)
        self.assertIn("completed", [e["type"] for e in events])
        self.assertEqual(self.stock(engine, "F01", "electrical_parts"), 2)
        self.assertEqual(self.stock(engine, "F01", "salvage"), 1)

    def test_low_power_pauses_without_progress(self):
        profile, engine = self.build()
        job = engine.production.start("F01", 1, tick=0)
        events = engine.production.advance_tick(1, {"F01": 4_000})
        self.assertEqual(job.state, PAUSED_POWER)
        self.assertEqual(job.work_done, 0)
        self.assertEqual(events[0]["type"], "paused_power")

    def test_partial_power_scales_work(self):
        profile, engine = self.build()
        job = engine.production.start("F01", 1, tick=0)
        engine.production.advance_tick(1, {"F01": 6_000})
        self.assertEqual(job.work_done, 60)
        engine.production.advance_tick(2, {"F01": 6_000})
        engine.production.advance_tick(3, {"F01": 6_000})
        self.assertEqual(job.work_done, 180)
        self.assertEqual(job.state, "running")
        engine.production.advance_tick(4, {"F01": 6_000})
        self.assertEqual(job.state, COMPLETE)

    def test_payroll_is_paid_per_active_tick(self):
        profile, engine = self.build()
        cash_before = engine.ledger.balance("F01", "cash")
        job = engine.production.start("F01", 1, tick=0)
        engine.production.advance_tick(1)
        wage = 2 * profile.wages_minor_per_tick["technicians"]
        self.assertEqual(engine.ledger.balance("F01", "cash"), cash_before - wage)
        self.assertEqual(job.labor_cost_minor, wage)

    def test_unfunded_firm_pauses_with_liquidity_exception(self):
        profile, engine = self.build()
        job = engine.production.start("F01", 1, tick=0)
        cash = engine.ledger.balance("F01", "cash")
        engine.ledger.post(
            __import__("p1r.ledger", fromlist=["Posting"]).Posting(
                "F01", "expense", "cash", cash
            )
        )
        events = engine.production.advance_tick(1)
        self.assertEqual(job.state, PAUSED_LIQUIDITY)
        self.assertIn("payroll", job.exception)
        self.assertEqual(events[0]["type"], "paused_liquidity")
        self.assertEqual(engine.ledger.balance("F01", "cash"), 0)


class CostTests(ProductionFixture):
    def test_output_cost_allocation_sums_to_wip(self):
        profile, engine = self.build()
        job = engine.production.start("F01", 1, tick=0)
        engine.production.advance_tick(1)
        engine.production.advance_tick(2)
        recipe = profile.recipes["electrical_parts_batch"]
        parts = engine.store.available("electrical_parts", owner_id="F01")
        salvage = engine.store.available("salvage", owner_id="F01")
        self.assertEqual((parts, salvage), (2, 1))
        lot_value = engine.store.value_minor("F01")
        self.assertEqual(
            engine.ledger.balance("F01", "inventory"), lot_value
        )
        self.assertEqual(engine.ledger.balance("F01", "work_in_progress"), 0)
        self.assertEqual(engine.invariant_problems(), [])

    def test_labor_is_not_double_counted(self):
        profile, engine = self.build()
        start_cash = engine.ledger.balance("F01", "cash")
        job = engine.production.start("F01", 1, tick=0)
        engine.production.advance_tick(1)
        engine.production.advance_tick(2)
        total_cost = job.material_cost_minor + job.labor_cost_minor
        self.assertEqual(engine.store.value_minor("F01") + 0, engine.ledger.balance("F01", "inventory"))
        self.assertLess(engine.ledger.balance("F01", "cash"), start_cash)
        self.assertGreater(total_cost, job.material_cost_minor)


class CancelTests(ProductionFixture):
    def test_cancel_quarantines_without_refunding_inputs(self):
        profile, engine = self.build()
        job = engine.production.start("F01", 1, tick=0)
        engine.production.advance_tick(1)
        engine.production.cancel(job.id)
        self.assertEqual(job.state, CANCELLED)
        self.assertEqual(self.stock(engine, "F01", "steel"), 3)
        self.assertEqual(self.stock(engine, "F01", "electrical_parts"), 0)


if __name__ == "__main__":
    unittest.main()
