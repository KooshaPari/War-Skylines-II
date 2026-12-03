import unittest

from p1r.services import (
    BALANCED,
    CRITICAL_FIRST,
    allocate_power,
    clinic_power_bp,
    grid_supply_units,
    health_service_bp,
    water_step,
)


class PowerTests(unittest.TestCase):
    def test_condition_maps_to_supply_units(self):
        self.assertEqual(grid_supply_units(10_000), 100)
        self.assertEqual(grid_supply_units(4_000), 40)
        self.assertEqual(grid_supply_units(0), 0)

    def test_balanced_at_40_supply(self):
        svc = allocate_power(40, BALANCED)
        self.assertEqual(svc.delivered_critical, 16)
        self.assertEqual(svc.delivered_industrial, 24)
        self.assertEqual(svc.critical_bp, 4_000)
        self.assertEqual(svc.aggregate_bp, 4_000)

    def test_critical_first_at_40_supply_is_the_documented_oracle(self):
        # Spec: "At 40 supply under critical-first, critical service is 100%,
        # industrial 0%, aggregate 40%."
        svc = allocate_power(40, CRITICAL_FIRST)
        self.assertEqual(svc.critical_bp, 10_000)
        self.assertEqual(svc.industrial_bp, 0)
        self.assertEqual(svc.aggregate_bp, 4_000)

    def test_critical_first_caps_industrial_at_36(self):
        svc = allocate_power(100, CRITICAL_FIRST)
        self.assertEqual(svc.delivered_critical, 40)
        self.assertEqual(svc.delivered_industrial, 36)
        self.assertEqual(svc.industrial_bp, 6_000)


class WaterTests(unittest.TestCase):
    def test_pump_off_below_half_power_and_reservoir_drains(self):
        reservoir = 80
        services = []
        for _ in range(4):
            step = water_step(4_000, reservoir)
            services.append(step.service_bp)
            reservoir = step.reservoir_units
            self.assertEqual(step.pumped_units, 0)
        self.assertEqual(services, [10_000, 10_000, 0, 0])

    def test_pump_on_refills_from_surplus(self):
        step = water_step(10_000, 40, treatment_credits=200)
        self.assertEqual(step.delivered_units, 40)
        self.assertEqual(step.pumped_units, 60)  # pump capacity, capped by credits only
        self.assertEqual(step.reservoir_units, 40)

    def test_pump_stops_without_treatment_credit(self):
        step = water_step(10_000, 80, treatment_credits=0)
        self.assertEqual(step.pumped_units, 0)
        self.assertEqual(step.service_bp, 10_000)  # reservoir still covers demand
        self.assertEqual(step.reservoir_units, 40)


class ClinicTests(unittest.TestCase):
    def test_backup_burns_two_fuel_per_hour(self):
        self.assertEqual(clinic_power_bp(4_000, 6), (10_000, 2))
        self.assertEqual(clinic_power_bp(4_000, 1), (4_000, 0))


class F3OracleTests(unittest.TestCase):
    """Reproduce the F3 micro-oracle from the profile exactly.

    Grid condition 40%, balanced policy, one hour of reservoir headroom, clinic
    backup fuel 6 burned at 2 per hour.
    """

    def test_f3_sequence(self):
        supply = grid_supply_units(4_000)
        power = allocate_power(supply, BALANCED)
        grid_bp = power.aggregate_bp
        self.assertEqual(grid_bp, 4_000)

        reservoir = 80
        fuel = 6
        water_services, clinic_services, health_services = [], [], []

        for _ in range(4):
            water = water_step(power.critical_bp, reservoir)
            reservoir = water.reservoir_units
            clinic_bp, burn = clinic_power_bp(grid_bp, fuel)
            fuel -= burn
            health = health_service_bp(
                medicine_fill_bp=10_000,
                clinician_fill_bp=10_000,
                clinic_power_bp_value=clinic_bp,
                water_service_bp_value=water.service_bp,
            )
            water_services.append(water.service_bp)
            clinic_services.append(clinic_bp)
            health_services.append(health)

        self.assertEqual(water_services, [10_000, 10_000, 0, 0])
        self.assertEqual(clinic_services, [10_000, 10_000, 10_000, 4_000])
        self.assertEqual(health_services, [10_000, 10_000, 0, 0])


if __name__ == "__main__":
    unittest.main()
