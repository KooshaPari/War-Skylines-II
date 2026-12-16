# 07 — Work Breakdown Structure (WBS), Dependency DAG & PERT Schedule

> **Estimates assume an AI coding agent + human review loop (in agent-hours).**
> PERT formulas: $E = \frac{O + 4M + P}{6}$, $\sigma = \frac{P - O}{6}$, $\sigma^2 = \left(\frac{P - O}{6}\right)^2$.
> All DAG edges, forward/backward pass values, floats, and critical-path sums below are machine-verified by [`tests/test_zipset_schemas.py`](./tests/test_zipset_schemas.py).

---

## 1. Dependency DAG

```mermaid
flowchart LR
    W01["0.1 Repo Hygiene & cb1bdc8 Fix"] --> W11["1.1 CS2 Toolchain Scaffold"]
    W11 --> W12["1.2 CivisTestBridge :8643"]
    W11 --> W13["1.3 Core ECS & KeyedSerializer"]
    W13 --> W21["2.1 On-Map Diplomacy & Treaties"]
    W11 --> W22["2.2 WorldBox UI & Find It Hook"]
    W13 --> W22
    W13 --> W23["2.3 Ledger/FIFO & Physical Convoys"]
    W21 --> W23
    W13 --> W31["3.1 Tactile Land Combat ECS"]
    W23 --> W31
    W31 --> W32["3.2 Littoral Navy & Amphibious"]
    W31 --> W33["3.3 On-Map Airbases & IADS ROE"]
    W21 --> W41["4.1 Rule-Symmetric Lord AI Planner"]
    W31 --> W41
    W32 --> W41
    W33 --> W41
    W12 --> W42["4.2 MapExt2, Overlay & Live BDD"]
    W22 --> W42
    W41 --> W42
    W42 --> W43["4.3 Strict Save/Load & 15m 3x Soak"]
```

---

## 2. WBS & PERT Schedule Table

