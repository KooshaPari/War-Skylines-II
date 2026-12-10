# 04 — Combined-Arms ECS Architecture (Land, Sea, Air & Conserved Persistence)

> **Goal:** Deliver proper, tactile, standing multi-domain warfare (**Infantry, Armor, Artillery, Littoral Navy & Amphibious, On-Map Airbases & Carriers, Faction-Scoped IADS**) that feels weighty like **DINO** & **War Skylines II Ground Update 1.5**, while strictly obeying **Continuous Persistence** (no wave timers, no 12-unit cap, no map-edge teleport despawns).

---

## 1. Architectural Split: Pure-C# Tactical Core + Thin CS2 ECS Bridge

Inspired by the two proven architectures audited on disk (`CivicWarfare`'s multi-targeted `net8.0;net48` `Contracts` + upstream WSII v1.5's pure `System.Numerics` `GroundInvasion` core):

```text
Wsii.Civis.Core (net8.0;net48, ZERO Unity/CS2 DLL refs)
├── Economy/      # Integer Ledger, FIFO Store/Lot, Convoy routing (ports p1r/ invariants)
├── Diplomacy/    # PolityPair, 8-state FSM, Treaties, WarGoals, 4-signal emergent friction
├── Combat/       # Pure System.Numerics ballistics, 13-zone RHA/ERA hull model, infantry cover/morale,
│                 #   direct-drive ray-fan steering, artillery counter-battery, naval kinematics, air sortie FSM
└── Planning/     # Rule-symmetric Lord AI Planner (peacetime build/trade, border staging, combined arms)

Wsii.Civis.Mod (net48, Official CS2 Mod.props/Mod.targets + Unity ILPP, Optional Burst)
├── Systems/      # PolityManagerSystem, DiplomacySystem, ConvoySystem, LandCombatSystem,
│                 #   NavalSystem, AirbaseSystem, LordAiPlannerSystem, SandboxGodSystem, PostLoadValidationSystem
├── Bridges/      # Cs2TerrainWaterBridge (TerrainSystem/WaterSystem), Cs2PathfindBridge (Game.Pathfind),
│                 #   Cs2ImpactSink (NativeImpactConsequences), WsiiExtensionBridge (WarSkylinesExtensionApi),
│                 #   FindItReflectionBridge, BudgetUpkeepBridge (BudgetApplySystem)
├── Persistence/  # KeyedSerializer (IWriter/IReader, StrictTagMismatch, unbounded entity/buffer saves)
└── TestBridge/   # CivisTestBridgeSystem (127.0.0.1:8643 HTTP JSON API for live BDD runner)

Wsii.Civis.UI (React 18 + TS + Webpack 5 + 45 Coherent Chrome-49 ESLint rules)
└── src/          # WorldBox God Toolbar, Diplomacy Matrix, Polity/Base Inspector, War Goal Negotiation
```

- **Why this split wins:**
  1. `Wsii.Civis.Core` runs 100% headlessly via `dotnet test` (`net8.0`) in <1 second with zero CS2 installation required.
  2. `Wsii.Civis.Mod` builds via CS2's official `Mod.props`/`Mod.targets` (Unity ILPP generates `AssemblyTypeRegistry` cleanly — **zero `RegistryInjector` hack, zero 12-slot cap**).
  3. Supports `-p:EnableCivisBurst=false` for fast dev/CI builds while keeping spatial hash, LOS raycasts, and steering loops Burst-ready (`NativeArray` + `[BurstCompile]`).

---

## 2. Unified Standing Force Data Contract (`UnitGroupData`)

Every standing combat unit on the map belongs to a `PolityId` and a physical `HomeSiteEntity` (its garrison, port, naval base, or airfield). **No unit ever despawns at a map edge on a retreat clock** — when broken or low on ammo/fuel, it executes `UnitOrder.RTB` back to its physical `HomeSiteEntity` (or nearest friendly `BaseSite`).

```csharp
public struct UnitGroupData : IComponentData
{
    public uint UnitId;
    public uint PolityId;
    public Domain Domain;                 // Land = 0, Sea = 1, Air = 2
    public UnitClass Class;               // Infantry, Armor, Artillery, PatrolCraft, Frigate,
                                          //   Carrier, LandingCraft, Fighter, CAS, SEAD, Bomber, Recon
    public Entity HomeSiteEntity;         // Physical BaseSite for RTB, repair & rearm
    public Entity TargetEntity;           // Current target UnitGroup, Convoy, or BaseSite
    public float3 WorldPosition;
    public float3 Destination;
    public int HealthBp;                  // 0..10_000 bp (aggregate platoon/hull integrity)
    public int MoraleBp;                  // 0..10_000 bp (< 2_000 -> Broken -> auto RTB)
    public int AmmoBp;                    // 0..10_000 bp (rearmed physically at HomeSite consuming FIFO ordnance)
    public int SupplyBp;                  // 0..10_000 bp (fuel/rations; < 1_000 degrades speed & fire rate)
    public UnitOrder Order;               // Hold, Patrol, AttackMove, CaptureSite, EscortConvoy,
                                          //   Bombard, AmphibiousAssault, CAP, CAS, SEAD, Strike, RTB
    public byte SubEntityCount;           // Logical platoon size (e.g., 8 infantry soldiers or 3 tanks)
    public byte ActiveSubEntities;        // Surviving visual sub-entities (conserved across LOD!)
    public uint EmbarkedUnitId;           // For LandingCraft/APCs: UnitId of carried Domain.Land platoon (0 = empty)
}
```

