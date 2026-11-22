import copy
import unittest

from p1r.profile import Profile


class ProfileValidationTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.profile = Profile.load()

    def test_canonical_profile_is_coherent(self):
        self.assertEqual(self.profile.validate(), [])

    def test_counts_match_contract(self):
        self.assertEqual(len(self.profile.goods), 16)
        self.assertEqual(len(self.profile.recipes), 6)
        self.assertEqual(len(self.profile.firms), 50)
        self.assertEqual(len(self.profile.districts), 2)
        self.assertEqual(len(self.profile.raw["families"]), 6)
        self.assertEqual(len(self.profile.raw["departments"]), 6)

    def test_opening_stock_lots_and_genesis_postings(self):
        self.assertEqual(len(self.profile.opening_lots), 136)
        self.assertEqual(len(self.profile.genesis_postings), 119)

    def test_recipe_mass_balances(self):
        for recipe in self.profile.recipes.values():
            with self.subTest(recipe=recipe.id):
                self.assertEqual(
                    recipe.nonfuel_input_mass(self.profile.goods),
                    recipe.output_mass(self.profile.goods),
                )

    def test_opening_equity_equals_cash_plus_inventory(self):
        cash, inventory, equity = {}, {}, {}
        for p in self.profile.genesis_postings:
            target = {"cash": cash, "inventory": inventory, "opening_equity": equity}.get(
                p.debit_account
            )
            if target is not None:
                target[p.owner_id] = target.get(p.owner_id, 0) + p.amount_minor
        for owner, amount in equity.items():
            with self.subTest(owner=owner):
                self.assertEqual(amount, cash.get(owner, 0) + inventory.get(owner, 0))

    def test_detects_broken_mass_balance(self):
        broken = copy.deepcopy(self.profile.raw)
        broken["recipes"][0]["outputs"]["electrical_parts"] = 3
        path = self._write_temp(broken)
        try:
            problems = Profile.load(path).validate()
        finally:
            path.unlink()
        self.assertTrue(
            any("nonfuel mass does not balance" in p for p in problems), problems
        )

    def test_detects_unknown_resource_lot(self):
        broken = copy.deepcopy(self.profile.raw)
        broken["opening_stocks"][0]["resource_id"] = "unobtainium"
        path = self._write_temp(broken)
        try:
            problems = Profile.load(path).validate()
        finally:
            path.unlink()
        self.assertTrue(any("unknown resource" in p for p in problems), problems)

    def test_detects_missing_firm(self):
        broken = copy.deepcopy(self.profile.raw)
        broken["firms"] = broken["firms"][:-1]
        path = self._write_temp(broken)
        try:
            problems = Profile.load(path).validate()
        finally:
            path.unlink()
        self.assertTrue(any(p.startswith("firms:") for p in problems), problems)

    @staticmethod
    def _write_temp(raw):
        import json
        import pathlib
        import tempfile

        fd, name = tempfile.mkstemp(suffix=".json")
        path = pathlib.Path(name)
        with open(fd, "w", encoding="utf-8") as fh:
            json.dump(raw, fh)
        return path


if __name__ == "__main__":
    unittest.main()