| WBS ID | Deliverable / Scope | Depends On | O (h) | M (h) | P (h) | E (h) | σ (h) | ES (h) | EF (h) | LS (h) | LF (h) | Float (h) | Critical |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|:---:|
| `0.1` | **Repo Hygiene & `cb1bdc8` Consolidation:** promote stranded `wsii-p1h/` v0.2.0 files (`StructuralGuard.cs`, `AutoLoadSystem.cs`, `verify-mods.ps1`, `gus.py`, `cs2ctl.py` `content_load_state()`); fix broken `LOCALAPPDATA` `<HintPath>`; remove duplicate `wsii-enhancement/` & `wsii-p1h/` trees | `—` | 1.0 | 2.0 | 4.0 | 2.17 | 0.50 | 0.00 | 2.17 | 0.00 | 2.17 | 0.00 | **YES** |
| `1.1` | **Clean CS2 Mod Toolchain Scaffold:** `Wsii.Civis.Core` (`net8.0;net48`), `Wsii.Civis.Mod` (`net48`, `Mod.props`/`Mod.targets`, Unity ILPP, `EnableCivisBurst=false`), `Mod.cs` logger anti-crash setup, Roslyn `CIVIC` safety rules | `0.1` | 2.0 | 3.0 | 5.0 | 3.17 | 0.50 | 2.17 | 5.33 | 2.17 | 5.33 | 0.00 | **YES** |
| `1.2` | **Live BDD HTTP Bridge:** `CivisTestBridgeSystem` (`127.0.0.1:8643`, CS2MCP pattern, `ModificationEnd`/`UIUpdate` paused-safe) + `tools/civis_bdd_runner.py` | `1.1` | 3.0 | 5.0 | 8.0 | 5.17 | 0.83 | 5.33 | 10.50 | 60.83 | 66.00 | 55.50 | No |
| `1.3` | **Core ECS & Persistence:** `PolityData`, `BaseSiteData`, dynamic tile grid (`TerrainSystem.worldSize`), `KeyedSerializer` (`StrictTagMismatch`), `PostLoadValidationSystem` | `1.1` | 4.0 | 6.0 | 10.0 | 6.33 | 1.00 | 5.33 | 11.67 | 5.33 | 11.67 | 0.00 | **YES** |
| `2.1` | **On-Map Diplomacy & Treaties:** neutral-by-default Lords, canonical `PolityPair(lo<hi)`, 8-state FSM, basis-point Treaties, `CasusBelli`, `WarGoal`, 4-signal emergent friction, breach `-500` | `1.3` | 4.0 | 7.0 | 12.0 | 7.33 | 1.33 | 11.67 | 19.00 | 11.67 | 19.00 | 0.00 | **YES** |
| `2.2` | **WorldBox God Toolbar & UI:** `Wsii.Civis.UI` (React 18 + TS + Webpack 5 + 45 Chrome-49 ESLint rules), `Find It` reflection picker w/ fallback, `CommandLedger` v1 admission | `1.1, 1.3` | 5.0 | 8.0 | 14.0 | 8.50 | 1.50 | 11.67 | 20.17 | 57.50 | 66.00 | 45.83 | No |
| `2.3` | **Integer Economy & Physical Convoys:** port `p1r/` double-entry `Ledger` + FIFO `Store`/`Lot`, physical `SupplyConvoy`/`TradeConvoy` (`Game.Pathfind`/`WaterSystem`, `Held`/reroute), `BudgetApplySystem` upkeep bridge | `1.3, 2.1` | 5.0 | 9.0 | 15.0 | 9.33 | 1.67 | 19.00 | 28.33 | 19.00 | 28.33 | 0.00 | **YES** |
| `3.1` | **Tactile Land Combat ECS:** `Wsii.Civis.Combat` — Infantry platoons (urban cover + `CaptureSite`), Armor (13-zone RHA/ERA, zero-A* ray-fan direct-drive, 4-point terrain fit), Artillery (3.6km counter-battery), morale/RTB, conserved LOD | `1.3, 2.3` | 8.0 | 12.0 | 20.0 | 12.67 | 2.00 | 28.33 | 41.00 | 28.33 | 41.00 | 0.00 | **YES** |
| `3.2` | **Littoral Navy & Amphibious:** `WaterNavGrid` draft checks (`WaterSystem`), `PatrolCraft`, `Frigate` (NGFS + coastal SAM), `Carrier`, `LandingCraft` shoreline beaching & physical infantry disembark | `3.1` | 6.0 | 10.0 | 16.0 | 10.33 | 1.67 | 41.00 | 51.33 | 41.00 | 51.33 | 0.00 | **YES** |
| `3.3` | **On-Map Airbases & Faction-Scoped IADS:** physical `Airfield`/Carrier CAP/CAS/SEAD/Strike/Recon sorties + RTB/rearm, `WarSkylinesExtensionApi` ROE wrapper + AI Lord FOB SAM batteries | `3.1` | 5.0 | 8.0 | 14.0 | 8.50 | 1.50 | 41.00 | 49.50 | 42.83 | 51.33 | 1.83 | No (Near) |
| `4.1` | **Rule-Symmetric Lord AI Planner:** peacetime growth/trade, border staging, combined-arms war execution, rational peace treaty negotiation | `2.1, 3.1, 3.2, 3.3` | 8.0 | 14.0 | 24.0 | 14.67 | 2.67 | 51.33 | 66.00 | 51.33 | 66.00 | 0.00 | **YES** |
| `4.2` | **MapExt2 Compat, Supply Overlay & Live BDD:** verify 28km/57km scaling, `ResourceLocator`-pattern Territory/Supply InfoView, run all 12 Gherkin scenarios via `cs2ctl.py` + `:8643` | `1.2, 2.2, 4.1` | 4.0 | 6.0 | 10.0 | 6.33 | 1.00 | 66.00 | 72.33 | 66.00 | 72.33 | 0.00 | **YES** |
| `4.3` | **Strict Save/Load & 15-Min 3× Soak Gate:** `.cok` round-trip checksum proof (`StrictTagMismatch`), 15-min 3× soak with bounded memory/entities, `verify-mods.ps1` + `AC-01..AC-30` report | `4.2` | 2.0 | 4.0 | 7.0 | 4.17 | 0.83 | 72.33 | 76.50 | 72.33 | 76.50 | 0.00 | **YES** |

