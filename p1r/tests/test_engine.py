import unittest

from p1r import commands as C
from p1r.engine import CITY_ID, P1Engine
from p1r.profile import Profile


def command(**overrides):
    base = {
        "schema": C.COMMAND_SCHEMA,
        "version": C.PROTOCOL_VERSION,
        "city_id": CITY_ID,
        "command_id": "civitas.p1:command/0001",
        "actor": {"kind": "player", "id": "player"},
        "expected_revision": 0,
        "requested_tick": 0,
        "type": "set_doctrine",
        "payload": {"doctrine_id": "domestic_restoration"},
    }
    base.update(overrides)
    return base


class GenesisTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.profile = Profile.load()
        cls.engine = P1Engine.from_profile(cls.profile)

    def test_genesis_is_balanced_and_inventory_matches_lots(self):
        self.assertEqual(self.engine.invariant_problems(), [])

    def test_every_firm_has_opening_cash(self):
        for firm in self.profile.firms:
            with self.subTest(firm=firm["id"]):
                self.assertGreaterEqual(self.engine.ledger.balance(firm["id"], "cash"), 0)
                self.assertNotEqual(self.engine.ledger.balance(firm["id"], "cash"), 0)

    def test_treasury_funds_match_profile(self):
        # The treasury holds money in named funds, not in a single cash account.
        self.assertEqual(
            self.engine.ledger.balance("treasury", "fund/operating"),
            self.profile.funds_minor["operating"],
        )
        self.assertEqual(
            self.engine.ledger.balance("treasury", "fund/capital"),
            self.profile.funds_minor["capital"],
        )
        self.assertEqual(
            self.engine.ledger.balance("treasury", "fund/emergency"),
            self.profile.funds_minor["emergency"],
        )
        self.assertEqual(
            self.engine.ledger.balance("treasury", "cash"), 0
        )


class CommandAdmissionTests(unittest.TestCase):
    def setUp(self):
        self.engine = P1Engine.from_profile(Profile.load())

    def test_valid_command_is_accepted_and_applied(self):
        result = self.engine.admit(command())
        self.assertEqual(result.status, C.ACCEPTED)
        self.assertEqual(result.code, C.OK)
        self.assertEqual(self.engine.doctrine, "domestic_restoration")
        self.assertEqual(self.engine.revision, 1)

    def test_same_id_same_payload_replays_original_result(self):
        first = self.engine.admit(command())
        second = self.engine.admit(command())
        self.assertEqual(first, second)
        self.assertEqual(self.engine.revision, 1)  # no second mutation
        self.assertEqual(len(self.engine.history), 1)

    def test_same_id_different_payload_conflicts(self):
        self.engine.admit(command())
        second = self.engine.admit(
            command(payload={"doctrine_id": "external_mutual_aid"})
        )
        self.assertEqual(second.status, C.REJECTED)
        self.assertEqual(second.code, C.COMMAND_ID_CONFLICT)
        self.assertEqual(self.engine.doctrine, "domestic_restoration")

    def test_stale_revision_rejected(self):
        self.engine.admit(command())
        result = self.engine.admit(
            command(command_id="civitas.p1:command/0002", expected_revision=0)
        )
        self.assertEqual(result.code, C.STALE_REVISION)

    def test_past_tick_rejected(self):
        self.engine.advance(5)
        rev = self.engine.revision
        result = self.engine.admit(
            command(command_id="civitas.p1:command/0003", expected_revision=rev, requested_tick=4)
        )
        self.assertEqual(result.code, C.PAST_TICK)

    def test_city_mismatch_rejected(self):
        result = self.engine.admit(command(city_id="civitas.p1:city/other"))
        self.assertEqual(result.code, C.CITY_MISMATCH)

    def test_wrong_version_rejected(self):
        result = self.engine.admit(command(version=2))
        self.assertEqual(result.code, C.UNSUPPORTED_VERSION)

    def test_malformed_envelope_rejected(self):
        bad = command()
        del bad["actor"]
        result = self.engine.admit(bad)
        self.assertEqual(result.code, C.INVALID_COMMAND)

    def test_unknown_command_type_is_unsupported(self):
        result = self.engine.admit(
            command(type="procure", payload={"resource_id": "steel"})
        )
        self.assertEqual(result.status, C.UNSUPPORTED)
        self.assertEqual(self.engine.revision, 0)

    def test_invalid_payload_enum_rejected(self):
        result = self.engine.admit(command(payload={"doctrine_id": "nirvana"}))
        self.assertEqual(result.code, C.INVALID_COMMAND)

    def test_power_priority_command(self):
        result = self.engine.admit(
            command(
                command_id="civitas.p1:command/power",
                type="set_power_priority",
                payload={"district_id": "north", "policy": "critical_first"},
            )
        )
        self.assertEqual(result.status, C.ACCEPTED)
        self.assertEqual(self.engine.power_policy["north"], "critical_first")

    def test_unknown_district_raises_before_mutation(self):
        with self.assertRaises(ValueError):
            self.engine.admit(
                command(
                    command_id="civitas.p1:command/district",
                    type="set_power_priority",
                    payload={"district_id": "west", "policy": "balanced"},
                )
            )
        self.assertEqual(self.engine.revision, 0)


class SnapshotTests(unittest.TestCase):
    def test_snapshot_contains_ledger_inventory_and_commands(self):
        engine = P1Engine.from_profile(Profile.load())
        engine.admit(command())
        snap = engine.snapshot()
        self.assertEqual(snap["tick"], 0)
        self.assertEqual(snap["revision"], 1)
        self.assertIn("treasury", snap["ledger"])
        self.assertEqual(len(snap["inventory"]), 136)
        self.assertEqual(snap["commands"], ["civitas.p1:command/0001"])


if __name__ == "__main__":
    unittest.main()
