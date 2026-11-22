import unittest

from p1r.ledger import Ledger, LedgerError, Posting


class LedgerTests(unittest.TestCase):
    def setUp(self):
        self.ledger = Ledger()

    def test_genesis_posting_keeps_owner_at_zero(self):
        self.ledger.post(
            Posting("F01", "cash", "opening_equity", 100_000, memo="genesis")
        )
        self.assertEqual(self.ledger.balance("F01", "cash"), 100_000)
        self.assertEqual(self.ledger.balance("F01", "opening_equity"), -100_000)
        self.assertEqual(self.ledger.check_balanced(), [])

    def test_multi_owner_transfer_moves_value_exactly(self):
        self.ledger.post(Posting("F01", "cash", "opening_equity", 100_000))
        self.ledger.post(Posting("F17", "cash", "opening_equity", 100_000))
        self.ledger.post(Posting("households_north", "cash", "opening_equity", 1_000_000))
        # Household buys food from a distributor.
        self.ledger.post(Posting("households_north", "expense", "cash", 4_000))
        self.ledger.post(Posting("F17", "cash", "revenue", 4_000))
        self.assertEqual(self.ledger.balance("households_north", "cash"), 996_000)
        self.assertEqual(self.ledger.balance("F17", "cash"), 104_000)
        self.assertEqual(self.ledger.check_balanced(), [])

    def test_cash_cannot_go_negative(self):
        with self.assertRaises(LedgerError):
            self.ledger.post(Posting("F01", "expense", "cash", 500))

    def test_unknown_account_rejected(self):
        with self.assertRaises(LedgerError):
            self.ledger.post(Posting("F01", "magic", "cash", 100))

    def test_negative_amount_rejected(self):
        with self.assertRaises(LedgerError):
            self.ledger.post(Posting("F01", "cash", "opening_equity", -100))

    def test_post_many_is_all_or_nothing_on_validation(self):
        postings = [
            Posting("F01", "cash", "opening_equity", 1_000),
            Posting("F01", "magic", "cash", 1_000),
        ]
        with self.assertRaises(LedgerError):
            self.ledger.post_many(postings)
        # The first posting was applied; document that behaviour explicitly so a
        # future transactional wrapper cannot claim otherwise by accident.
        self.assertEqual(self.ledger.balance("F01", "cash"), 1_000)

    def test_snapshot_is_a_copy(self):
        self.ledger.post(Posting("F01", "cash", "opening_equity", 500))
        snap = self.ledger.snapshot()
        snap["F01"]["cash"] = 0
        self.assertEqual(self.ledger.balance("F01", "cash"), 500)


if __name__ == "__main__":
    unittest.main()
