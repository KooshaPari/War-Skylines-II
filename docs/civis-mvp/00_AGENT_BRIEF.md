# 00 — Agent Brief: Civis MVP Guardrails & Engineering Constitution

> **Read this file before writing a single line of code.** Every invariant below is mandatory. Violating any guardrail fails review and verification gates.

---

## 1. Product Identity: Forza Horizon / GTA, NOT Payday / DINO

Civis MVP is a **continuous, open-ended, 100% on-map city-and-polity sandbox** inside *Cities: Skylines II*.

| Inspiration | What We Take | What We Explicitly Forbid |
|---|---|---|
| **Cities: Skylines II** | Continuous city maintenance, road/rail/water logistics, zoning/infrastructure, auxiliary bases & outposts built and supplied at the player's own pace. | Purely cosmetic traffic with zero strategic stakes. |
| **Manor Lords** | On-map neighboring Lords with physical HQs, territorial claims, auxiliary bases, trade routes, and peaceful coexistence/negotiation/annexation. | Medieval-only era lock or off-map spreadsheet armies. |
| **WorldBox** | Autonomous, **neutral-by-default** polities living their own lives + a live **God/Sandbox Toolbar** to spawn factions, paint territory, or nudge war/peace at will. | Hands-off ant-farm with no deep city logistics. |
| **DINO (*Diplomacy is Not an Option*)** | Tactile mass-unit battles, fortifications, siege physics, clear defensive/offensive skirmishes (plus `DINOForge` declarative YAML pack & typed registry discipline). | **Wave timers, forced "Day X" doomstacks, instantaneous arcade spawn loops, or win/loss match resets.** |

### The Five Continuous-World Invariants (Non-Negotiable)

1. **100% On-Map Only (Zero Off-Map Theater):**
   - There is NO off-map galactic/Earth map, NO off-map spreadsheet auto-resolve, and NO off-map nation HQ that cannot be physically visited, traded with, blockaded, bombed, or captured on the CS2 map.
   - Every Lord HQ, Auxiliary Base, Airbase, Naval Base, Supply Depot, Raider Camp, Carrier Group, Air Wing, Infantry Platoon, Armor Column, and Supply Convoy exists physically on the CS2 map.
2. **No Win/Loss Screens & No Match Resets:**
   - Capturing an enemy HQ, annexing a tile, vassalizing a Lord, or losing an auxiliary base **never** ends the game or triggers a match-end overlay. Territory flips, trade/supply convoys reroute, displaced civilians respond, and the living map keeps running indefinitely.
