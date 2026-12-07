# P1-R: offline semantic prototype

Implementation of the `CSII_Prototype_V2` P1 contract **outside** the game. This is the lane
that proves the economic and crisis semantics with executable tests before anything binds to
Cities: Skylines (`P1-H`) or to War Skylines II.

Zero third-party dependencies. Python 3.10+.

```bash
cd p1r
py -3 -m unittest discover -s tests -t .
```

107 tests, under a second, no network (Python 3.14 on Windows, 2026-11-24).

## Layout

| File | Responsibility |
|---|---|
| `p1r/profile.py` | Load and validate `P1_PROFILE.json`: counts, recipe mass balance, opening stock, genesis reconciliation |
| `p1r/money.py` | Integer minor units, basis points, work-point math. No floats in accounting |
| `p1r/ledger.py` | Double-entry postings, per-owner zero-sum invariant, negative-asset guard |
| `p1r/inventory.py` | FIFO lots, storage classes, capacity, cold-chain and food spoilage |
| `p1r/services.py` | Power allocation, water pumping and reservoir, clinic backup, health service |
| `p1r/commands.py` | Command envelope and result shapes matching `p1-protocol-v1.schema.json` |
| `p1r/engine.py` | Genesis, tick state, command admission, idempotency, snapshots |
| `p1r/freight.py` | Contracts, vehicles, drivers, route graph, quotes, transit custody, closures, reroute, cancellation |
| `p1r/production.py` | Labor reservation, power-scaled work, payroll, WIP and output costing |
| `p1r/projects.py` | Recovery-project inputs, escrow, staged installation, inspection and cancellation |
| `p1r/households.py` | Food access and purchase settlement, care billing/escalation, service-driven displacement |
| `p1r/data/P1_PROFILE.json` | Canonical profile from the V2 bundle, unmodified |

## What is proven today

| Area | Evidence |
|---|---|
| Profile coherence | 16 goods, 6 recipes, 50 firms, 136 opening lots, 119 genesis postings all reconcile |
| Recipe mass balance | All six recipes balance non-fuel input mass against output mass |
| Opening equity | Every owner's equity equals cash + inventory + equipment + named funds |
| Double-entry | Every posting balances, owners net to zero, cash can never go negative |
| FIFO costing | Consumption takes oldest receipt first, stable tie-break, rollback on shortfall |
| Capacity | Mass and per-slot limits reject overflow before anything is dispatched |
| Spoilage | Cold chain: two warm hours free, then 10%/hour, reset on a cold hour. Food: 5%/hour after tick 168 |
| Power | Balanced and critical-first allocation match the documented numbers, including 40 supply -> 100%/0%/40% |
| Water | Pump stops below 50% critical power; an 80-unit reservoir survives exactly two hours |
| Health | Treatment fraction is the minimum of medicine, staff, clinic power and water |
| F3 oracle | The profile's F3 micro-oracle reproduces exactly, tick for tick |
| Commands | Envelope validation, version and city checks, idempotent replay, payload-conflict rejection, stale revision, past tick, unsupported type |
| Routes | Shortest-ticks path selection with stable tie-break; heavy and light fleets respect slot capacity per edge |
| Freight custody | Cargo leaves source availability into vehicle custody and is credited at the destination exactly once |
| Freight quotes | Handling plus outbound and return fuel plus driver hours, reserved as escrow before dispatch |
| No teleporting | A vehicle must travel from its actual node; reposition ticks are part of the shipment |
| Closures | A closed edge holds the shipment and stops its travel clock; F1 reproduces exactly (open arrival tick 2, delayed arrival tick 4) |
| Drivers | One per travelling vehicle, released on return, removed by strike |
| Freight settlement | Goods enter buyer inventory at cost, markup and freight are expenses, seller recognises revenue and COGS, escrow clears to zero |
| Cancellation | Before departure restores stock and releases all escrow |
| Production | Inputs consumed once, labor reserved only while active, power-scaled work, payroll pauses on liquidity failure, WIP closes into FIFO-costed outputs |
| Recovery projects | F2 oracle: 200 credits escrow, four install hours, condition changes only after inspection, cancellation after two hours spends 80 credits and returns the balance |
| Household food | Purchases are demand-, delivery-, cash- and stock-bounded; FIFO-costed stock and the seller's inventory account stay reconciled |
| Care and displacement | Care bills only completed treatments from household cash or funded emergency escrow; untreated backlog escalates; displacement/return thresholds and cap are exercised |

## Scope boundary and remaining work

These checks establish offline P1-R semantic behavior only. They do not demonstrate integration
with or execution inside the War Skylines II game executable (P1-H), nor deployment or runtime
compatibility with the game.

