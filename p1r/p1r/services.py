"""Lifeline service math: power allocation, water buffering, clinic power.

All values are integer basis points (0..10_000) per the P1 numeric rules. No
floats, no normalisation that hides rationing.
"""

from __future__ import annotations

from dataclasses import dataclass

BASIS_POINTS = 10_000

CRITICAL_DEMAND_UNITS = 40
INDUSTRIAL_DEMAND_UNITS = 60
TOTAL_DEMAND_UNITS = CRITICAL_DEMAND_UNITS + INDUSTRIAL_DEMAND_UNITS
CRITICAL_FIRST_INDUSTRIAL_CAP = 36

WATER_DEMAND_UNITS = 40
WATER_RESERVOIR_CAPACITY = 80
WATER_PUMP_CAPACITY = 60
WATER_MIN_POWER_BP = 5_000

CLINIC_BACKUP_BURN_PER_TICK = 2

BALANCED = "balanced"
CRITICAL_FIRST = "critical_first"


@dataclass(frozen=True)
class PowerService:
    supply_units: int
    delivered_critical: int
    delivered_industrial: int
    critical_bp: int
    industrial_bp: int

    @property
    def aggregate_bp(self) -> int:
        delivered = self.delivered_critical + self.delivered_industrial
        return delivered * BASIS_POINTS // TOTAL_DEMAND_UNITS


def grid_supply_units(condition_bp: int, feed_units: int = 100) -> int:
    """Supply is min(feed capacity, substation condition x 100 units), capped at 100."""
    conditioned = condition_bp * 100 // BASIS_POINTS
    return max(0, min(feed_units, conditioned, TOTAL_DEMAND_UNITS))


def allocate_power(supply_units: int, policy: str = BALANCED) -> PowerService:
    """Split available power between critical and industrial demand.

    ``balanced`` scales both demands proportionally.
    ``critical_first`` serves all critical demand first, then industry up to its cap.
    """
    supply = max(0, min(supply_units, TOTAL_DEMAND_UNITS))
    if policy == CRITICAL_FIRST:
        critical = min(supply, CRITICAL_DEMAND_UNITS)
        remaining = supply - critical
        industrial = min(remaining, CRITICAL_FIRST_INDUSTRIAL_CAP)
    elif policy == BALANCED:
        # Proportional: same fraction of each demand is served.
        critical = supply * CRITICAL_DEMAND_UNITS // TOTAL_DEMAND_UNITS
        industrial = supply - critical
    else:
        raise ValueError(f"unknown power policy {policy}")
    return PowerService(
        supply_units=supply,
        delivered_critical=critical,
        delivered_industrial=industrial,
        critical_bp=critical * BASIS_POINTS // CRITICAL_DEMAND_UNITS,
        industrial_bp=industrial * BASIS_POINTS // INDUSTRIAL_DEMAND_UNITS,
    )


@dataclass(frozen=True)
class WaterStep:
    delivered_units: int
    service_bp: int
    reservoir_units: int
    pumped_units: int
    treatment_credits: int | None


def water_step(
    critical_power_bp: int,
    reservoir_units: int,
    *,
    demand_units: int = WATER_DEMAND_UNITS,
    capacity_units: int = WATER_RESERVOIR_CAPACITY,
    pump_capacity: int = WATER_PUMP_CAPACITY,
    treatment_credits: int | None = None,
    chemicals_available: int = 0,
) -> WaterStep:
    """One hour of water service.

    The pump stops below 50% critical power. The reservoir covers deficits, so a
    district with a full reservoir survives exactly ``capacity / demand`` hours.
    """
    reservoir = max(0, min(reservoir_units, capacity_units))
    pump_on = critical_power_bp >= WATER_MIN_POWER_BP
    pumped = 0
    credits = treatment_credits

    if pump_on:
        headroom = max(0, capacity_units - reservoir)
        pumped = min(pump_capacity * critical_power_bp // BASIS_POINTS, demand_units + headroom)
        if credits is not None:
            pumped = min(pumped, max(0, credits))
            credits -= pumped
        elif chemicals_available <= 0 and treatment_credits is None:
            # No treatment credit source at all: the pump cannot treat water.
            pumped = 0
        reservoir = min(capacity_units, reservoir + pumped)

    delivered = min(demand_units, reservoir)
    reservoir -= delivered
    service_bp = delivered * BASIS_POINTS // demand_units
    return WaterStep(
        delivered_units=delivered,
        service_bp=service_bp,
        reservoir_units=reservoir,
        pumped_units=pumped,
        treatment_credits=credits,
    )


def clinic_power_bp(grid_aggregate_bp: int, backup_fuel_units: int) -> tuple[int, int]:
    """Clinic power and the fuel drawn this hour.

    A fuelled backup covers the full clinic load at 2 fuel units per hour. When it
    runs out, the clinic falls back to whatever grid service exists.
    """
    if backup_fuel_units >= CLINIC_BACKUP_BURN_PER_TICK:
        return BASIS_POINTS, CLINIC_BACKUP_BURN_PER_TICK
    return grid_aggregate_bp, 0


def health_service_bp(
    *,
    medicine_fill_bp: int,
    clinician_fill_bp: int,
    clinic_power_bp_value: int,
    water_service_bp_value: int,
) -> int:
    """Treatment fraction is the minimum of medicine, staff, power and water."""
    return min(
        medicine_fill_bp,
        clinician_fill_bp,
        clinic_power_bp_value,
        water_service_bp_value,
    )