### Conserved Relevance-Based LOD (`CVG-029`, `CivicWarfare FR-018`)
- Every `UnitGroup` always exists canonically in ECS.
- When far from the player camera and not in active combat (**Strategic Macro LOD**), it renders as a single lightweight map marker / representative mesh while updating at 1–4 Hz.
- When within camera view OR engaged in combat (**Tactical Detail Bubble**), it materializes its full visual sub-entities (6–12 infantry soldiers / vehicle turrets / VFX) at 20–60 Hz with **exact conservation** of `ActiveSubEntities`, `HealthBp`, `AmmoBp`, `SupplyBp`, `MoraleBp`, and hull component states.

---

## 3. Land Warfare (Infantry + Armor + Artillery)

Upstream WSII v1.5 has **zero infantry** and splits navigation across two incompatible controllers (wave A* vs. player direct-drive). Civis MVP unifies all land forces onto **one N-polity tactical engine**:

### 3.1 Infantry Platoons (NEW — Core Gap Filled)
- **Representation:** 1 logical `UnitGroupData` (`Domain.Land`, `UnitClass.Infantry`) owning `6–12` visual sub-entities moving in loose squad formation.
- **Navigation & Urban Cover:**
  - Uses terrain heightmap + pedestrian/road paths (able to traverse forests, hillsides, and city blocks inaccessible to heavy armor).
  - Samples nearby CS2 `Building` entity density via `Cs2TerrainWaterBridge` to compute an **Urban Cover Bonus** (`0..5_000 bp` incoming damage reduction) and **Fortification Bonus** when garrisoned inside a `Fort`/`AuxBase`.
- **Unique Role — Physical Site Capture:**
  - **Only Infantry (and Mechanized Infantry)** can contest and flip `BaseSiteData.CaptureProgressBp` (`-10_000..+10_000`) by occupying the capture perimeter while enemy defenders are suppressed or cleared. Armor/artillery/air can destroy structures (`HealthBp → 0`), but capturing an intact Auxiliary Base, Port, or Airfield requires boots on the ground!
- **Morale & Suppression:** Heavy artillery, CAS strafing, or sustained fire drains `MoraleBp`; below `2_000 bp`, the platoon breaks and executes `UnitOrder.RTB` to its nearest friendly `BaseSite` (reforming once resupplied).

### 3.2 Armor & Mechanized Columns (Clean-Room Bridge of v1.5 Proven Mechanics)
- **Unified Direct-Drive + Road Network Movement:**
  - Long-range transit across tiles follows CS2's road network (`Game.Pathfind` / `RoadNetwork` waypoint spline) for high speed; tactical maneuvering and off-road assault use **zero-A* ray-fan direct-drive steering** (`DetourDegrees = {15..110}`, `RayLength = 80 m`) + **4-point terrain plane fitting** (matching v1.5's `GroundDirectDriveController` & `GroundFit` architecture, stripped of the 12-unit cap).
  - Tactical spacing: Main Battle Tanks form a staggered front line (~50 m spacing) while IFVs pull back ~70 m behind tanks to fire ATGMs over cover, deploying defensive smoke (`15 m` radius, `24 s` LOS/ATGM obscuration) when targeted.
- **Armor & Internals Ballistics (`Wsii.Civis.Combat`):**
  - Directional armor zones (Turret/Hull Front/Side/Rear + optional ERA tiles), swept-sphere `OrientedBox` hitboxes, penetration vs. RHA thickness, mobility-kill (`Engine`/`Transmission`), fire-kill (`Breech`/`Optics`), and ammo cook-off — summarized cleanly into `HealthBp` for HUD/diplomacy/save simplicity.

