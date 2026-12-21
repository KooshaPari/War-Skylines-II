# Civis MVP Agent Sprint Pack (`docs/civis-mvp/`)

> **Mission:** Build a **100% on-map, continuous, neutral-by-default combined-arms city-and-polity sandbox** for *Cities: Skylines II* — merging **CS2** (continuous city & logistics), **Manor Lords** (neighboring physical Lords, auxiliary bases, territorial claims, trade & negotiation), **WorldBox** (autonomous polities + live God Toolbar), and **DINO** (tactile mass-unit combat & fortifications — *strictly without wave timers or match-end resets*).

This sprint pack is grounded in direct code-level audits of five repositories/archives (performed 2026-12-07):

1. **`KooshaPari/War-Skylines-II`** (`HEAD f215586`) — `p1r/` offline integer double-entry & non-teleporting freight prototype (107/107 tests), `src/Wsii.P1H/` companion mod (`CommandLedger`, `PhaseProbeSystem`, `AutoLoadSystem`, plus stranded v0.2.0 `StructuralGuard.cs`, `verify-mods.ps1`, `gus.py` in `wsii-p1h/`), `tools/cs2ctl.py`, and `docs/GAP_MATRIX.md` (`AC-01..AC-30`).
2. **Upstream `realbalakona/War-Skylines-II` v1.5 Ground Update Source** (`WarSkylinesII_GroundUpdate_1.5_source.zip`, 526 C# files, Fix62) — audited for exact extend/wrap/modify/replace seams (pure-C# `GroundHullSystem`/`GroundDirectDriveController`/`ArtilleryCombat`, 23-profile IADS, CS2 terrain/water/impact bridges; and confirmed **zero** infantry, **zero** on-map navy, **zero** on-map airbases/CAP-SEAD, hardcoded 12-slot ground save cap, and wave/off-map Earth diplomacy loops to disable/replace).
3. **`KooshaPari/Civis`** (`HEAD f37f945`) — canonical `PolityId`, ordered `Pair(lo <= hi)` diplomacy, 8-state geopolitical FSM, basis-point `TreatyTerms`, `CasusBelli`, `N2` cultural distance bias, and `BREACH_REPUTATION_PENALTY = -500`.
4. **`KooshaPari/CivicWarfare`** (`HEAD 2ddeee2`) — production CS2 engineering patterns: `KeyedSerializer` (`IWriter`/`IReader` + `StrictTagMismatch`), `CivicSystemBase` + `PostLoadValidationSystem`, `ModificationEnd` pause ticking, `Mod.cs` logger anti-crash setup, `EnableCivicBurst=false`, 45 Coherent UI Chrome-49 ESLint rules, `CIVIC003..525` Roslyn analyzer rules, and `net8.0;net48` headless contract assemblies.
5. **`civis-game-first-2026-09-14.zip` & `KooshaPari/Dino` (`DINOForge`)** — 4-clock continuous world model, God/Leader/Individual authority-and-information separation, conserved relevance-based LOD, `Random123` domain-separated PRNG, and YAML declarative pack + typed registry + 3-level LOD asset pipeline patterns.

---

## Zipset Manifest

| File | Purpose |
|---|---|
| [`00_AGENT_BRIEF.md`](./00_AGENT_BRIEF.md) | Non-negotiable continuous-world laws, `cs2ctl.py` launch law, IP/topology boundary, CS2 ECS/ILPP/Burst/Coherent-UI/Roslyn guardrails. |
| [`01_EXTEND_WRAP_MODIFY_MATRIX.md`](./01_EXTEND_WRAP_MODIFY_MATRIX.md) | Complete Reuse / Extend / Wrap / Modify / Replace matrix across upstream WSII v1.5, internal repos (`p1r`, `Wsii.P1H`, `Civis`, `CivicWarfare`, `DINOForge`), and 2026 CS2 third-party mods (`MapExt2`, `CS2MCP`, `Cities2-MCP`, `Find It`, `ExtraLib`, `UnifiedIconLibrary`, `ResourceLocator`, etc.). |
| [`02_POLITIES_AND_ECONOMY.md`](./02_POLITIES_AND_ECONOMY.md) | 100% on-map Polities, Main City + Auxiliary Bases (`BaseSite`), integer minor-unit double-entry `Ledger`, FIFO `Store`/`Lot`, and physical non-teleporting Trade & Supply Convoys bridging `p1r/` into CS2 ECS. |
| [`03_DIPLOMACY_AND_WORLDBOX.md`](./03_DIPLOMACY_AND_WORLDBOX.md) | Neutral-by-default Lords, canonical `Pair(lo <= hi)` 8-state FSM, Treaties (basis points), `CasusBelli`, War Goals, 4-signal emergent friction, WorldBox God Toolbar, `Find It` reflection picker, and `CommandLedger` idempotency. |
| [`04_COMBINED_ARMS_ECS.md`](./04_COMBINED_ARMS_ECS.md) | Standing Air / Sea / Land ECS architecture: Infantry platoons (new), Armor/Artillery (bridged from v1.5 pure-C# ballistics/hull/direct-drive patterns), Littoral Navy & Amphibious (new over `WaterSystem`), On-Map Airbases/Carriers/CAP-CAS-SEAD + faction-scoped IADS, conserved LOD, and `KeyedSerializer` persistence. |
| [`05_BDD_ACCEPTANCE.feature`](./05_BDD_ACCEPTANCE.feature) | 12 executable Gherkin acceptance scenarios tagged by Slice (`@slice-0`..`@slice-4`), test tier, and `AC-01..AC-30` traceability. |
| [`06_TEST_AND_VERIFICATION.md`](./06_TEST_AND_VERIFICATION.md) | 4-tier test & verification pyramid (Python schema/`p1r`, headless `net8.0` C#, live CS2 via `cs2ctl.py` + `CS2MCP` HTTP bridge, strict `KeyedSerializer` save/load + 15-min 3x soak) and `AC-01..AC-30` mapping. |
| [`07_WBS_DAG_PERT.md`](./07_WBS_DAG_PERT.md) | Full Work Breakdown Structure (`0.1`–`4.3`), Mermaid Dependency DAG, PERT math (`O/M/P/E/σ`, ES/EF/LS/LF/Float, Critical Path, 95% confidence interval), 3-lane parallel agent dispatch plan, and vertical slice gates. |
| [`schemas/polity.schema.json`](./schemas/polity.schema.json) | JSON Schema Draft 2020-12 for on-map Polities (integer treasury/milli scalars, AI autonomy flags, owned tiles/sites). |
| [`schemas/base_site.schema.json`](./schemas/base_site.schema.json) | JSON Schema Draft 2020-12 for `MainHQ`, `AuxBase`, `FOB`, `Port`, `NavalBase`, `Airfield`, `SupplyDepot`, `Fort`, `RaiderCamp`. |
| [`schemas/treaty.schema.json`](./schemas/treaty.schema.json) | JSON Schema Draft 2020-12 for pairwise `DiplomaticRelation`, 8-state FSM, `Treaty` terms (bps), `CasusBelli`, and `WarGoal`. |
| [`schemas/unit_group.schema.json`](./schemas/unit_group.schema.json) | JSON Schema Draft 2020-12 for standing Air/Sea/Land `UnitGroup` entities (home base, ammo/supply/morale bps, orders, hull condition). |
| [`schemas/god_command.schema.json`](./schemas/god_command.schema.json) | JSON Schema Draft 2020-12 for `civitas.p1.command` v1 envelopes covering WorldBox God actions, diplomacy, treaties, and logistics. |
| [`fixtures/sample_world_state.json`](./fixtures/sample_world_state.json) | Canonical multi-polity continuous-world fixture validating all 5 schemas together. |
| [`tests/test_zipset_schemas.py`](./tests/test_zipset_schemas.py) | Zero-dependency Python `unittest` suite verifying all 5 schemas, positive/negative fixture cases, integer-only accounting invariants, Gherkin structure, and PERT DAG acyclicity & math. |

---

## Quick Verification Commands

Run these from the root of `KooshaPari/War-Skylines-II`:

```bash
# 1. Validate Civis MVP Core C# tests + 500-tick continuous soak (net10.0 offline)
DOTNET_CLI_HOME=/tmp/dotnet-home DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 GIT_CONFIG_GLOBAL=/dev/null dotnet run --project tests/Wsii.Civis.Core.Tests/Wsii.Civis.Core.Tests.csproj -p:CivisCoreTfm=net10.0 -p:RestoreIgnoreFailedSources=true -p:EnableSourceControlManagerQueries=false
python3 tools/civis_soak.py --offline-core --tfm net10.0

# 2. Validate Coherent GT Chrome-49 UI rules & 1:1 C#<->TS binding parity
node src/Wsii.Civis.UI/scripts/check-coherent-ui.mjs
node --test src/Wsii.Civis.UI/tests/coherent-ui.test.mjs

# 3. Validate live BDD CLI runner & schema/PERT DAG/p1r/cs2ctl guardrails
python3 tools/selftest-civis-bdd.py
python3 -m unittest discover -s docs/civis-mvp/tests -t docs/civis-mvp/tests -v
python3 -m unittest discover -s p1r/tests -t p1r
python3 tools/selftest-cs2ctl.py
python3 tools/selftest-gus.py
```

---

## Implementation Status & `[desk-win]` Bring-Up Runbook

- **Merged PR chain on `main`:** `#1` (sprint pack & WBS `0.1`), `#4` (Slice 0 scaffold & `:8643` bridge), `#10` (Slice 1 diplomacy & Chrome-49 UI), `#11`/`#12` (land combat, FIFO & convoys), `#13`/`#15` (littoral navy & host systems), `#17` (air core), `#19` (Lord AI planner), `#21` (SonarCloud-clean soak harness), `#22`/`#23` (`net48` adapters), `#24` (`netstandard2.1` core target), `#25` & `2969710` (portable PDB ILPP fix & [`VERIFICATION_LEDGER.md`](./VERIFICATION_LEDGER.md)).
- **`[mac]` status:** Offline Core (`Wsii.Civis.Core.Tests`), `p1r`, JSON schemas/PERT DAG, Coherent Chrome-49 lint/tests, `civis_soak.py --offline-core`, `selftest-civis-bdd.py`, `selftest-cs2ctl.py`, and `selftest-gus.py` all pass.
- **`[desk-win]` bring-up (`ssh desk`, run in Windows PowerShell at repo root):**

```powershell
# 1. Build net48 Core + ILPP Release Mod, run tests, deploy to Mods\WsiiCivis with :8643 test bridge enabled
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\verify-civis-desk.ps1 -Deploy -BuildUI -EnableTestBridge

# 2. Launch CS2 through Steam + Paradox launcher (never bypass cs2ctl.py)
py tools\cs2ctl.py launch
py tools\cs2ctl.py await-mod --timeout 180
py tools\cs2ctl.py play

# 3. Run live BDD slices & 3x-speed continuous soak over 127.0.0.1:8643
py tools\civis_bdd_runner.py run-slice4
py tools\civis_soak.py --live-bridge --samples 10 --interval 1.0
```

---

## Start Here (For Coding Agents)

1. Read [`00_AGENT_BRIEF.md`](./00_AGENT_BRIEF.md) in full before touching any file.
2. **Execute WBS `0.1` first** (consolidate the `cb1bdc8` regression between root `src/Wsii.P1H/`, `scripts/`, `tools/` and `wsii-p1h/`, fix broken `LOCALAPPDATA` `<HintPath>` entries, and archive/remove duplicate `wsii-enhancement/` and `wsii-p1h/` trees per [`07_WBS_DAG_PERT.md`](./07_WBS_DAG_PERT.md)).
3. Follow the vertical slice gates in [`07_WBS_DAG_PERT.md`](./07_WBS_DAG_PERT.md) strictly in order (`Slice 0` → `Slice 1` → `Slice 2` → `Slice 3` → `Slice 4`). Do not start Slice `N+1` until Slice `N`'s automated tests and Gherkin scenarios pass.
