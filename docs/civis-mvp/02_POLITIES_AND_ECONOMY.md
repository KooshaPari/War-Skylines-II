# 02 — Polities, Auxiliary Bases & Continuous Logistics Economy

> **Goal:** Unify **Manor Lords** territorial polities & auxiliary bases with `p1r/`'s proven integer double-entry accounting, FIFO inventory, and physical non-teleporting freight custody — running 100% on-map inside CS2.

---

## 1. Unified On-Map Polity Model (Reconciled with `Civis` & `p1r/`)

Every actor on the map — the **Player**, every **Major Enemy/Neighboring Lord**, every **Local Breakaway Faction**, and every **Raider Clan** — is represented by the exact same `Polity` entity and obeys the exact same economic and logistics rules (rule symmetry per `CivicWarfare FR-021`).

### Polity Types (`PolityType : byte`)

| Type | Default Stance to Player | Territory & Bases | Economic Loop |
|---|---|---|---|
| `Player = 0` | Self | Main CS2 City + optional **Auxiliary Bases** (ports, forts, airfields, resource outposts) placed anywhere in owned/unclaimed tiles. | Linked to vanilla CS2 `PlayerMoney` via `BudgetApplySystem` native upkeep bridge (adapted from `WarEconomySystem`) + double-entry `Ledger` (`fund/operating`, `fund/capital`, `fund/emergency`). |
| `Lord = 1` | **`Neutral` (`standing = 0`)** | Physical **On-Map Forward HQ** mini-city/compound in outer map tiles + expands into `AuxBase`, `FOB`, `Port`, `NavalBase`, `Airfield`, `SupplyDepot`. | Taxes/extracts from its held tiles & `BaseSite`s, runs commercial trade convoys with Neutral/Friendly polities, funds its own standing forces & resupply. |
| `LocalFaction = 2` | **`Neutral` (`standing = 0`)** | Peripheral district/tile settlement (e.g., breakaway town, independent port, rebellion splinter). | Local production + trade; can be peacefully integrated/vassalized, bribed, traded with, or militarily annexed. |
| `Raider = 3` | **`Hostile` (`standing = -600`)** *(toggleable via God Toolbar)* | Dynamic or God-placed `RaiderCamp` in unpatrolled forests, ruined districts, or outer industrial outskirts. | Siphons nearby unescorted convoys and raids peripheral districts until cleared by infantry/armor, airstrikes, or paid tribute/mercenaries. |

### Canonical ECS Component: `PolityData` (`Wsii.Civis.Components`)

```csharp
public struct PolityData : IComponentData
{
    public uint PolityId;                 // Canonical Civis PolityId (0 = Player, 1..N = AI/Raiders)
    public PolityType Type;               // Player, Lord, LocalFaction, Raider
    public Entity HqSiteEntity;           // Physical MainHQ BaseSite on the CS2 map (Entity.Null if destroyed/stateless)
    public long TreasuryMinor;            // Integer minor units (100 minor = 1 credit; ZERO floats)
    public int AggressionBp;              // 0..10_000 bp (WorldBox slider: 0 = pacifist, 10_000 = expansionist)
    public int LegitimacyMilli;           // 0..1_000 (from Civis CIV-0105)
    public int UnrestMilli;               // 0..1_000 (high unrest risks LocalFaction rebellion)
    public int CohesionMilli;             // 0..1_000
    public uint ColorRgba;                // Territory border & banner tint
    public PolityFlags Flags;             // AiEnabled, InfiniteSupply, DiplomacyLocked, Invulnerable, TradeEnabled
    public uint CultureSeed;              // 4-axis CultureProfile seed for N2 cultural distance bias
}
```

*(Note: Full variable-length fields — polity name, owned tile coordinates `int2[]`, detailed `Ledger` accounts, and `Store` FIFO lots — live in attached `IBufferElementData` buffers or `Wsii.Civis.Core` managed state keyed by `PolityId`, persisted cleanly via `KeyedSerializer` with zero 12-slot limits.)*

---

## 2. Main City + Auxiliary Bases (`BaseSite`)

Neither the Player nor AI Lords are forced into a single urban blob. Any polity can establish **Auxiliary Bases** on owned or unclaimed tiles (outer tiles supported via `MapExt2` / `529 Tiles` using dynamic `TerrainSystem.worldSize`).

### Site Types (`SiteType : byte`)

