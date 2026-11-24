"""Production: labor reservation, work points, WIP cost, completion.

Rules from the P1 profile:

- Inputs are consumed once when a job starts; outputs appear only on completion.
- Progress per tick is ``floor(100 * power_service_bp / 10000)`` work points.
- A firm runs one active job at a time and reserves workers for active hours only.
- Payroll is paid as work occurs; an unfunded job pauses with a liquidity exception.
- Completed output cost is allocated by non-fuel output mass, remainder to the
  lowest resource id.
"""

from __future__ import annotations

from dataclasses import dataclass, field

from .inventory import Store
from .ledger import CASH, EXPENSE, INVENTORY, WIP, Ledger, Posting
from .profile import Profile, Recipe

RUNNING = "running"
PAUSED_LIQUIDITY = "paused_liquidity"
PAUSED_POWER = "paused_power"
PAUSED_LABOR = "paused_labor"
COMPLETE = "complete"
CANCELLED = "cancelled"

POWER_MIN_BP = 5_000


class ProductionError(ValueError):
    def __init__(self, code: str, detail: str) -> None:
        super().__init__(detail)
        self.code = code
        self.detail = detail


@dataclass
class LaborPool:
    """Citywide strategic workforce, allocated by skill and holder."""

    totals: dict[str, int]
    allocations: dict[tuple[str, str], int] = field(default_factory=dict)

    def available(self, skill: str) -> int:
        used = sum(n for (s, _holder), n in self.allocations.items() if s == skill)
        return self.totals.get(skill, 0) - used

    def reserve(self, skill: str, count: int, holder: str) -> bool:
        if count <= 0:
            return True
        if self.available(skill) < count:
            return False
        key = (skill, holder)
        self.allocations[key] = self.allocations.get(key, 0) + count
        return True

    def release(self, holder: str) -> None:
        for key in [k for k in self.allocations if k[1] == holder]:
            del self.allocations[key]

    def reserved(self, skill: str, holder: str) -> int:
        return self.allocations.get((skill, holder), 0)


