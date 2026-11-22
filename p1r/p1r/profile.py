"""Load and validate the canonical P1 profile.

The profile is the machine-readable contract. The engine never hardcodes
content: goods, recipes, firms, opening stock, equipment and genesis postings
all come from ``P1_PROFILE.json``.
"""

from __future__ import annotations

import json
import pathlib
from dataclasses import dataclass, field
from typing import Any

DATA_DIR = pathlib.Path(__file__).parent / "data"
DEFAULT_PROFILE_PATH = DATA_DIR / "P1_PROFILE.json"

EXPECTED_GOODS = 16
EXPECTED_RECIPES = 6
EXPECTED_FIRMS = 50
EXPECTED_FAMILIES = 6
EXPECTED_DEPARTMENTS = 6
EXPECTED_DISTRICTS = 2


@dataclass(frozen=True)
class Good:
    id: str
    unit: str
    mass_kg: int
    storage_class: str
    base_price_minor: int


@dataclass(frozen=True)
class Recipe:
    id: str
    inputs: dict[str, int]
    outputs: dict[str, int]
    skill: str
    workers: int
    work_points: int
    min_power_bp: int

    def nonfuel_input_mass(self, goods: dict[str, Good]) -> int:
        return sum(
            qty * goods[rid].mass_kg
            for rid, qty in self.inputs.items()
            if rid != "fuel"
        )

    def output_mass(self, goods: dict[str, Good]) -> int:
        return sum(qty * goods[rid].mass_kg for rid, qty in self.outputs.items())


@dataclass(frozen=True)
class OpeningLot:
    id: str
    owner_id: str
    custodian_id: str
    location_id: str
    resource_id: str
    quantity: int
    available: int
    reserved: int
    opening_unit_cost_minor: int
    age_ticks: int = 0
    warm_age_ticks: int = 0


@dataclass(frozen=True)
class GenesisPosting:
    owner_id: str
    debit_account: str
    credit_account: str
    amount_minor: int