| `SiteType` | Role | Primary Capabilities | Externalities / Requirements |
|---|---|---|---|
| `MainHQ = 0` | Capital / Lord HQ compound | Command center, treasury vault, recruitment, diplomacy anchor. Capturing/destroying resolves `DestroyHQ` / `Vassalize` War Goal (never ends game!). | Road/rail/water access; houses primary garrison & depot. |
| `AuxBase = 1` | Auxiliary city/outpost | Secondary urban/industrial/resource hub (Manor Lords-style regional manor). | Must connect to `MainHQ` or `SupplyDepot` via physical convoy route to avoid shortage. |
| `FOB = 2` | Forward Operating Base | Staging ground for infantry/armor/artillery near borders; repairs & rearms ground units. | Consumes physical ammo & fuel deliveries; `SupplyLevelBp == 0` halts unit rearming/spawning. |
| `Port = 3` | Commercial coastal/river port | Dispatches & receives sea trade convoys + cargo barges. | Requires `WaterSystem` depth `>= 4.0 m` within shoreline snap radius. |
| `NavalBase = 4` | Military shipyard & naval dock | Builds, repairs, rearms, and launches Patrol Craft, Frigates, Carriers, and `LandingCraft`. | Requires `WaterSystem` depth `>= 6.0 m` (deep-water channel) + `SupplyDepot` link. |
| `Airfield = 5` | Physical runway / helipad base | Houses standing air wings; physically launches CAP, CAS, SEAD, Recon, and Strike sorties with RTB/rearm. | Requires flat runway footprint (or `Anarchy`-style terrain leveling) + fuel/ordnance supply. Destroying the Airfield physically stops sorties from it. |
| `SupplyDepot = 6` | Logistics warehouse / hub | Holds FIFO lots (`food`, `fuel`, `ammo`, `parts`, `medicine`) and dispatches physical Supply/Trade Convoys. | Storage slot capacities by class (`dry`, `fuel`, `cold`, `controlled`, `ordnance`) mirroring `p1r/inventory.py`. |
| `Fort = 7` | Hardened defensive bastion / SAM site | High-HP fortification, artillery/AT emplacement, or coastal battery; wraps WSII IADS radars/SAMs. | Projects local zone of control & border tension if built adjacent to a Neutral Lord's tile. |
| `RaiderCamp = 8` | Unaligned raider hideout | Spawns small raiding parties that ambush unescorted convoys & siphon peripheral depots. | Cleared when captured or razed; clearing stops periodic convoy/district drain immediately. |

### `BaseSiteData` ECS Component

```csharp
public struct BaseSiteData : IComponentData
{
    public uint SiteId;
    public SiteType Type;
    public uint OwnerPolityId;
    public int2 TileCoord;                // Grid tile index (scaled dynamically to TerrainSystem.worldSize)
    public float3 WorldPosition;
    public int HealthBp;                  // 0..10_000 bp (0 = Ruined / Non-operational)
    public int MaxHealth;                 // Structural hitpoints (e.g., 1000..25000)
    public int SupplyLevelBp;             // 0..10_000 bp; derived from physical FIFO stock in site store
    public int CaptureProgressBp;         // -10_000 (contested/attacker) .. +10_000 (secure owner)
    public uint CapturingPolityId;        // Polity currently contesting capture (uint.MaxValue if none)
    public Entity LinkedCs2Building;      // Optional vanilla/FindIt CS2 Building entity
    public Entity ParentDistrict;         // Optional CS2 District entity
    public uint GarrisonCap;              // Max standing UnitGroups stationed here
}
```

### Territory Ownership & Border Rules
- Map tiles are indexed on a dynamic grid derived from `TerrainSystem.worldSize` (default CS2 23×23 = 529 tiles; scales cleanly to MapExt2 28 km / 57 km without hardcoded `14336f` constants).
- Each tile has an owning `PolityId` (`uint.MaxValue` = Unclaimed).
- **Border adjacency** between Polity A and Polity B is computed directly from owned tile grids (`BTreeSet` / sorted tile adjacency) and feeds directly into `DiplomacySystem`'s border friction signal!
- Placing a `MainHQ`, `AuxBase`, `FOB`, or `Fort` claims its tile (if unclaimed) and marks it for territory tint rendering in the Civis InfoView overlay.

---

## 3. Bridging `p1r/` Accounting & Physical Convoys into CS2

Rather than inventing a second simplified economy, Civis MVP **directly preserves the `p1r/` economic invariants** (verified by 107 passing tests in `p1r/tests/`):