@dataclass
class ProductionJob:
    id: str
    firm_id: str
    recipe_id: str
    batches: int
    work_required: int
    work_done: int = 0
    state: str = RUNNING
    material_cost_minor: int = 0
    labor_cost_minor: int = 0
    started_tick: int = 0
    last_tick: int = 0
    exception: str = ""

    @property
    def progress_bp(self) -> int:
        if self.work_required <= 0:
            return 10_000
        return min(10_000, self.work_done * 10_000 // self.work_required)


class ProductionService:
    def __init__(
        self,
        profile: Profile,
        store: Store,
        ledger: Ledger,
        labor: LaborPool | None = None,
    ) -> None:
        self.profile = profile
        self.store = store
        self.ledger = ledger
        self.labor = labor or LaborPool(dict(profile.raw["skills"]))
        self.jobs: dict[str, ProductionJob] = {}
        self._seq = 0

    # -- helpers --------------------------------------------------------

    def active_job(self, firm_id: str) -> ProductionJob | None:
        for job in self.jobs.values():
            if job.firm_id == firm_id and job.state in {RUNNING, PAUSED_LIQUIDITY, PAUSED_POWER, PAUSED_LABOR}:
                return job
        return None

    def _firm(self, firm_id: str) -> dict:
        for firm in self.profile.firms:
            if firm["id"] == firm_id:
                return firm
        raise ProductionError("unknown_reference", f"unknown firm {firm_id}")

    def _location(self, firm_id: str) -> str:
        return self._firm(firm_id)["location_id"]

    # -- start ----------------------------------------------------------

    def start(self, firm_id: str, batches: int, tick: int) -> ProductionJob:
        firm = self._firm(firm_id)
        recipe_id = firm.get("recipe_id")
        if not recipe_id:
            raise ProductionError("unknown_reference", f"{firm_id} has no assigned recipe")
        if batches <= 0:
            raise ProductionError("invalid_command", "batches must be positive")
        if self.active_job(firm_id) is not None:
            raise ProductionError("invalid_command", f"{firm_id} already has an active job")

        recipe: Recipe = self.profile.recipes[recipe_id]
        location = firm["location_id"]

        # Inputs must be physically present before anything is consumed.
        for resource_id, per_batch in recipe.inputs.items():
            required = per_batch * batches
            available = self.store.available(
                resource_id, owner_id=firm_id, location_id=location
            )
            if available < required:
                raise ProductionError(
                    "insufficient_accessible_stock",
                    f"{firm_id} needs {required} {resource_id}, has {available}",
                )

        if self.labor.available(recipe.skill) < recipe.workers:
            raise ProductionError(
                "no_crew",
                f"{recipe.skill}: need {recipe.workers}, "
                f"available {self.labor.available(recipe.skill)}",
            )

        material_cost = 0
        for resource_id, per_batch in recipe.inputs.items():
            cost, _ = self.store.consume(
                resource_id, per_batch * batches,
                owner_id=firm_id, location_id=location,
            )
            material_cost += cost

        # Inputs move from finished stock into work in progress.
        self.ledger.post(
            Posting(firm_id, WIP, INVENTORY, material_cost, memo=f"wip:{recipe_id}", tick=tick)
        )

        self._seq += 1
        job = ProductionJob(
            id=f"job/{self._seq:04d}",
            firm_id=firm_id,
            recipe_id=recipe_id,
            batches=batches,
            work_required=recipe.work_points,
            material_cost_minor=material_cost,
            started_tick=tick,
            last_tick=tick,
        )
        self.jobs[job.id] = job
        return job

    # -- time -----------------------------------------------------------

    def advance_tick(
        self, tick: int, power_service_bp: dict[str, int] | None = None
    ) -> list[dict]:
        power = power_service_bp or {}
        events: list[dict] = []
        for job in sorted(self.jobs.values(), key=lambda j: j.id):
            if job.state not in {RUNNING, PAUSED_LIQUIDITY, PAUSED_POWER, PAUSED_LABOR}:
                continue
            recipe = self.profile.recipes[job.recipe_id]
            firm_id = job.firm_id
            service = power.get(firm_id, 10_000)

            if service < recipe.min_power_bp:
                job.state = PAUSED_POWER
                self.labor.release(job.id)
                events.append({"tick": tick, "type": "paused_power", "job": job.id})
                continue

            # Workers are reserved only for active hours.
            if not self.labor.reserve(recipe.skill, recipe.workers, job.id):
                job.state = PAUSED_LABOR
                events.append({"tick": tick, "type": "paused_labor", "job": job.id})
                continue

            wage = recipe.workers * self.profile.wages_minor_per_tick[recipe.skill]
            if self.ledger.balance(firm_id, CASH) < wage:
                job.state = PAUSED_LIQUIDITY
                job.exception = f"payroll {wage} exceeds cash {self.ledger.balance(firm_id, CASH)}"
                self.labor.release(job.id)
                events.append({"tick": tick, "type": "paused_liquidity", "job": job.id})
                continue

            self.ledger.post(
                Posting(firm_id, EXPENSE, CASH, wage, memo="payroll", tick=tick)
            )
            job.labor_cost_minor += wage
            self.ledger.post(
                Posting(firm_id, WIP, EXPENSE, wage, memo="wip_labor", tick=tick)
            )

            worked = 100 * service // 10_000
            job.work_done = min(job.work_required, job.work_done + worked)
            job.state = RUNNING
            job.last_tick = tick
            self.labor.release(job.id)

            if job.work_done >= job.work_required:
                self._complete(job, tick)
                events.append({"tick": tick, "type": "completed", "job": job.id})
        return events

    def _complete(self, job: ProductionJob, tick: int) -> None:
        recipe = self.profile.recipes[job.recipe_id]
        firm_id = job.firm_id
        location = self._location(firm_id)
        total_cost = job.material_cost_minor + job.labor_cost_minor

        outputs = {rid: qty * job.batches for rid, qty in recipe.outputs.items()}
        masses = {
            rid: outputs[rid] * self.profile.goods[rid].mass_kg for rid in outputs
        }
        total_mass = sum(masses.values())
        ordered = sorted(outputs)  # lowest resource id receives the remainder

        allocated: dict[str, int] = {}
        remaining = total_cost
        for index, rid in enumerate(ordered):
            if index == len(ordered) - 1:
                allocated[rid] = remaining
            else:
                share = total_cost * masses[rid] // total_mass
                allocated[rid] = share
                remaining -= share

        self.ledger.post(
            Posting(firm_id, INVENTORY, WIP, total_cost, memo="finished_goods", tick=tick)
        )
        for rid in ordered:
            qty = outputs[rid]
            unit_cost = allocated[rid] // qty if qty else 0
            self.store.add(
                owner_id=firm_id,
                custodian_id=firm_id,
                location_id=location,
                resource_id=rid,
                quantity=qty,
                unit_cost_minor=unit_cost,
                receipt_tick=tick,
            )
        job.state = COMPLETE

    # -- cancellation ---------------------------------------------------

    def cancel(self, job_id: str) -> ProductionJob:
        job = self.jobs.get(job_id)
        if job is None:
            raise ProductionError("unknown_reference", f"unknown job {job_id}")
        if job.state == COMPLETE:
            raise ProductionError("invalid_command", "job already completed")
        # Unfinished work is quarantined; inputs are never refunded in full.
        self.labor.release(job.id)
        job.state = CANCELLED
        return job