### PERT Summary Metrics
- **Total Effort (Serial Sum of $E$):** `98.67` agent-hours
- **Critical Path:** `0.1 → 1.1 → 1.3 → 2.1 → 2.3 → 3.1 → 3.2 → 4.1 → 4.2 → 4.3`
- **Critical Path Expected Duration ($E_{CP}$):** **`76.50` agent-hours**
- **Critical Path Variance ($\sum \sigma_{CP}^2$):** `21.64 h²` → **Std Dev ($\sigma_{CP}$):** **`4.65` agent-hours**
- **95% Confidence Window ($E_{CP} \pm 1.96\,\sigma_{CP}$):** **`67.4 – 85.6` agent-hours** (parallelized across 3 panes; serial execution adds ~22.2h)

---

## 3. Parallel Multi-Agent Dispatch Plan (3 Lanes, Max Depth 2)

| Lane / Worktree | Owned WBS Tasks | Parallelization Window |
|---|---|---|
| **Lane A — Core Simulation (Critical Path)** | `0.1` → `1.1` → `1.3` → `2.1` → `2.3` → `3.1` → `3.2` → `4.1` → `4.2` → `4.3` | Drives every vertical slice gate on the critical path. |
| **Lane B — Tooling, Test Bridge & WorldBox UI** | `1.2` (`CivisTestBridgeSystem :8643` + BDD runner) → `2.2` (`Wsii.Civis.UI` React/TS + Chrome-49 ESLint + `Find It` hook) | Forks immediately after `1.1` (`t = 5.33h`); has `45.8h+` float so UI & BDD harness are ready well before `4.2`. |
| **Lane C — Air Domain & IADS ROE** | `3.3` (On-map `Airfield`/Carrier sorties + `WarSkylinesExtensionApi` ROE wrapper) | Forks immediately after `3.1` (`t = 41.0h`) in parallel with `3.2` (Navy); `1.83h` float — start promptly when `3.1` clears gate! |

---

## 4. Vertical Slice Verification Gates (Strict Ordering)

Do **not** advance to Slice `N+1` until Slice `N`'s gate passes with logged evidence:

| Slice | WBS Included | Required Passing Gate |
|---|---|---|
| **Slice 0 — Hygiene & Host Baseline** | `0.1`, `1.1`, `1.2` | `python3 tools/selftest-cs2ctl.py` PASS; `p1r` 107/107 PASS; `scripts/check.ps1` green; live `cs2ctl` launch logs `OnLoad exit` + `GameSimulation` heartbeat + `GET /civis/health` 200 OK. |
| **Slice 1 — The Living Map** | `1.3`, `2.1`, `2.2` | Gherkin `@slice-1` scenarios PASS: two Neutral Lords coexist 10 min untouched; `WhisperOfWar` flips to `ActiveConflict`; `ForcePeace` reverts orders to `RTB`; `TriggerRebellion` works without `Find It`; save/load preserves state. |
| **Slice 2 — Continuous Logistics & Peacetime Trade** | `2.3` | Gherkin `@slice-2` scenarios PASS: `Trade` treaty spawns physical cargo trucks with positive double-entry treasury delta and zero-sum `Ledger`; road closure holds convoy; Raider ambush cuts flow until cleared; SupplyConvoy interdiction starves enemy FOB to `supply_level_bp = 0`. |
| **Slice 3 — Tactile Land & Littoral Naval Warfare** | `3.1`, `3.2` | Gherkin `@slice-3` scenarios PASS: Infantry + Armor capture enemy Auxiliary Base intact (morale break → `RTB`, urban cover active); NavalBase dispatches `LandingCraft` across `WaterSystem` to disembark Infantry (or sink mid-transit); `Peace` treaty with `AnnexTile` transfers ownership with **no game-over screen**. |
| **Slice 4 — On-Map Airbases, Combined-Arms AI & Soak** | `3.3`, `4.1`, `4.2`, `4.3` | Gherkin `@slice-4` scenarios PASS: Neutral Recon tracked without SAM fire; CAS vs FOB SAM duel; destroying Airfield stops sorties; `NonAggression` breach applies `-500`; MapExt2 28km/57km tested; 15-min 3× soak & strict `KeyedSerializer` `.cok` round-trip pass with zero exceptions. |