### 3.3 Indirect Artillery & Counter-Battery
- **Range & Arc:** `1.5–4.0 km` indirect ballistic arcs (scalable on MapExt2 28–57 km maps) firing `heavy_ordnance` from local `AmmoBp` (fed by physical `SupplyConvoy`s).
- **Counter-Battery Signature:** Firing emits a radar/acoustic signature; enemy artillery batteries and SEAD/CAS units with active radar coverage prioritize hostile firing positions.
- **City Impact Sink:** Missed shells and urban strikes route safely through `EntityCommandBuffer` to CS2's native building/vehicle damage consequence sink (never mutating `EntityManager` directly inside hot loops!).

---

## 4. Littoral Navy & Amphibious Operations (NEW — Zero Upstream On-Map Navy)

Upstream WSII v1.5 has **zero on-map ships**. Civis MVP builds a clean, terrain-grounded littoral navy directly on CS2's `WaterSystem`:

### 4.1 Water Navigation Grid (`WaterNavGrid`)
- Derived on map load (and refreshed lazily on terraform) from CS2's `WaterSystem.GetSurfaceData` (`WaterUtils.SampleDepth`).
- Coarse navigable cell grid (`32 m` or `64 m` cells on vanilla/MapExt2) tagged with `minDepthMeters` and `isShorelineBeachhead` (adjacent land cell with slope `< 15°` and zero blocking cliff/wall).
- Ships validate draft constraints before moving:
  - `PatrolCraft` / `LandingCraft`: `depth >= 2.0 m` (can navigate major rivers and shallow bays).
  - `Frigate` / `Destroyer`: `depth >= 5.0 m` (coastal waters & shipping channels).
  - `Carrier`: `depth >= 8.0 m` (deep-water patrol zones).

### 4.2 Naval Unit Classes & Mechanics

| `UnitClass` | Role | Key Systems |
|---|---|---|
| `PatrolCraft` | Fast littoral patrol, convoy escort, anti-raider river/coast defense | Autocannon + light SAM/MG; escorts `TradeConvoy` barges against coastal raiders. |
| `Frigate` | Ship-to-ship combat, **Naval Gunfire Support (NGFS)** shore bombardment, mobile **Aegis/SAM coastal air defense** | Deck gun (shore bombardment against coastal `BaseSite`s/armor), anti-ship missiles, mobile faction-scoped SAM bubble. |
| `Carrier` | Physical floating `Airfield` on deep water tiles | Stores standing naval `Fighter`/`CAS` air wings (`HomeSiteEntity = Carrier`), physically launches/recovers sorties, and **can be sunk** by coastal batteries, anti-ship missiles, or enemy ships (sinking the Carrier destroys its basing capacity!). |
| `LandingCraft` | **Amphibious transport** for `Domain.Land` platoons (`EmbarkedUnitId`) | Loads infantry/light armor at `NavalBase`, navigates `WaterNavGrid` to a valid `isShorelineBeachhead` cell, beaches, and **physically disembarks** the `UnitGroup` onto coastal terrain. Can be intercepted and sunk mid-transit by coastal forts, frigates, or aircraft (killing embarked troops with full physical conservation!). |

---

## 5. On-Map Airbases, Air Wings & Faction-Scoped IADS

Upstream WSII v1.5 has **no on-map airbases** and **no player/friendly airforce** (only hostile A-10s with 120s egress timers), while its 23-profile IADS is hardcoded "player shoots all `WarThreat`s". Civis MVP closes both gaps:

### 5.1 Physical Airbase / Carrier Sortie Lifecycle
Every aircraft (`Fighter`, `CAS`, `SEAD`, `Bomber`, `Recon`) is stationed at a physical `SiteType.Airfield` (or `UnitClass.Carrier`):
1. **Ready on Pad:** Consumes physical `fuel` + `air_munitions` from its `Airfield`'s FIFO `Store` (`SupplyLevelBp > 0`). If the Airfield is starved (`SupplyLevelBp == 0`) or destroyed (`HealthBp == 0`), **no sorties can launch from it**.
2. **Takeoff & Ingress:** Spawns at the physical runway/deck position, climbs using `TerrainFlightAvoidance` (minimum AGL clearance over CS2 heightmap), and flies along a physical 3D spline corridor across the map.
3. **Mission Execution:**
   - **`CAP` (Combat Air Patrol):** Orbits designated sector; detects and intercepts hostile aircraft, drones, and cruise missiles in air-to-air engagements.
   - **`CAS` (Close Air Support):** Loiters over target sector; engages hostile `Domain.Land` (`Infantry`, `Armor`, `Artillery`) and `SupplyConvoy`s on city roads/outer tiles with cannon bursts & guided rockets.
   - **`SEAD` (Suppression of Enemy Air Defenses):** Prioritizes active enemy `Fort` radars and SAM installations using anti-radiation missiles + flares/chaff countermeasures.
   - **`Strike` / `Bomber`:** Targets hostile `BaseSite` structural HP, runways (`Airfield`), depots (`SupplyDepot`), and naval vessels.
   - **`Recon`:** Expands polity fog-of-war / radar intelligence over outer tiles without firing (can trigger Neutral airspace warnings if no `Airspace` treaty exists!).
