"""Double-entry ledger.

Every movement of value posts equal debits and credits under a named owner.
The invariant ``sum(balances for owner) == 0`` must hold for every owner at all
times, which is what makes "no money appears from nowhere" checkable.
"""

from __future__ import annotations

from dataclasses import dataclass

CASH = "cash"
INVENTORY = "inventory"
EQUIPMENT = "equipment"
WIP = "work_in_progress"
OPENING_EQUITY = "opening_equity"
PAYABLE = "payable"
ESCROW = "escrow"
RECEIVABLE = "receivable"
REVENUE = "revenue"
EXPENSE = "expense"
EQUITY = "equity"
FUND_OPERATING = "fund/operating"
FUND_CAPITAL = "fund/capital"
FUND_EMERGENCY = "fund/emergency"
ESCROW_HEALTH = "escrow/health"

ACCOUNT_KINDS = {
    CASH,
    INVENTORY,
    EQUIPMENT,
    WIP,
    OPENING_EQUITY,
    PAYABLE,
    ESCROW,
    RECEIVABLE,
    REVENUE,
    EXPENSE,
    EQUITY,
    FUND_OPERATING,
    FUND_CAPITAL,
    FUND_EMERGENCY,
    ESCROW_HEALTH,
}

# Balance-sheet sign convention: assets are positive, everything else negative.
_ASSET_ACCOUNTS = {
    CASH,
    INVENTORY,
    EQUIPMENT,
    WIP,
    RECEIVABLE,
    FUND_OPERATING,
    FUND_CAPITAL,
    FUND_EMERGENCY,
    ESCROW_HEALTH,
}


class LedgerError(ValueError):
    """Raised when a posting would corrupt the books."""


@dataclass(frozen=True)
class Posting:
    owner_id: str
    debit_account: str
    credit_account: str
    amount_minor: int
    memo: str = ""
    tick: int = 0


class Ledger:
    def __init__(self) -> None:
        self._balances: dict[tuple[str, str], int] = {}
        self._postings: list[Posting] = []

    # -- reads ----------------------------------------------------------

    def balance(self, owner_id: str, account: str) -> int:
        return self._balances.get((owner_id, account), 0)

    def owner_total(self, owner_id: str) -> int:
        return sum(v for (owner, _acct), v in self._balances.items() if owner == owner_id)

    def accounts(self, owner_id: str) -> dict[str, int]:
        return {
            acct: v
            for (owner, acct), v in sorted(self._balances.items())
            if owner == owner_id
        }

    @property
    def postings(self) -> tuple[Posting, ...]:
        return tuple(self._postings)

    # -- writes ---------------------------------------------------------

    def post(self, posting: Posting) -> None:
        self.post_many([posting])

    def post_many(self, postings: list[Posting]) -> None:
        for p in postings:
            if p.amount_minor < 0:
                raise LedgerError(f"negative posting amount for {p.owner_id}")
            if p.debit_account not in ACCOUNT_KINDS:
                raise LedgerError(f"unknown account {p.debit_account}")
            if p.credit_account not in ACCOUNT_KINDS:
                raise LedgerError(f"unknown account {p.credit_account}")
            if p.amount_minor == 0:
                continue
            self._apply(p.owner_id, p.debit_account, p.amount_minor)
            self._apply(p.owner_id, p.credit_account, -p.amount_minor)
            self._postings.append(p)

    def _apply(self, owner_id: str, account: str, delta: int) -> None:
        key = (owner_id, account)
        self._balances[key] = self._balances.get(key, 0) + delta
        if account in _ASSET_ACCOUNTS and self._balances[key] < 0:
            raise LedgerError(
                f"asset account {owner_id}.{account} would go negative "
                f"({self._balances[key]})"
            )

    # -- invariants -----------------------------------------------------

    def check_balanced(self) -> list[str]:
        """Every owner's accounts must net to zero. Returns problems, empty if sound."""
        problems = []
        owners = {owner for owner, _acct in self._balances}
        for owner in sorted(owners):
            total = self.owner_total(owner)
            if total != 0:
                problems.append(f"{owner}: accounts net to {total}, expected 0")
        return problems

    def snapshot(self) -> dict[str, dict[str, int]]:
        owners = sorted({owner for owner, _acct in self._balances})
        return {owner: self.accounts(owner) for owner in owners}


class InMemoryLedger(Ledger):
    """Alias kept for readability at call sites."""
