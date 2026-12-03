import unittest

from p1r.inventory import InventoryError, LocationCapacity, Store
from p1r.profile import Profile


class InventoryTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.profile = Profile.load()
        cls.goods = cls.profile.goods

    def make_store(self):
        return Store(self.goods)

    def add(self, store, resource, qty, cost, tick=0, location="facility_F01", owner="F01"):
        return store.add(
            owner_id=owner,
            custodian_id=owner,
            location_id=location,
            resource_id=resource,
            quantity=qty,
            unit_cost_minor=cost,
            receipt_tick=tick,
        )

    def test_fifo_consumes_oldest_receipt_first(self):
        store = self.make_store()
        self.add(store, "steel", 4, 2_000, tick=0)
        self.add(store, "steel", 6, 3_000, tick=5)
        cost, taken = store.consume("steel", 5)
        self.assertEqual(cost, 4 * 2_000 + 1 * 3_000)
        self.assertEqual(store.available("steel"), 5)

    def test_tie_break_is_stable_lot_id(self):
        store = self.make_store()
        first = self.add(store, "copper", 5, 3_000, tick=2)
        second = self.add(store, "copper", 5, 3_000, tick=2)
        order = store.fifo_order("copper")
        self.assertEqual([lot.id for lot in order], sorted([first.id, second.id]))

    def test_insufficient_consume_rolls_back(self):
        store = self.make_store()
        self.add(store, "steel", 3, 2_000)
        before = store.available("steel")
        with self.assertRaises(InventoryError):
            store.consume("steel", 5)
        self.assertEqual(store.available("steel"), before)

    def test_reserved_stock_is_not_available(self):
        store = self.make_store()
        lot = self.add(store, "steel", 4, 2_000)
        lot.reserved = 3
        self.assertEqual(store.available("steel"), 1)
        with self.assertRaises(InventoryError):
            store.consume("steel", 2)

    def test_location_filter(self):
        store = self.make_store()
        self.add(store, "steel", 4, 2_000, location="warehouse_north")
        self.add(store, "steel", 6, 2_000, location="warehouse_south")
        self.assertEqual(store.available("steel", location_id="warehouse_north"), 4)
        self.assertEqual(store.available("steel"), 10)

    def test_capacity_rejects_overflow_before_dispatch(self):
        store = self.make_store()
        cap = LocationCapacity(total_kg=1_000, slot_kg={"cold": 100})
        self.add(store, "steel", 8, 2_000, location="warehouse_north")  # 800 kg
        ok, reason = store.can_accept(cap, "warehouse_north", "steel", 3)  # +300 kg
        self.assertFalse(ok)
        self.assertIn("mass capacity", reason)
        ok, reason = store.can_accept(cap, "warehouse_north", "steel", 2)
        self.assertTrue(ok, reason)

    def test_cold_slot_capacity(self):
        store = self.make_store()
        cap = LocationCapacity(total_kg=10_000, slot_kg={"cold": 100})
        # medicine is a 10 kg cold crate
        self.add(store, "medicine", 8, 2_000, location="clinic_F21")  # 80 kg
        ok, reason = store.can_accept(cap, "clinic_F21", "medicine", 3)  # +30 kg
        self.assertFalse(ok)
        self.assertIn("cold", reason)

    def test_cold_chain_grace_then_loss(self):
        store = self.make_store()
        lot = self.add(store, "medicine", 10, 2_000, location="clinic_F21")
        cold = {"clinic_F21": False}
        losses = []
        for _ in range(2):
            losses += store.advance_spoilage(0, cold)
        self.assertEqual(losses, [])  # two comfortable warm hours are free
        losses = store.advance_spoilage(0, cold)
        self.assertEqual(len(losses), 1)
        self.assertEqual(losses[0][2], 1)  # ceil(10 * 10%)
        self.assertEqual(lot.quantity, 9)

    def test_cold_hour_resets_warm_age(self):
        store = self.make_store()
        lot = self.add(store, "medicine", 10, 2_000, location="clinic_F21")
        store.advance_spoilage(0, {"clinic_F21": False})
        store.advance_spoilage(0, {"clinic_F21": False})
        store.advance_spoilage(0, {"clinic_F21": True})
        self.assertEqual(lot.warm_age_ticks, 0)
        store.advance_spoilage(0, {"clinic_F21": False})
        self.assertEqual(lot.quantity, 10)

    def test_food_expires_after_168_hours(self):
        store = self.make_store()
        lot = self.add(store, "food", 20, 200, location="warehouse_north")
        lot.age_ticks = 168
        losses = store.advance_spoilage(0, {})
        self.assertEqual(len(losses), 1)
        self.assertEqual(losses[0][2], 1)  # ceil(20 * 5%)
        self.assertEqual(lot.quantity, 19)

    def test_non_perishables_do_not_spoil(self):
        store = self.make_store()
        lot = self.add(store, "steel", 4, 2_000)
        for _ in range(200):
            store.advance_spoilage(0, {})
        self.assertEqual(lot.quantity, 4)


if __name__ == "__main__":
    unittest.main()