### 3.1 Fixed Simulation Tick Pipeline (Mirroring `p1r/P1_PROFILE.json`)
Every economic simulation step (1 Civis Econ Tick = 1 in-game hour, or configurable cadence decoupled from 60 Hz tactical combat) executes in strict deterministic order:
1. `scheduled_events_and_expiry` — treaty expirations, repair inspections, spoilage ticks.
2. `observations_and_proposals` — AI Lord economic/trade/diplomacy proposals + player queued commands from `CommandLedger`.
3. `validate_and_reserve` — double-entry escrow reservation (`CASH → ESCROW`), FIFO stock reservation (atomic rollback on shortfall).
4. `transport_and_receipt` — advance physical road/rail/water `SupplyConvoy` and `TradeConvoy` entities; process arrivals, cargo custody transfer (`custody/{vehicle_id}` → destination `Store`), escrow settlement, and return legs.
5. `utilities_and_backup` — lifeline checks (power/water/fuel for bases, clinics, depots).
6. `production_construction_repair` — base production WIP, repair projects (requiring parts + crews + inspection tick, per `p1r/projects.py` F2 oracle), and unit recruitment/rearming.
7. `threat_resolution` — resolve ambush/interdiction impacts on convoys and `BaseSite` damage.
8. `needs_and_settlement` — garrison upkeep, civilian care/food access, tribute transfers.
9. `spoilage_wear_care_displacement_politics` — cold-chain/food spoilage, unrest/legitimacy updates, displacement checks.
10. `reconcile_publish_snapshot` — assert `Ledger` zero-sum + `ledger.balance(owner, "inventory") == store.value_minor(owner)`, then publish throttled UI snapshots.

### 3.2 Physical Supply & Trade Convoys (No Teleportation — `AC-04`)

Two flavors of physical convoy run on the **same `ConvoyMovementSystem`** using CS2's native `Game.Pathfind` (road/rail) and `WaterSystem` shipping/coastal channels (sea barges):

1. **Internal `SupplyConvoy` (Same Polity):**
   - Runs from `SupplyDepot` / `MainHQ` / `Port` → `AuxBase` / `FOB` / `Airfield` / `NavalBase` / `Fort`.
   - Carries physical FIFO lots (`ammo`, `fuel`, `parts`, `food`, `medicine`).
   - **Interdiction rule:** If a hostile unit, airstrike, or Raider ambush destroys the physical convoy vehicle mid-route:
     - Cargo in `custody/{vehicle_id}` is lost (or partially looted if raided by a `RaiderCamp`),
     - Escrowed transport costs settle as loss,
     - The destination `BaseSite` does NOT receive the delivery; as its garrison fights, its `SupplyLevelBp` drops toward `0`, halting rearming and replacement spawns until a new convoy arrives!
   - **Route closure rule (`p1r/freight.py` F1 oracle):** If a road/bridge segment is destroyed by combat or closed, the convoy enters `ConvoyState.Held` (halting transit clock) until either rerouted around the break (with escrow top-up) or cleared.

2. **Cross-Polity `TradeConvoy` (Peacetime Economy):**
   - Triggered automatically when two polities have an active `TreatyType.Trade` (or `OpenBorders` + `Cooperative`/`Friendly` stance) AND a valid physical road, rail, or water connection between their `MainHQ`/`Port`/`SupplyDepot`.
   - Dispatches real commercial cargo trucks or cargo barges moving visibly across the CS2 map between Player depots and Neutral Lord HQs.
   - On physical arrival: settles double-entry postings (`buyer INVENTORY/CASH`, `seller COGS + CASH/REVENUE`, tariff/customs share per treaty `trade_ratio_a/b` bps), increasing both treasuries and improving pairwise `standing` via trade interdependence!
   - **Disruption rule:** Canceling the `TradePact`, closing borders, declaring war, or a `RaiderCamp` ambushing the trade road visibly halts/destroys the physical traffic and cuts revenue immediately.

### 3.3 Core Goods Set for Civis MVP (Subset of `p1r/P1_PROFILE.json` + Military Ordnance)
- **Civilian & Strategic Lifelines:** `food`, `fuel`, `medicine`, `construction_materials`, `electrical_parts`, `industrial_goods`.
- **Combined-Arms Munitions:** `small_arms_ammo`, `heavy_ordnance` (tank/artillery shells & ATGMs), `air_munitions` (SAMs, AAMs, bombs, rockets).
- Every good carries integer `unit_mass_kg`, `base_price_minor`, `storage_class` (`dry`, `fuel`, `cold`, `controlled`, `ordnance`), and optional spoilage rules (cold-chain 2-tick grace / 1000 bp/tick; food 168-tick expiry / 500 bp/tick).

### 3.4 CS2 Vanilla Treasury Integration (`WarEconomySystem` Bridge Pattern)
- For `PolityId == 0` (Player), do **not** directly mutate `PlayerMoney` from arbitrary systems.
- Reuse upstream WSII's proven `BudgetApplySystem` upkeep pattern: register a single Civis virtual service upkeep/revenue instance updated after `BudgetApplySystem` so vanilla CS2's budget panel stays 100% consistent with Player's `TreasuryMinor`, trade revenue, auxiliary base upkeep, and standing military payroll.