---

## 5. Machine-Readable WBS/PERT JSON Block

```json
{
  "schema": "civis.mvp.pert.v1",
  "tasks": [
    {"id": "0.1", "deps": [], "o": 1.0, "m": 2.0, "p": 4.0},
    {"id": "1.1", "deps": ["0.1"], "o": 2.0, "m": 3.0, "p": 5.0},
    {"id": "1.2", "deps": ["1.1"], "o": 3.0, "m": 5.0, "p": 8.0},
    {"id": "1.3", "deps": ["1.1"], "o": 4.0, "m": 6.0, "p": 10.0},
    {"id": "2.1", "deps": ["1.3"], "o": 4.0, "m": 7.0, "p": 12.0},
    {"id": "2.2", "deps": ["1.1", "1.3"], "o": 5.0, "m": 8.0, "p": 14.0},
    {"id": "2.3", "deps": ["1.3", "2.1"], "o": 5.0, "m": 9.0, "p": 15.0},
    {"id": "3.1", "deps": ["1.3", "2.3"], "o": 8.0, "m": 12.0, "p": 20.0},
    {"id": "3.2", "deps": ["3.1"], "o": 6.0, "m": 10.0, "p": 16.0},
    {"id": "3.3", "deps": ["3.1"], "o": 5.0, "m": 8.0, "p": 14.0},
    {"id": "4.1", "deps": ["2.1", "3.1", "3.2", "3.3"], "o": 8.0, "m": 14.0, "p": 24.0},
    {"id": "4.2", "deps": ["1.2", "2.2", "4.1"], "o": 4.0, "m": 6.0, "p": 10.0},
    {"id": "4.3", "deps": ["4.2"], "o": 2.0, "m": 4.0, "p": 7.0}
  ],
  "expected_critical_path": ["0.1", "1.1", "1.3", "2.1", "2.3", "3.1", "3.2", "4.1", "4.2", "4.3"],
  "expected_cp_hours": 76.50,
  "expected_cp_sigma": 4.65
}
```

---

## 6. Implementation & Verification Status Ledger

| WBS Range | Status (`[mac]` Offline) | Status (`[desk-win]` Live CS2) | Notes |
|---|---|---|---|
| `0.1` Repo Hygiene | **DONE** (PR `#1`) | Verified on checkout | Consolidated `wsii-p1h/` v0.2.0 files & removed duplicate subtrees |
| `1.1`, `1.2` Toolchain & `:8643` Bridge | **DONE** (PR `#4`, `#24`, `2969710`) | `Wsii.Civis.Mod` Release + ILPP **PASS**; live HTTP pending | Multi-target Core (`net8.0;netstandard2.1;net48`); portable PDB fixes ILPP; `IDefaultSerializable` framed save hardened |
| `1.3`, `2.1`, `2.2` Diplomacy & Chrome-49 UI | **DONE** (PR `#10`) | Pending `npm run build` + live CS2 session | Coherent UI lint (`files=6 errors=0`) & 4/4 parity tests PASS |
| `2.3` Integer Ledger, FIFO & Convoys | **DONE** (PR `#12`, `#21`) | Pending live CS2 session | Double-entry per-owner zero-sum + FIFO book-to-lot parity verified |
| `3.1`, `3.2` Land Combat & Littoral Navy | **DONE** (PR `#11`, `#13`, `#15`, `#22`, `#23`) | Pending live CS2 session | Direct-drive ray-fan, infantry cover/capture, `WaterNavGrid` draft/beachhead & zero-orphan embarkation |
| `3.3`, `4.1` Airbases/IADS ROE & Lord AI | **DONE** (PR `#17`, `#19`, hardening branch) | Pending live CS2 session | RTB airfield diversion, depot resupply fallback, peacetime automated `TradeConvoy`, monotonic `AllocateTreatyId()` |
| `4.2`, `4.3` Overlay, Live BDD & 3× Soak | Offline soak & stub BDD **PASS** | `scripts/verify-civis-desk.ps1` + live `.cok`/3× soak **NOT_RUN** | See [`VERIFICATION_LEDGER.md`](./VERIFICATION_LEDGER.md) for host-attributed gate evidence |