| Acceptance area | Mapping and evidence | Result |
|---|---|---|
| Cross-cutting P1-R contract | `docs/GAP_MATRIX.md` maps offline P1-R to AC-02..AC-06 and AC-09..AC-14; this repository's profile, inventory, ledger, services, freight, production, projects and household tests exercise those prototype rules. The matrix does not assign feature-specific AC IDs to production/projects/households. | Offline contract checks: PASS (107 tests) |
| Production contract | `tests/test_production.py`: input preflight/no partial consumption, duplicate-job rejection, labor shortage, power thresholds/scaling, payroll and liquidity pause, completion/output/WIP costing, cancellation. | PASS (12 tests) |
| Recovery-project contract | `tests/test_projects.py`: unknown spec, missing input, F2 escrow/install/inspection/cancel oracle, unavailable crew stall and balances. | PASS (8 tests) |
| Household contract | `tests/test_households.py`: delivered/demand/cash/stock caps, FIFO-costed seller inventory and COGS, atomic no-stock behavior, care affordability/escrow/capacity/escalation, displacement thresholds/cap/return. | PASS (15 tests) |
| War Skylines II game executable integration (P1-H) | No game binding or executable acceptance harness is part of this offline prototype. | **NOT_RUN** |

### Contract rule-to-test traceability

The repository does not define individual feature-level acceptance IDs for production,
recovery projects or households. The broad AC ranges above are the P1-R scope stated by
`docs/GAP_MATRIX.md`; the following trace maps the concrete prototype rules to named tests.

| Contract rule | Named check(s) | Observed |
|---|---|---|
| Production consumes inputs once; missing input or labor does not create a job or WIP | `test_production.StartTests.test_start_consumes_inputs_once_and_opens_wip`, `test_missing_inputs_rejected_before_consuming_anything`, `test_labor_shortage_rejected` | PASS |
| One active job per firm; power gates/scales work; payroll is paid only for active work; liquidity failure pauses | `test_second_job_on_same_firm_rejected`, `test_low_power_pauses_without_progress`, `test_partial_power_scales_work`, `test_payroll_is_paid_per_active_tick`, `test_unfunded_firm_pauses_with_liquidity_exception` | PASS |
| Completion converts WIP into costed output; cancellation closes job state | `test_production.ProgressTests.test_full_power_completes_in_two_ticks`, `test_production.*cancel*` | PASS |
| F2 recovery project escrow/install/inspection/cancel timing and exact settlement | `test_projects.F2OracleTests.test_condition_only_improves_after_inspection`, `test_full_run_spends_exactly_the_escrow`, `test_cancel_after_two_install_ticks_refunds_the_rest`, `test_cancel_before_any_work_refunds_everything` | PASS |
| Project preconditions reject unknown spec/missing material; unavailable crew stalls | `test_projects.StartTests.test_unknown_spec_rejected`, `test_missing_transformer_rejected_before_any_change`, `test_projects.F2OracleTests.test_crew_unavailable_stalls_without_spen...` | PASS |
| Household food purchase is limited by demand, delivered quantity, buyer cash and actual seller stock; FIFO COGS keeps inventory value reconciled | `test_households.FoodTests.test_full_delivery_gives_full_access`, `test_partial_delivery_lowers_access`, `test_no_delivery_means_no_purchase`, `test_unaffordable_household_does_not_get_free_food`, `test_delivery_claim_cannot_exceed_stock_or_bill_unavailable_food` | PASS |
| A stale/no-stock delivery claim does not charge buyer or seller; inventory invariant remains sound after purchase | `test_claimed_delivery_without_seller_stock_is_not_billed`, `test_full_delivery_gives_full_access`, `test_delivery_claim_cannot_exceed_stock_or_bill_unavailable_food` | PASS |
| Care bills only treated cases, enforces capacity/affordability and emergency escrow, escalates untreated cases | `test_billing_happens_only_for_treated_cases`, `test_capacity_caps_treated_cases`, `test_untreated_backlog_escalates`, `test_emergency_care_needs_funded_escrow` | PASS |
| Displacement starts after sustained low service, is capped, and return requires sustained recovery | `test_displacement_begins_after_four_low_hours`, `test_displacement_is_capped`, `test_return_requires_four_recovered_hours`, `test_moderate_service_resets_counters` | PASS |
| Engine command/revision/invariant integration and existing system regressions | `tests/test_engine.py` (16 tests), complete suite `python -m unittest discover -s tests -t .` | PASS (107 total) |

- Production command admission is not yet integrated with the engine command envelope.
- Freight: per-direction capacity pools, vehicle condition effects, loss and partial-delivery remedies.
- Departments, mandates, delegation and political consequences.
- Threats, defense procurement and casualty effects on the economy.
- Save envelope, checksum and replay log persistence.
- The remaining 17 command types from the protocol schema.

Validation on 2026-11-24: focused household, production and project suites passed (15, 12,
and 8 tests respectively). The full P1-R suite passed 107 tests with
`python -m unittest discover -s tests -t .` from this directory.

## Design rules held here

- Money is integer minor units everywhere; no float ever enters a balance.
- A single posting is atomic with respect to validation; multi-posting batch transactions arrive with the command layer.
- Content comes from the profile, never from hardcoded constants in engine code.
- Rejections are typed and specific so tests can assert the exact reason.
- Command ids are durable and idempotent; same id with a different payload is a conflict, never a silent overwrite.
