"""Recovery projects: escrowed, multi-stage work that restores capacity.

Reproduces the F2 micro-oracle: a substation replacement escrows 200 credits
(20,000 minor), installs over four staffed hours, inspects for one hour, and only
reaches full condition after inspection. Cancelling after two install hours
consumes 8,000 minor and refunds 12,000.

Escrow is split evenly across declared stages, which is what makes the partial
refund exact rather than arbitrary.
"""

from __future__ import annotations

from dataclasses import dataclass, field

from .inventory import Store
from .ledger import CASH, ESCROW, Ledger, Posting
from .profile import Profile

RUNNING = "running"
AWAITING_INSPECTION = "awaiting_inspection"
COMPLETE = "complete"
CANCELLED = "cancelled"

REPAIR = "repair"


@dataclass
class ProjectSpec:
    """One authored recovery action."""

    id: str
    inputs: dict[str, int]
    skill: str
    workers: int
    install_ticks: int
    inspection_ticks: int
    inspection_workers: int
    escrow_minor: int
    condition_from_bp: int
    condition_to_bp: int

    @property
    def total_ticks(self) -> int:
        return self.install_ticks + self.inspection_ticks

    def per_tick_minor(self) -> int:
        return self.escrow_minor // self.total_ticks


SUBSTATION_REPLACEMENT = ProjectSpec(
    id="permanent_substation_replacement",
    inputs={"transformer": 1, "electrical_parts": 2},
    skill="electricians",
    workers=4,
    install_ticks=4,
    inspection_ticks=1,
    inspection_workers=2,
    escrow_minor=20_000,
    condition_from_bp=4_000,
    condition_to_bp=10_000,
)

PROJECTS = {SUBSTATION_REPLACEMENT.id: SUBSTATION_REPLACEMENT}


class ProjectError(ValueError):
    def __init__(self, code: str, detail: str) -> None:
        super().__init__(detail)
        self.code = code
        self.detail = detail


@dataclass
class Project:
    id: str
    spec_id: str
    payer_id: str
    payer_account: str
    site_id: str
    location_id: str
    install_done: int = 0
    inspection_done: int = 0
    paid_minor: int = 0
    state: str = RUNNING
    condition_bp: int = 4_000
    started_tick: int = 0
    last_tick: int = 0

    @property
    def stage(self) -> str:
        return "inspection" if self.install_done >= 0 and self.inspection_done else "install"


@dataclass
class ProjectService:
    profile: Profile
    store: Store
    ledger: Ledger
    labor_totals: dict[str, int] = field(default_factory=dict)
    projects: dict[str, Project] = field(default_factory=dict)
    _seq: int = 0

    def __post_init__(self) -> None:
        if not self.labor_totals:
            self.labor_totals = dict(self.profile.raw["skills"])

    # -- start ----------------------------------------------------------

    def start(
        self,
        *,
        spec_id: str,
        payer_id: str,
        payer_account: str = CASH,
        site_id: str,
        owner_id: str,
        location_id: str,
        condition_bp: int = 4_000,
        tick: int = 0,
    ) -> Project:
        spec = PROJECTS.get(spec_id)
        if spec is None:
            raise ProjectError("unknown_reference", f"unknown project {spec_id}")

        available = self.labor_totals.get(spec.skill, 0)
        if available < spec.workers:
            raise ProjectError(
                "no_crew", f"{spec.skill}: need {spec.workers}, available {available}"
            )
        for resource_id, quantity in spec.inputs.items():
            held = self.store.available(
                resource_id, owner_id=owner_id, location_id=location_id
            )
            if held < quantity:
                raise ProjectError(
                    "insufficient_accessible_stock",
                    f"needs {quantity} {resource_id} at {location_id}, has {held}",
                )
        if self.ledger.balance(payer_id, payer_account) < spec.escrow_minor:
            raise ProjectError(
                "insufficient_liquidity",
                f"{payer_id}.{payer_account} has "
                f"{self.ledger.balance(payer_id, payer_account)} < {spec.escrow_minor}",
            )

        consumed_cost = 0
        for resource_id, quantity in spec.inputs.items():
            cost, _ = self.store.consume(
                resource_id, quantity, owner_id=owner_id, location_id=location_id
            )
            consumed_cost += cost
        if consumed_cost:
            # Committed material leaves stock and becomes project cost.
            self.ledger.post(
                Posting(
                    owner_id,
                    "expense",
                    "inventory",
                    consumed_cost,
                    memo=f"project_inputs:{spec_id}",
                    tick=tick,
                )
            )
        self.ledger.post(
            Posting(
                payer_id,
                ESCROW,
                payer_account,
                spec.escrow_minor,
                memo="project_escrow",
                tick=tick,
            )
        )

        self._seq += 1
        project = Project(
            id=f"project/{self._seq:04d}",
            spec_id=spec_id,
            payer_id=payer_id,
            payer_account=payer_account,
            site_id=site_id,
            location_id=location_id,
            condition_bp=condition_bp,
            started_tick=tick,
            last_tick=tick,
        )
        self.projects[project.id] = project
        return project

    # -- time -----------------------------------------------------------

    def advance_tick(self, tick: int, *, crew_available: bool = True) -> list[dict]:
        events: list[dict] = []
        for project in sorted(self.projects.values(), key=lambda p: p.id):
            if project.state in {COMPLETE, CANCELLED}:
                continue
            spec = PROJECTS[project.spec_id]
            if not crew_available:
                events.append({"tick": tick, "type": "stalled", "project": project.id})
                continue

            step_cost = spec.per_tick_minor()
            project.paid_minor += step_cost
            self.ledger.post(
                Posting(
                    project.payer_id,
                    "expense",
                    ESCROW,
                    step_cost,
                    memo=f"project_step:{project.spec_id}",
                    tick=tick,
                )
            )
            project.last_tick = tick

            if project.install_done < spec.install_ticks:
                project.install_done += 1
                project.state = RUNNING
                events.append({"tick": tick, "type": "install", "project": project.id})
                continue

            project.inspection_done += 1
            if project.inspection_done >= spec.inspection_ticks:
                project.condition_bp = spec.condition_to_bp
                project.state = COMPLETE
                events.append({"tick": tick, "type": "complete", "project": project.id})
            else:
                project.state = AWAITING_INSPECTION
                events.append({"tick": tick, "type": "inspection", "project": project.id})
        return events

    # -- cancel ---------------------------------------------------------

    def cancel(self, project_id: str, tick: int = 0) -> Project:
        project = self.projects.get(project_id)
        if project is None:
            raise ProjectError("unknown_reference", f"unknown project {project_id}")
        if project.state == COMPLETE:
            raise ProjectError("invalid_command", "project already complete")
        spec = PROJECTS[project.spec_id]
        refund = spec.escrow_minor - project.paid_minor
        if refund > 0:
            self.ledger.post(
                Posting(
                    project.payer_id,
                    project.payer_account,
                    ESCROW,
                    refund,
                    memo="project_refund",
                    tick=tick,
                )
            )
        project.state = CANCELLED
        return project
