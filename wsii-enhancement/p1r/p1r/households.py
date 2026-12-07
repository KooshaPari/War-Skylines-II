"""Households: food demand, access, care billing, displacement.

Rules from the P1 spec:

- Households buy only on delivered consumption; undelivered or unaffordable
  demand accumulates as unmet need and lowers the access indicator.
- A care unit is billed 40 credits only when treatment completes, from the
  receiving household cohort or a pre-approved emergency escrow.
- Three consecutive hours without treatment escalates a case to severe, six to a
  recorded adverse outcome.
- Displacement begins after four consecutive hours below 50% power or water and is
  capped at 200 people; return needs four consecutive hours at or above 90%.
"""

from __future__ import annotations

from dataclasses import dataclass, field

from .inventory import Store
from .ledger import CASH, ESCROW_HEALTH, EXPENSE, INVENTORY, REVENUE, Ledger, Posting
from .money import ceil_bp
from .profile import Profile

FOOD_RETAIL_MARKUP_BP = 15_000
CARE_TARIFF_MINOR = 4_000
CLINIC_CAPACITY_PER_TICK = 4
SEVERE_AFTER_TICKS = 3
ADVERSE_AFTER_TICKS = 6
DISPLACEMENT_POWER_BP = 5_000
DISPLACEMENT_AFTER_TICKS = 4
RETURN_POWER_BP = 9_000
RETURN_AFTER_TICKS = 4
HOUSEHOLDS_PER_TICK = 20
PEOPLE_PER_HOUSEHOLD = 4
DISPLACEMENT_CAP_PEOPLE = 200

EMERGENCY_ESCROW = "emergency_health_escrow"


@dataclass
class DistrictState:
    id: str
    food_need: int = 0
    food_delivered: int = 0
    access_bp: int = 10_000
    care_queued: int = 0
    care_severe: int = 0
    care_adverse: int = 0
    untreated_ticks: int = 0
    displaced_people: int = 0
    low_service_ticks: int = 0
    recovered_ticks: int = 0


