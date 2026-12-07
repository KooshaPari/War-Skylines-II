import unittest

from p1r.engine import P1Engine
from p1r.households import HouseholdService
from p1r.profile import Profile


class HouseholdFixture(unittest.TestCase):
    def build(self):
        profile = Profile.load()
        engine = P1Engine.from_profile(profile)
        service = HouseholdService(profile, engine.store, engine.ledger)
        return profile, engine, service


class FoodTests(HouseholdFixture):
    def test_retail_price_is_markup_over_base(self):
        _, _, service = self.build()
        # food base is 200 minor; 150% = 300 minor
        self.assertEqual(service.food_retail_price_minor(), 300)
        self.assertEqual(service.food_retail_price_minor(50), 350)

    def test_full_delivery_gives_full_access(self):
        _, engine, service = self.build()
        seller_inventory_before = engine.ledger.balance("F17", "inventory")
        seller_stock_before = engine.store.available("food", owner_id="F17")
        result = service.buy_food("north", 2, "F17", tick=1)
        self.assertEqual(result["purchased"], 2)
        self.assertEqual(result["unmet"], 0)
        self.assertEqual(result["access_bp"], 10_000)
        self.assertEqual(engine.ledger.balance("households_north", "cash"), 1_000_000 - 600)
        self.assertEqual(engine.ledger.balance("F17", "cash"), 100_000 + 600)
        self.assertEqual(engine.ledger.balance("F17", "inventory"), seller_inventory_before - 400)
        self.assertEqual(engine.store.available("food", owner_id="F17"), seller_stock_before - 2)
        self.assertEqual(engine.invariant_problems(), [])
        self.assertEqual(engine.store.value_minor("households_north"), 0)

    def test_claimed_delivery_without_seller_stock_is_not_billed(self):
        _, engine, service = self.build()
        engine.store.consume("food", 20, owner_id="F17")
        buyer_cash = engine.ledger.balance("households_north", "cash")
        seller_cash = engine.ledger.balance("F17", "cash")

        result = service.buy_food("north", 2, "F17", tick=1)

        self.assertEqual(result["purchased"], 0)
        self.assertEqual(result["unmet"], 2)
        self.assertEqual(engine.ledger.balance("households_north", "cash"), buyer_cash)
        self.assertEqual(engine.ledger.balance("F17", "cash"), seller_cash)
        self.assertEqual(engine.store.available("food", owner_id="F17"), 0)

    def test_delivery_claim_cannot_exceed_stock_or_bill_unavailable_food(self):
        _, engine, service = self.build()
        engine.store.consume("food", 19, owner_id="F17")
        buyer_cash = engine.ledger.balance("households_north", "cash")

        result = service.buy_food("north", 10_000, "F17", tick=1)

        self.assertEqual(result["purchased"], 1)
        self.assertEqual(result["unmet"], 1)
        self.assertEqual(engine.ledger.balance("households_north", "cash"), buyer_cash - 300)
        self.assertEqual(engine.store.available("food", owner_id="F17"), 0)
        self.assertEqual(engine.invariant_problems(), [])

    def test_partial_delivery_lowers_access(self):
        _, _, service = self.build()
        result = service.buy_food("north", 1, "F17", tick=1)
        self.assertEqual(result["purchased"], 1)
        self.assertEqual(result["unmet"], 1)
        self.assertEqual(result["access_bp"], 5_000)

    def test_no_delivery_means_no_purchase(self):
        _, engine, service = self.build()
        before = engine.ledger.balance("households_north", "cash")
        result = service.buy_food("north", 0, "F17", tick=1)
        self.assertEqual(result["purchased"], 0)
        self.assertEqual(result["access_bp"], 0)
        self.assertEqual(engine.ledger.balance("households_north", "cash"), before)

    def test_unaffordable_household_does_not_get_free_food(self):
        _, engine, service = self.build()
        cash = engine.ledger.balance("households_north", "cash")
        engine.ledger.post(
            __import__("p1r.ledger", fromlist=["Posting"]).Posting(
                "households_north", "expense", "cash", cash
            )
        )
        result = service.buy_food("north", 2, "F17", tick=1)
        self.assertEqual(result["purchased"], 0)
        self.assertEqual(result["unmet"], 2)


class CareTests(HouseholdFixture):
    def test_billing_happens_only_for_treated_cases(self):
        _, engine, service = self.build()
        result = service.deliver_care(
            "north", available_care_units=4, unmet_cases=2, tick=1
        )
        self.assertEqual(result["treated"], 2)
        self.assertEqual(result["queued"], 0)
        self.assertEqual(engine.ledger.balance("households_north", "cash"), 1_000_000 - 8_000)
        self.assertEqual(engine.ledger.balance("F21", "cash"), 100_000 + 8_000)

    def test_capacity_caps_treated_cases(self):
        _, _, service = self.build()
        result = service.deliver_care(
            "north", available_care_units=10, unmet_cases=10, tick=1
        )
        self.assertEqual(result["treated"], 4)  # clinic maximum per tick
        self.assertEqual(result["queued"], 6)

    def test_untreated_backlog_escalates(self):
        _, _, service = self.build()
        for tick in range(1, 8):
            result = service.deliver_care(
                "north", available_care_units=0, unmet_cases=2, tick=tick
            )
        self.assertGreaterEqual(result["severe"], 1)
        self.assertGreaterEqual(result["adverse"], 1)

    def test_emergency_care_needs_funded_escrow(self):
        _, engine, service = self.build()
        # Nothing funded yet: treatment cannot proceed.
        result = service.deliver_care(
            "north", available_care_units=4, unmet_cases=2, emergency=True, tick=1
        )
        self.assertEqual(result["treated"], 0)

        service.fund_emergency_escrow(8_000, tick=1)
        result = service.deliver_care(
            "north", available_care_units=4, unmet_cases=2, emergency=True, tick=2
        )
        self.assertEqual(result["treated"], 2)
        self.assertEqual(engine.ledger.balance("treasury", "escrow/health"), 0)


class DisplacementTests(HouseholdFixture):
    def test_displacement_begins_after_four_low_hours(self):
        _, _, service = self.build()
        for _ in range(3):
            result = service.update_displacement("north", power_bp=4_000, water_bp=10_000)
            self.assertEqual(result["displaced_people"], 0)
        result = service.update_displacement("north", power_bp=4_000, water_bp=10_000)
        self.assertEqual(result["displaced_people"], 80)

    def test_displacement_is_capped(self):
        _, _, service = self.build()
        for _ in range(20):
            result = service.update_displacement("north", power_bp=1_000, water_bp=1_000)
        self.assertEqual(result["displaced_people"], 200)

    def test_return_requires_four_recovered_hours(self):
        _, _, service = self.build()
        for _ in range(4):
            service.update_displacement("north", power_bp=4_000, water_bp=4_000)
        for _ in range(3):
            result = service.update_displacement("north", power_bp=10_000, water_bp=10_000)
            self.assertEqual(result["displaced_people"], 80)
        result = service.update_displacement("north", power_bp=10_000, water_bp=10_000)
        self.assertEqual(result["displaced_people"], 0)

    def test_moderate_service_resets_counters(self):
        _, _, service = self.build()
        service.update_displacement("north", power_bp=4_000, water_bp=4_000)
        result = service.update_displacement("north", power_bp=7_000, water_bp=7_000)
        self.assertEqual(result["low_service_ticks"], 0)
        self.assertEqual(result["recovered_ticks"], 0)


if __name__ == "__main__":
    unittest.main()