3. **No Scripted Wave Timers & No Teleport Spawns:**
   - Enemies never materialize out of thin air on a countdown (`WarDirectorSystem`, `AttackWaveSystem`, `InvasionWaveController`, and `GroundArrivalDriver`'s 2h/4h retreat timers MUST NOT drive Civis gameplay).
   - Every combat unit and supply shipment is funded via the double-entry `Ledger`, produced/recruited at a physical `BaseSite`, and supplied by physical road/rail/water convoys.
4. **Neutral-by-Default & Peace as a First-Class State:**
   - Every Major Lord (`Lord`) and Local Polity (`LocalFaction`) spawns with `DiplomaticState = Cooperative/Neutral` (`standing = 0`). Only `Raider` camps default to `Hostile` (still toggleable via God Toolbar).
   - A player must be able to spend 5+ hours expanding their main city, building auxiliary coastal/resource bases, and trading with Neutral Lords without firing a single shot — unless they choose to fight, invoke a WorldBox god power, or allow organic border friction to escalate.
5. **Four-Clock & Role Separation (from `civis-game-first-2026-09-14.zip`):**
   - Separate **world truth**, **polity intelligence/fog**, and **player UI** (`CVG-023`).
   - Separate the **God Toolbar** (attributed sandbox intervention) from **Leader** commands (budgeted, jurisdiction-bound polity decisions) so AI Lords and the Player follow the exact same economic, supply, and combat rules (no hidden AI cheats unless the player explicitly flips `PolityFlags.InfiniteSupply` in the God Toolbar).
   - Never silently fast-forward hours/months across OS clock jumps (`CVG-027`); all simulation timers run strictly on deterministic game ticks.

---

## 2. Repo & Upstream Topology + IP Boundary

### Hard Rules from `KooshaPari/War-Skylines-II`
1. **No Upstream PRs & No Committed Decompiled Source:**
   - All work stays inside `KooshaPari/War-Skylines-II`. Never open PRs against `realbalakona/War-Skylines-II` and **never commit decompiled upstream WSII C# source or proprietary `.cok` asset binaries** into this repo.
2. **Default Deployment Architecture — Clean Companion Mod (`Wsii.Civis` / evolved `Wsii.P1H`):**
   - Build Civis MVP as a clean **CS2 Modding Toolchain** project (`Mod.props`/`Mod.targets` with Unity ILPP enabled) that coexists alongside untouched vendor `WarSkylinesII.dll` (verified by SHA-256 in `scripts/verify-mods.ps1`).
   - Interface with installed WSII via `WarSkylinesII.API.WarSkylinesExtensionApi` (`DefenseProfileApiVersion = 1`) for air-defense/threat/weapon registration, AND retain `StructuralGuard.cs` (narrow prefix-only Harmony guard) to suppress upstream's wave-clock `GroundInvasionSystem` / `WarDirectorSystem` when Civis Continuous Mode is active (while preserving `disable_patch.flag` kill-switch).
   - **Never use upstream's `tools/RegistryInjector` hack.** Upstream v1.5 needed `RegistryInjector` (and its hardcoded 12-slot ground save struct + quaternion-length battalion ID hack) only because it compiled without Unity's DOTS ILPP. Our mod uses official CS2 `Mod.props`/`Mod.targets` so `IComponentData`, `IBufferElementData`, and `ISerializable` types register cleanly with zero slot caps.
3. **Clean-Room Re-Architecture of Pure-C# Ground Combat:**
   - Upstream v1.5 (`WarSkylinesII_GroundUpdate_1.5_source.zip`) proved the exact architectural split that works in CS2: a **pure C# (`System.Numerics`, zero Unity dependency) tactical engine** (`Wsii.Civis.Core` / `Wsii.Civis.Combat`) multi-targeted `net8.0;net48` so 100% of diplomacy, economy, logistics, hull ballistics, direct-drive steering, and naval/air mission logic runs headlessly under `dotnet test` in milliseconds, bridged to CS2 by a thin `Wsii.Civis.Mod` (`net48`) layer.

---

## 3. Mandatory Operational & Launch Rules

1. **NEVER Launch `Cities2.exe` Directly:**
   - `skills/cs2-ops/SKILL.md` and `tools/selftest-cs2ctl.py` strictly forbid launching `Cities2.exe` directly (including via MapExTools direct-launch or `Start-Process Cities2.exe`), because bypassing Steam + Paradox Launcher leaves a permanent black-frame hung process.
   - `tools/selftest-cs2ctl.py` statically scans **every `.ps1`, `.py`, `.cmd`, and `.bat` file in the repo** (`scan_for_direct_launch`) and fails CI if any script pairs `Cities2.exe` with a launch verb.
   - **Mandatory live-game driver:** Always drive CS2 via `tools/cs2ctl.py`:
     `cs2ctl status` → `cs2ctl launch` (`steam://rungameid/949230`) → `cs2ctl play` (UIA launcher click) → `cs2ctl await-mod` → `cs2ctl evidence` → `cs2ctl stop`.
2. **One Driver at a Time:**
   - Always check `python3 tools/cs2ctl.py status` before launching or attaching.
3. **Never Assume `Assembly.Location` Is Populated:**
   - CS2 loads mods from a byte array (`Assembly.Location` is empty in-game). Resolve mod folders via `GameManager.instance.modManager.TryGetExecutableAsset(this, out var asset)` (fallback: `Application.persistentDataPath/Mods/<ModFolder>`), and embed critical test fixtures as assembly manifest resources.
4. **Never Re-Serialize `content_load.json` Wholesale:**
   - The Paradox Launcher rewrites `content_load.json` from its playset on launch; always inspect via `cs2ctl.py`'s `content_load_state()` check.
5. **Logger Crash Prevention (from `CivicWarfare/Mod.cs`):**
   - Rotate `Mod.log` → `Mod-prev.log` before calling `LogManager.GetLogger`.
   - Always configure `.SetShowsErrorsInUI(false).SetBacktraceEnabled(false).SetLogStackTrace(false)` and `Log.keepStreamOpen = true` to avoid per-line reopen `NullReferenceException` races with Windows AV/OneDrive and Backtrace `FileShare.Read` sharing-violation crashes.

---

## 4. CS2 ECS, Burst, Determinism & Accounting Rules

1. **Integer-Only Accounting, Diplomacy & Supply Math (Zero Floats):**
   - Follow `p1r/p1r/money.py` and `Civis`:
     - Money in **integer minor units** (`100` minor = `1` credit, `long`/`int64`).
     - Ratios, supply levels, capture progress, treaty splits, and lifeline allocations in **integer basis points (`0..10_000` bp = `0..100%`)** or **milli (`0..1_000`)**.
     - **Zero `float`/`double` fields** in treasuries, ledger postings, inventory valuations, treaty splits, or standing/opinion storage. Floats (`float3`, `quaternion`) are permitted ONLY in 3D world geometry, kinematics, and rendering.
2. **Double-Entry Conservation & Physical Custody:**
   - Every monetary transfer is a balanced `Posting(owner_id, debit, credit, amount_minor, memo, tick)` with per-owner zero-sum and non-negative asset balances (`Ledger` invariant from `p1r/p1r/ledger.py`).
   - Book-to-lot inventory equality MUST hold every tick: `ledger.balance(owner, "inventory") == store.value_minor(owner)`.
   - Physical goods and troops never teleport: every convoy or amphibious craft has explicit origin, route/legs, transit custody, and arrival/return ticks (`p1r/p1r/freight.py`).
3. **Scoped Reproducibility & Owned PRNG (`CVG-008..010`):**
   - Ban wall-clock (`DateTime.Now`, `Stopwatch`, `UnityEngine.Random`) inside simulation ticks (`CIVIC003`/`CIVIC007`).
   - Use counter-based domain-separated PRNG (`Random123` / `Unity.Mathematics.Random` keyed by `(worldSeed, domainId, tick, entityId)`) and persist actual world state rather than assuming root-seed replay.
4. **CS2 ECS Update Phases & Structural Safety (`CivicWarfare` `CIVIC` rules):**
   - **Simulation systems** run in `SystemUpdatePhase.GameSimulation` (deterministic fixed tick).
   - **God Toolbar commands, command admission, and UI-triggered mutations that must work while paused** run in `SystemUpdatePhase.ModificationEnd` or `SystemUpdatePhase.UIUpdate` (Axiom 14).
   - **Never perform main-thread `EntityManager.AddComponentData`/structural mutations inside `OnUpdate` hot loops** (`CIVIC006`, `CIVIC520` — this exact bug caused WSII 0.1.1.50's native crash that `StructuralGuard.cs` patches!). Always use `EntityCommandBuffer` (`EndSimulationEntityCommandBufferSystem` / `ModificationEndBarrier`).
   - Support an **optional Burst switch (`EnableCivisBurst=false` for fast dev/CI builds)** setting `UNITY_BURST_DISABLE_COMPILATION=1`, while keeping hot spatial/LOS/steering/flow-field loops Burst-ready (`NativeArray` + `[BurstCompile] IJobParallelFor` / `IJobEntity`).
5. **Serialization Discipline (`KeyedSerializer`):**
   - Every persisted system/component uses self-describing keyed serialization (`fieldCount`, `[key, TypeTag, value]`) over `Colossal.Serialization.Entities.IWriter`/`IReader` with `SAVE_FORMAT_VERSION` + per-system version, unknown-key forward-compat skip, and an `AsyncLocal<bool> StrictTagMismatch` test-only mode that throws on width/type drift in round-trip unit tests.
   - All singletons must survive save/load via `PostLoadValidationSystem` (PLVS), not just `OnCreate()` (`CIVIC017`).

---

## 5. Coherent UI (Chrome ~49) Frontend Guardrails

Any UI built for the WorldBox God Toolbar, Diplomacy Matrix, Polity Inspector, or Base/Supply HUD MUST be a clean **TypeScript + React 18 + Webpack 5** CS2 UI module (`externalsType: "window"` for `react`, `cs2/*`, `cohtml/cohtml`) — **never string-patch compiled `.mjs` bundles** like upstream v1.5.

Enforce `CivicWarfare`'s Coherent GT (~Chrome 49 engine) CSS/DOM constraints via ESLint:
- **BANNED CSS:** `gap` / `row-gap` / `column-gap`, `backdrop-filter`, `inset`, `position: sticky`, `linear-gradient`, `aspect-ratio`, `accent-color`, `overscroll-behavior`, `font-variant-numeric`, `transition: all`, 8-digit hex alpha (`#rrggbbaa`), and raw `px`/`em`/`vh`/`vw` units (use `rem` / `%`).
- **REQUIRED CSS:** `-webkit-filter`, `-webkit-user-select`, explicit `min-height: 0` on flex scroll containers, explicit margins instead of `gap`.
- **Binding discipline:** All C# `ValueBinding<T>` / `TriggerBinding` names must be code-generated or centrally constant-checked (zero raw literal strings in TSX), throttled at `>= 250–500 ms` with `LastValueCell<T>` change detection.

---

## 6. Explicit Non-Goals (Scope Fence for MVP)

- **No multiplayer / networking** (`AC-25` offline-first single-player).
- **No LLM in the moment-to-moment simulation tick** (all Lord AI uses deterministic utility/planner rules).
- **No off-map Earth map, ISO-3 nation list, or scripted story popups.**
- **No custom 3D model authoring pipeline required for MVP gates:** Reuse existing vanilla CS2 prefabs, `Find It` prefab selection, and existing `.cok` / procedural marker fallbacks (defer T-72B CC-BY-4.0 chain-of-custody clearance in `wsii-p1h/docs/decimation/` to post-MVP polish).
- **No abiogenesis or first-principles physics** (`CVG-017`).