@dataclass
class Profile:
    raw: dict[str, Any]
    goods: dict[str, Good]
    recipes: dict[str, Recipe]
    firms: list[dict[str, Any]]
    opening_lots: list[OpeningLot]
    genesis_postings: list[GenesisPosting]
    districts: dict[str, dict[str, Any]]
    rules: dict[str, Any]
    wages_minor_per_tick: dict[str, int]
    funds_minor: dict[str, int]
    external_entities: dict[str, dict[str, Any]] = field(default_factory=dict)

    @classmethod
    def load(cls, path: str | pathlib.Path | None = None) -> "Profile":
        p = pathlib.Path(path) if path else DEFAULT_PROFILE_PATH
        raw = json.loads(p.read_text(encoding="utf-8"))
        goods = {
            g["id"]: Good(
                id=g["id"],
                unit=g["unit"],
                mass_kg=g["mass_kg"],
                storage_class=g["storage_class"],
                base_price_minor=g["base_price_minor"],
            )
            for g in raw["goods"]
        }
        recipes = {
            r["id"]: Recipe(
                id=r["id"],
                inputs=dict(r["inputs"]),
                outputs=dict(r["outputs"]),
                skill=r["skill"],
                workers=r["workers"],
                work_points=r["work_points"],
                min_power_bp=r.get("min_power_bp", 5000),
            )
            for r in raw["recipes"]
        }
        lots = [
            OpeningLot(
                id=l["id"],
                owner_id=l["owner_id"],
                custodian_id=l["custodian_id"],
                location_id=l["location_id"],
                resource_id=l["resource_id"],
                quantity=l["quantity"],
                available=l["available"],
                reserved=l["reserved"],
                opening_unit_cost_minor=l["opening_unit_cost_minor"],
                age_ticks=l.get("age_ticks", 0),
                warm_age_ticks=l.get("warm_age_ticks", 0),
            )
            for l in raw["opening_stocks"]
        ]
        postings = [
            GenesisPosting(
                owner_id=p["owner_id"],
                debit_account=p["debit_account"],
                credit_account=p["credit_account"],
                amount_minor=p["amount_minor"],
            )
            for p in raw["opening_genesis_postings"]
        ]
        externals = {
            e["id"]: e for e in (raw.get("external_supplier"), raw.get("external_aid")) if e
        }
        return cls(
            raw=raw,
            goods=goods,
            recipes=recipes,
            firms=list(raw["firms"]),
            opening_lots=lots,
            genesis_postings=postings,
            districts={d["id"]: d for d in raw["districts"]},
            rules=raw["rules"],
            wages_minor_per_tick=raw["wages_minor_per_worker_tick"],
            funds_minor=raw["funds_minor"],
            external_entities=externals,
        )

    # -- validation -----------------------------------------------------

    def validate(self) -> list[str]:
        """Return a list of contract violations. Empty means the profile is coherent."""
        problems: list[str] = []
        problems += self._validate_counts()
        problems += self._validate_recipes()
        problems += self._validate_opening_stock()
        problems += self._validate_genesis()
        return problems

    def _validate_counts(self) -> list[str]:
        out = []
        checks = [
            ("goods", len(self.goods), EXPECTED_GOODS),
            ("recipes", len(self.recipes), EXPECTED_RECIPES),
            ("firms", len(self.firms), EXPECTED_FIRMS),
            ("families", len(self.raw["families"]), EXPECTED_FAMILIES),
            ("departments", len(self.raw["departments"]), EXPECTED_DEPARTMENTS),
            ("districts", len(self.districts), EXPECTED_DISTRICTS),
        ]
        for name, actual, expected in checks:
            if actual != expected:
                out.append(f"{name}: expected {expected}, found {actual}")
        firm_ids = [f["id"] for f in self.firms]
        if len(set(firm_ids)) != len(firm_ids):
            out.append("firms: duplicate firm ids")
        expected_ids = [f"F{i:02d}" for i in range(1, EXPECTED_FIRMS + 1)]
        if sorted(firm_ids) != expected_ids:
            out.append("firms: ids are not the contiguous F01..F50 sequence")
        return out

    def _validate_recipes(self) -> list[str]:
        out = []
        for recipe in self.recipes.values():
            local: list[str] = []
            for rid in list(recipe.inputs) + list(recipe.outputs):
                if rid not in self.goods:
                    local.append(f"recipe {recipe.id}: unknown resource {rid}")
            if recipe.work_points <= 0:
                local.append(f"recipe {recipe.id}: non-positive work points")
            if recipe.workers <= 0:
                local.append(f"recipe {recipe.id}: no workers required")
            if recipe.skill not in self.wages_minor_per_tick:
                local.append(f"recipe {recipe.id}: unknown skill {recipe.skill}")
            if not local:
                in_mass = recipe.nonfuel_input_mass(self.goods)
                out_mass = recipe.output_mass(self.goods)
                if in_mass != out_mass:
                    local.append(
                        f"recipe {recipe.id}: nonfuel mass does not balance "
                        f"({in_mass} kg in, {out_mass} kg out)"
                    )
            out.extend(local)
        return out

    def _validate_opening_stock(self) -> list[str]:
        out = []
        if len(self.opening_lots) != 136:
            out.append(f"opening_stocks: expected 136 lots, found {len(self.opening_lots)}")
        known_owners = {f["id"] for f in self.firms} | {
            "treasury",
            "households_north",
            "households_south",
            "external_supplier",
            "external_aid",
        }
        for lot in self.opening_lots:
            if lot.resource_id not in self.goods:
                out.append(f"opening lot {lot.id}: unknown resource {lot.resource_id}")
            if lot.owner_id not in known_owners:
                out.append(f"opening lot {lot.id}: unknown owner {lot.owner_id}")
            if lot.available + lot.reserved != lot.quantity:
                out.append(f"opening lot {lot.id}: available+reserved != quantity")
            if lot.opening_unit_cost_minor <= 0:
                out.append(f"opening lot {lot.id}: non-positive unit cost")
        return out

    def _validate_genesis(self) -> list[str]:
        """Every owner's opening equity must equal the assets it opened with.

        Asset accounts are cash, inventory, equipment and the named treasury
        funds. Inventory must separately match the declared opening stock, which
        is what stops a stock row and a posting from drifting apart.
        """
        out = []
        assets: dict[str, int] = {}
        inventory: dict[str, int] = {}
        equity: dict[str, int] = {}
        for p in self.genesis_postings:
            if p.credit_account != "opening_equity":
                out.append(
                    f"genesis {p.owner_id}: credit account {p.credit_account} "
                    "is not opening_equity"
                )
                continue
            equity[p.owner_id] = equity.get(p.owner_id, 0) + p.amount_minor
            assets[p.owner_id] = assets.get(p.owner_id, 0) + p.amount_minor
            if p.debit_account == "inventory":
                inventory[p.owner_id] = inventory.get(p.owner_id, 0) + p.amount_minor

        lot_value: dict[str, int] = {}
        for lot in self.opening_lots:
            lot_value[lot.owner_id] = lot_value.get(lot.owner_id, 0) + (
                lot.quantity * lot.opening_unit_cost_minor
            )
        for owner_id, entity in self.external_entities.items():
            lot_value[owner_id] = entity["opening_inventory_value_minor"]

        for owner_id in sorted(set(lot_value) | set(inventory)):
            expected = lot_value.get(owner_id, 0)
            if inventory.get(owner_id, 0) != expected:
                out.append(
                    f"genesis {owner_id}: inventory debit {inventory.get(owner_id, 0)} "
                    f"!= opening stock value {expected}"
                )
        for owner_id in sorted(equity):
            if equity[owner_id] != assets.get(owner_id, 0):
                out.append(
                    f"genesis {owner_id}: opening equity {equity[owner_id]} "
                    f"!= assets {assets.get(owner_id, 0)}"
                )
        return out