4. **RTB & Rearm:** Upon bingo fuel, Winchester ammo (`AmmoBp == 0`), `ForcePeace` treaty, or heavy damage, the aircraft flies back to its physical `Airfield`/`Carrier`, lands, and enters physical repair/rearm (consuming FIFO stock).

### 5.2 Faction-Scoped Air-Defense Integration (Wrapping WSII IADS)
- When vendor `WarSkylinesII.dll` is present, `WsiiExtensionBridge` registers Civis air sorties/munitions via `WarSkylinesExtensionApi` (`DefenseProfileApiVersion = 1`) and wraps target engagement checks with **Polity ROE**:
  - **Neutral / Cooperative / Allied / Airspace-Treaty aircraft:** SAMs and radars track (`RadarContact`), issue an airspace violation warning if unauthorized, and **HOLD FIRE**.
  - **ActiveConflict (AtWar) / Raider aircraft:** Full IADS fire-control engagement (IR/Radar/Hit-to-Kill seekers, flare/chaff countermeasures).
- When `WarSkylinesII.dll` is not installed (or for AI Lord `Fort` SAM batteries), `Wsii.Civis.Mod` runs a lightweight built-in faction-scoped SAM/AAA engagement loop using the exact same ROE table so **enemy SAMs at a Lord's FOB shoot back at player CAS aircraft!**

---

## 6. Autonomous Rule-Symmetric Lord AI Planner (`LordAiPlannerSystem`)

Every AI `Lord` and `LocalFaction` (with `PolityFlags.AiEnabled`) runs a low-frequency (1–0.2 Hz) deterministic utility planner obeying the **exact same rules and budget** as the player:
1. **Peacetime Maintenance & Growth (Default Behavior):**
   - Collects tile taxes, maintains `SupplyConvoy`s to its own `AuxBase`/`FOB`/`Airfield`, builds defensive garrisons up to budget, and proposes `Trade` pacts with connected `Cooperative` neighbors.
   - **Never suicide-rushes the player while `Neutral`/`Cooperative`.**
2. **Border Staging (Pre-War):**
   - When pairwise `DiplomaticState` degrades to `Strained` or `Escalating` (or `AggressionBp` is high and a valuable unclaimed/border tile sits adjacent), the Lord moves standing forces to physical border staging zones (visible to player recon!).
3. **Combined-Arms War Execution (`ActiveConflict`):**
   - Picks a physical target matching its active `WarGoal` (e.g., an enemy `FOB`, `Port`, or `AuxBase`).
   - Coordinates available domains: dispatches `SEAD`/`CAP` if it owns an operational `Airfield`, routes `LandingCraft` + `Frigate` escort if separated by water and owning a `NavalBase`, advances `Armor` + `Infantry` + `Artillery` along roads/terrain, and protects its own `SupplyConvoy`s.
4. **Rational Peace Negotiation:**
   - Once its `WarGoal` is achieved — OR once its treasury/supply collapses (`SupplyLevelBp < 1_500` across sites) — the Lord proposes a concrete `Peace` treaty (annexing captured goal tile or accepting status quo) instead of fighting an infinite zombie war.

---

## 7. Persistence & Save/Load (`KeyedSerializer` — Zero 12-Slot Cap)

Replace upstream v1.5's hardcoded 12-slot `WarGroundDefenseSave` completely:
- Use `CivicWarfare`'s self-describing **`KeyedSerializer`** over `Colossal.Serialization.Entities.IWriter` / `IReader`:
  - Root sentinel `"__civis_save_format_version"` (`SAVE_FORMAT_VERSION = 1`) + per-system schema versions (`PolitySaveVersion`, `DiplomacySaveVersion`, `SiteSaveVersion`, `UnitSaveVersion`, `LedgerSaveVersion`, `ConvoySaveVersion`).
  - Unbounded lists/buffers (`MAX_FIELDS_PER_BLOCK = 4096`, `MAX_BUFFER_ELEMENTS = 100_000`) saving every `Polity`, `BaseSite`, `DiplomaticRelation`, active `Treaty`, `UnitGroup` (including embarked units, hull state, ammo/supply/morale), active `Convoy` (including in-transit cargo lots & escrow), and `Ledger`/`Store` snapshot with SHA-256 / BLAKE3 state checksum (`AC-17`).
  - **`PostLoadValidationSystem` (PLVS)** rebinds `Entity` references (`HqSiteEntity`, `HomeSiteEntity`, `LinkedCs2Building`) cleanly after load, rejecting corrupted/impossible states loudly (`StrictTagMismatch = true` in unit tests; graceful unknown-key skip in production).
