# 06 — Four-Tier Test, Verification & AC-01..AC-30 Traceability Strategy

> **Verification Law:** Never claim a slice is complete on code inspection alone. Every slice requires green automated gates across its applicable tiers, zero direct `Cities2.exe` launch violations, and honest reporting of unverified scopes (`AC-30`).

---

## 1. The Four-Tier Verification Pyramid

| Tier | Runtime | Speed | Tooling & Entrypoints | What It Proves |
|---|---|---|---|---|
| **Tier 0 — Schema, Contract & Golden Oracle (`p1r/`)** | Python 3.10+ (zero external deps, runs on macOS/Linux/Windows) | `< 1s` | `python3 -m unittest discover -s docs/civis-mvp/tests -t docs/civis-mvp/tests -v`<br>`python3 -m unittest discover -s p1r/tests -t p1r`<br>`python3 tools/selftest-cs2ctl.py`<br>`python3 tools/selftest-gus.py` | JSON Schema Draft 2020-12 compliance, integer-only accounting (zero floats), `p1r` 107/107 double-entry + FIFO + freight custody oracles (`F1..F5`), Gherkin parse validity, PERT DAG acyclicity, and zero direct `Cities2.exe` launch commands. |
| **Tier 1 — Headless C# Core, UI & Static Analysis** | `.NET 8` (`dotnet test`), Node/Vitest, Roslyn Analyzers, ESLint | `5–30s` | `dotnet test tests/Wsii.Civis.Core.Tests` (`NUnit`/`xUnit` + `Reqnroll`)<br>`dotnet run --project tests/Wsii.P1H.Semantics`<br>`npm test` (`Vitest` + Coherent Chrome-49 ESLint rules)<br>`pwsh scripts/check.ps1` (reflection ABI check `verify-assembly.ps1`) | Multi-polity 8-state FSM, treaty breach `-500`, `CommandLedger` idempotency, pure-C# ballistics/hull/infantry cover/morale/direct-drive/naval grid/air sortie FSM, `KeyedSerializer` with `StrictTagMismatch = true`, zero forbidden Chrome-49 CSS props, Roslyn `CIVIC` safety rules, deterministic `net48` assembly ABI. |
| **Tier 2 — Live-Process CS2 BDD Runner (`cs2ctl.py` + `CivisTestBridge`)** | Real `Cities2.exe` launched **exclusively via `tools/cs2ctl.py`** (Windows host) | `3–8 min` | `python3 tools/cs2ctl.py launch && play && await-mod`<br>`python3 tools/civis_bdd_runner.py --base-url http://127.0.0.1:8643`<br>`pwsh scripts/verify-mods.ps1`<br>Coherent UI debugger on `http://localhost:9444` | End-to-end execution of `05_BDD_ACCEPTANCE.feature` inside a real loaded CS2 city: neutral coexistence, WorldBox God Toolbar commands while paused (`ModificationEnd`), physical convoys on CS2 roads, amphibious landing on `WaterSystem`, airfield sorties & IADS ROE, screenshots & zero `Player.log` crash markers. |
| **Tier 3 — Save/Load Round-Trip & 15-Min 3× Soak Gate** | Live CS2 + `AutoLoadSystem` + `CivisTestBridge` | `15–20 min` | `POST /civis/save-roundtrip` + `15-min` 3× soak driver (`tools/civis_soak.py`) | Zero orphaned `Entity` references after `PostLoadValidationSystem`, exact `Ledger` zero-sum & SHA-256 state checksum parity before/after `.cok` reload, bounded entity/memory growth, zero ECS/Burst/Coherent exceptions (`AC-16`, `AC-17`, `AC-23`, `AC-24`). |

---

## 2. Live-Process HTTP Test Bridge (`CivisTestBridgeSystem`)

Modeled on **`LancerComet/cities-skylines-2-mcp`** (`CS2MCP`, Apache-2.0) and coexisting cleanly with **`GusCityMod`** (`tools/gus.py` on `127.0.0.1:8642`):

- **Bind address:** `http://127.0.0.1:8643` (localhost-only, opt-in via `civis_test_bridge.flag` or `--civisTestBridge`, never binds external interfaces — preserves `AC-25` offline invariant).
- **Main-thread marshaling:** Background `HttpListener`/`TcpListener` enqueues requests into a `ConcurrentQueue<BridgeRequest>` drained during **`SystemUpdatePhase.ModificationEnd`** and **`SystemUpdatePhase.UIUpdate`** so every query and God command works **even while the game is paused**.
- **Endpoints:**

| Method & Path | Purpose |
|---|---|
| `GET /civis/health` | Returns mod version, `GameSimulation` tick count, `ModificationEnd` tick count, active save name, and WSII `WarSkylinesExtensionApi` presence. |
| `GET /civis/state` | Returns canonical JSON snapshot matching `schemas/` (`polities`, `base_sites`, `diplomatic_relations`, `treaties`, `unit_groups`, `convoys`, `ledger_invariant_ok`, `state_checksum`). |
| `POST /civis/god` | Admits a `god_command.schema.json` envelope through `CommandLedger` (returns `Accepted`, `Replayed`, or `Rejected:<reason>`). |
| `POST /civis/command` | Admits a `player` / `delegate` `civitas.p1.command` v1 envelope (treaties, trade pacts, convoy dispatch, unit orders). |
| `POST /civis/sim/speed` | Sets CS2 simulation speed (`0..3`) or advances deterministic test ticks. |
| `POST /civis/save-roundtrip` | Captures pre-save `state_checksum`, triggers CS2 save to a temporary `.cok`, triggers reload via `AutoLoadSystem`, and verifies post-load `state_checksum` + `PostLoadValidationSystem` report. |