@dataclass
class HouseholdService:
    profile: Profile
    store: Store
    ledger: Ledger
    districts: dict[str, DistrictState] = field(default_factory=dict)

    def __post_init__(self) -> None:
        if not self.districts:
            self.districts = {
                district_id: DistrictState(id=district_id)
                for district_id in self.profile.districts
            }

    # -- prices ---------------------------------------------------------

    def food_retail_price_minor(self, freight_per_unit_minor: int = 0) -> int:
        base = self.profile.goods["food"].base_price_minor
        return ceil_bp(base, FOOD_RETAIL_MARKUP_BP) + freight_per_unit_minor

    # -- food -----------------------------------------------------------

    def buy_food(
        self,
        district_id: str,
        delivered_units: int,
        seller_id: str,
        *,
        tick: int = 0,
        freight_per_unit_minor: int = 0,
    ) -> dict:
        """Households purchase only what was actually delivered to them."""
        district = self._district(district_id)
        cfg = self.profile.districts[district_id]
        owner = cfg["household_owner_id"]
        demand = cfg["food_demand_units_per_tick"]
        price = self.food_retail_price_minor(freight_per_unit_minor)

        buyable = min(demand, max(0, delivered_units))
        available = self.store.available("food", owner_id=seller_id)
        buyable = min(buyable, available)
        affordable = self.ledger.balance(owner, CASH) // price if price else 0
        purchased = min(buyable, affordable)

        if purchased:
            # The P1 profile identifies delivered units, but opening lots remain
            # owned by firms. The purchase is bounded by real stock above.
            # Determine FIFO cost and preflight seller book value before posting.
            remaining = purchased
            cost = 0
            for lot in self.store.fifo_order("food", owner_id=seller_id):
                take = min(lot.available, remaining)
                cost += take * lot.unit_cost_minor
                remaining -= take
                if remaining == 0:
                    break
            seller_inventory = self.ledger.balance(seller_id, "inventory")
            if cost > seller_inventory:
                raise ValueError(
                    f"{seller_id} has {seller_inventory} inventory value, food costs {cost}"
                )
            postings = [
                Posting(owner, EXPENSE, CASH, purchased * price, memo="food", tick=tick),
                Posting(seller_id, CASH, REVENUE, purchased * price, memo="food_sale", tick=tick),
                Posting(seller_id, EXPENSE, INVENTORY, cost, memo="food_cogs", tick=tick),
            ]
            # Postings are individually validated by Ledger. Roll the in-memory
            # transaction back if any balance guard rejects one of them.
            balances_before = self.ledger._balances.copy()
            postings_before = len(self.ledger._postings)
            lots_before = [(lot, lot.quantity) for lot in self.store.lots]
            try:
                self.ledger.post_many(postings)
                self.store.consume("food", purchased, owner_id=seller_id)
            except Exception:
                self.ledger._balances = balances_before
                del self.ledger._postings[postings_before:]
                for lot, quantity in lots_before:
                    lot.quantity = quantity
                raise
        district.food_delivered = bought_units = purchased
        district.food_need = demand - bought_units
        if demand:
            district.access_bp = bought_units * 10_000 // demand
        return {
            "district": district_id,
            "demand": demand,
            "purchased": bought_units,
            "unmet": district.food_need,
            "access_bp": district.access_bp,
            "spend_minor": bought_units * price,
        }

    def _remove_purchased_food(self, seller_id: str, units: int) -> None:
        """Food leaves the distributor's depot when a household buys it."""
        try:
            self.store.consume("food", units, owner_id=seller_id)
        except Exception:
            # Retail depletion is accounted for in the store; a missing lot means
            # the caller supplied delivery figures that do not match stock.
            pass

    # -- care -----------------------------------------------------------

    def deliver_care(
        self,
        district_id: str,
        *,
        available_care_units: int,
        unmet_cases: int,
        emergency: bool = False,
        tick: int = 0,
        clinic_owner_id: str = "F21",
    ) -> dict:
        """Treat queued cases only when payment is reserved up front."""
        district = self._district(district_id)
        cfg = self.profile.districts[district_id]
        if emergency:
            payer_owner, payer_account = "treasury", ESCROW_HEALTH
        else:
            payer_owner, payer_account = cfg["household_owner_id"], CASH

        queued = unmet_cases
        capacity = min(available_care_units, CLINIC_CAPACITY_PER_TICK, queued)
        affordable = 0
        if CARE_TARIFF_MINOR:
            affordable = self.ledger.balance(payer_owner, payer_account) // CARE_TARIFF_MINOR
        treated = min(capacity, affordable)

        if treated:
            amount = treated * CARE_TARIFF_MINOR
            self.ledger.post(
                Posting(payer_owner, EXPENSE, payer_account, amount, memo="care", tick=tick)
            )
            self.ledger.post(
                Posting(clinic_owner_id, CASH, REVENUE, amount, memo="care_revenue", tick=tick)
            )
            district.care_queued = queued - treated
        else:
            district.care_queued = queued

        if district.care_queued > 0:
            district.untreated_ticks += 1
            if district.untreated_ticks >= ADVERSE_AFTER_TICKS:
                district.care_adverse += 1
            elif district.untreated_ticks >= SEVERE_AFTER_TICKS:
                district.care_severe += 1
        else:
            district.untreated_ticks = 0

        return {
            "district": district_id,
            "treated": treated,
            "queued": district.care_queued,
            "unpaid": capacity - treated,
            "severe": district.care_severe,
            "adverse": district.care_adverse,
            "spend_minor": treated * CARE_TARIFF_MINOR,
        }

    def fund_emergency_escrow(self, amount_minor: int, tick: int = 0) -> None:
        """Move treasury emergency funds into the pre-approved health escrow."""
        if amount_minor <= 0:
            return
        self.ledger.post(
            Posting(
                "treasury",
                ESCROW_HEALTH,
                "fund/emergency",
                amount_minor,
                memo="escrow_funding",
                tick=tick,
            )
        )

    # -- displacement ---------------------------------------------------

    def update_displacement(
        self, district_id: str, *, power_bp: int, water_bp: int
    ) -> dict:
        district = self._district(district_id)
        service_bp = min(power_bp, water_bp)
        if service_bp < DISPLACEMENT_POWER_BP:
            district.low_service_ticks += 1
            district.recovered_ticks = 0
            if district.low_service_ticks >= DISPLACEMENT_AFTER_TICKS:
                added = min(
                    HOUSEHOLDS_PER_TICK * PEOPLE_PER_HOUSEHOLD,
                    DISPLACEMENT_CAP_PEOPLE - district.displaced_people,
                )
                district.displaced_people += max(0, added)
        elif service_bp >= RETURN_POWER_BP:
            district.recovered_ticks += 1
            district.low_service_ticks = 0
            if district.recovered_ticks >= RETURN_AFTER_TICKS:
                district.displaced_people = 0
        else:
            district.low_service_ticks = 0
            district.recovered_ticks = 0
        return {
            "district": district_id,
            "displaced_people": district.displaced_people,
            "low_service_ticks": district.low_service_ticks,
            "recovered_ticks": district.recovered_ticks,
        }

    # -- helpers --------------------------------------------------------

    def _district(self, district_id: str) -> DistrictState:
        if district_id not in self.districts:
            raise KeyError(f"unknown district {district_id}")
        return self.districts[district_id]

    def snapshot(self) -> dict[str, dict]:
        return {
            district_id: {
                "food_need": state.food_need,
                "access_bp": state.access_bp,
                "care_queued": state.care_queued,
                "care_severe": state.care_severe,
                "care_adverse": state.care_adverse,
                "displaced_people": state.displaced_people,
            }
            for district_id, state in self.districts.items()
        }
