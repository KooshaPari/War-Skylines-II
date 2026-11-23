# P1-R: offline semantic prototype

Implementation of the `CSII_Prototype_V2` P1 contract **outside** the game. This is the lane
that proves the economic and crisis semantics with executable tests before anything binds to
Cities: Skylines (`P1-H`) or to War Skylines II.

Zero third-party dependencies. Python 3.10+.

```bash
cd p1r
py -3 -m unittest discover -s tests -t .
```

72 tests, under a second, no network.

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

## What is not built yet

- Production jobs: labor reservation, work points per tick, WIP and cost allocation.
- Freight: per-direction capacity pools, vehicle condition effects, loss and partial-delivery remedies.
- Households: demand, purchases, care billing, access by delivery rather than citywide stock.
- Departments, mandates, delegation and political consequences.
- Threats, defense procurement and casualty effects on the economy.
- Save envelope, checksum and replay log persistence.
- The remaining 17 command types from the protocol schema.

## Design rules held here

- Money is integer minor units everywhere; no float ever enters a balance.
- A single posting is atomic with respect to validation; multi-posting batch transactions arrive with the command layer.
- Content comes from the profile, never from hardcoded constants in engine code.
- Rejections are typed and specific so tests can assert the exact reason.
- Command ids are durable and idempotent; same id with a different payload is a conflict, never a silent overwrite.