---

## 3. Mandatory Static & Runtime Guards (Ported from `Wsii.P1H` & `CivicWarfare`)

1. **`tools/selftest-cs2ctl.py` (CI Hard Gate):** Scans all `.ps1`, `.py`, `.cmd`, `.bat` files; fails on any direct `Cities2.exe` launch verb.
2. **`scripts/verify-mods.ps1` (Live Mod Gate):** Verifies:
   - Untouched vendor `WarSkylinesII.dll` SHA-256 (`a4c89aac...`) when coexisting with WSII,
   - `StructuralGuard` patched method count in `guard.log`,
   - `CommandLedger` fixture counts (`accepted=2 replayed=1 rejected=5`),
   - Zero `[CRITICAL]`, `NullReferenceException`, `InvalidProgramException`, `MissedDependenciesError` in `Player.log`,
   - Fresh `heartbeat phase=GameSimulation ticks=` in `p1h.log`.
3. **`KeyedSerializer.StrictTagMismatch` (Tier 1 Hard Gate):** Enabled via `AsyncLocal<bool>` in all C# serialization round-trip tests so silent type/width drift throws immediately instead of falling back to defaults.
4. **Coherent UI Chrome-49 ESLint Suite (Tier 1 Hard Gate):** Blocks `gap`, `backdropFilter`, `inset`, `position: sticky`, `linear-gradient`, `px`/`em`/`vh`/`vw`, `#rrggbbaa`, `transition: all`, and raw binding literals in `Wsii.Civis.UI`.
5. **Roslyn ECS Safety Analyzers (Compile-Time Gate):** Enforces `CIVIC003` (no wall-clock in sim), `CIVIC006`/`CIVIC520` (no main-thread structural `EntityManager` mutations in `OnUpdate` — ECB only), `CIVIC007` (owned PRNG only), `CIVIC017` (PLVS singleton restore), `CIVIC022` (no per-frame `.ToString()` allocs in hot loops), `CIVIC085` (world-reload reset), and `CIVIC498` (proper update-phase placement).

---

## 4. `AC-01..AC-30` Traceability Matrix (Aligned with `docs/GAP_MATRIX.md`)

| `GAP_MATRIX` AC Group | Baseline in WSII 0.1.1.50 | Civis MVP Target & Owning Slice | Automated Proof Gate |
|---|---|---|---|
| `AC-01`, `AC-26` (Declarative content & provenance) | Absent | JSON-schema-validated `Polity`, `BaseSite`, `UnitArchetype`, `Treaty` manifests (**Slice 1**) | `test_zipset_schemas.py` + `Wsii.Civis.Core.Tests` |
| `AC-02`, `AC-03` (Conservation, FIFO lots, recipes) | Partial | Ported `p1r/` FIFO `Store`/`Lot` & mass-balanced production (**Slice 2**) | `p1r/tests` (107) + C# parity tests |
| `AC-04`, `AC-05` (Physical freight & double-entry ledger) | Absent | Physical `SupplyConvoy`/`TradeConvoy` + zero-sum `Ledger` (**Slice 2**) | Tier 1 + Tier 2 BDD (`TradePact`, `SupplyInterdiction`) |
| `AC-06`, `AC-09`, `AC-10` (Civilian/defense competition, lifelines, crewed repair) | Absent / Partial | `BudgetApplySystem` upkeep bridge + `BaseSite` lifelines & inspection-gated repair (**Slice 2–3**) | Tier 1 + Tier 2 BDD |
| `AC-07`, `AC-08` (Kinetic combat, IADS, single asset owner) | Present / Partial | Standing Land/Sea/Air + faction-scoped WSII `WarSkylinesExtensionApi` IADS (**Slice 3–4**) | Tier 1 + Tier 2 BDD (`Amphibious`, `Airfield/IADS`) |
| `AC-11`, `AC-12`, `AC-13`, `AC-14` (Departments, households, delegates, continuous crisis/diplomacy) | Absent / Partial | Multi-polity 8-state FSM, Treaties, War Goals, rule-symmetric Lord AI (**Slice 1 & 4**) | Tier 1 + Tier 2 BDD (`NeutralCoexistence`, `WhisperOfWar`, `TreatyBreach`) |
| `AC-15`, `AC-19` (Causal shortage UI, graceful degradation) | Partial | React/TS WorldBox Toolbar + Supply Overlay + `Find It` / WSII optional fallback (**Slice 1–2**) | Vitest + Chrome-49 ESLint + Tier 2 without `Find It` |
| `AC-16`, `AC-17`, `AC-18`, `AC-20` (Save/load checksums, determinism, idempotent commands) | Present / Partial / Unverified | `KeyedSerializer` + checksum + `CommandLedger` + fixed phase order (**Slice 0–4**) | `StrictTagMismatch` tests + Tier 3 save round-trip |
| `AC-21`, `AC-22`, `AC-23`, `AC-24`, `AC-25`, `AC-27`, `AC-28`, `AC-29`, `AC-30` (Assets, VFX/CPU budgets, soak, offline, disable/re-enable, honest reporting) | Present / Partial / Unverified | Conserved LOD, offline localhost-only bridge, deterministic `net48` build, 15-min 3× soak (**Slice 0 & 4**) | `scripts/check.ps1` + `verify-mods.ps1` + Tier 3 soak |
