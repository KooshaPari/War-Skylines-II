# 03 — On-Map Diplomacy, Treaties & WorldBox Civ Controls

> **Goal:** Combine `KooshaPari/Civis`'s canonical multipolity diplomacy model (ordered `Pair`, 8-state FSM, basis-point Treaties, `CasusBelli`, emergent 4-signal friction, breach penalties) with **Manor Lords** on-map War Goals and **WorldBox** real-time sandbox god controls — all 100% on-map, neutral-by-default, and idempotently admitted through `CommandLedger`.

---

## 1. Pairwise Diplomacy Data Model (Canonical `Civis` Alignment)

Pairwise diplomatic state **never lives inside per-polity structs** (eliminates asymmetric drift). Every pair of polities is keyed by a canonical ordered key:

```csharp
public readonly struct PolityPair : IEquatable<PolityPair>, IComparable<PolityPair>
{
    public readonly uint Lo; // Always Lo < Hi
    public readonly uint Hi;
    public PolityPair(uint a, uint b) { Lo = a < b ? a : b; Hi = a < b ? b : a; }
}
```

### 8-State Geopolitical FSM (`DiplomaticState : byte` — from `Civis CIV-0105`)

All economy/military multipliers use **integer milli (`i32 / 1_000`)** — zero floats:

| Enum Value | Coarse Stance | Default For | Trade Avail (milli) | Border Access | Combat ROE |
|---|---|---|---:|---|---|
| `Alliance = 7` | `Allied` | Manual / Treaty | `1200` | Open + Airspace + Mutual Defense | Defends ally, shares radar tracks |
| `Cooperative = 0` | `Neutral/Friendly` | **Default for all `Lord` & `LocalFaction` spawns** | `1000` | Trade/Open if Treaty active | **Never fires; holds fire on passage unless provoked** |
| `Strained = 1` | `Neutral` | Border tension / airspace warning | `750` | Restricted | Issues diplomatic warnings; radars track, SAMs hold fire |
| `Sanctioned = 2` | `Hostile` | Trade embargo / treaty breach | `150` | Closed | Seizes contraband convoys; no full-scale assault |
| `Escalating = 3` | `Hostile` | Massed border forces / skirmish | `50` | Closed | Localized border skirmishes & interdiction |
| `ActiveConflict = 4` | `AtWar` | Declared War / `WhisperOfWar` / `Raider` default | `0` | Hostile | Full combined-arms ops toward active `WarGoal` |
| `Deescalating = 5` | `Neutral` | Active ceasefire / peace negotiation | `400` | Truce line | Active combat orders immediately revert to `RTB` |
| `ColdWar = 6` | `Hostile` | Post-war rivalry / proxy funding | `100` | Closed | Proxy funding, intel/radar tracking, no direct shooting |

- **`Vassal` Relationship:** Modeled as an active `TreatyType.Vassalage` treaty (overlord → vassal) paired with `DiplomaticState.Alliance` or `Cooperative`, paying periodic tribute (`tribute_minor_per_day`) and sharing airspace/ports.
- **`standing` scalar:** `int32` in `[-1000, +1000]`, default `0` for `Lord` / `LocalFaction` (`-600` for `Raider`). Decays gradually toward baseline when no friction or trade is active.

### Emergent 4-Signal Diplomacy & Culture Bias (from `Civis/crates/diplomacy/emergent.rs` & `N2`)

Every diplomacy cadence tick (e.g., once per in-game day, skipped when `PolityFlags.DiplomacyLocked` is set), `DiplomacySystem` updates pairwise `standing` and tension from **four observable on-map signals** — never scripted timers:

1. **Border Friction:** Count of adjacent tile borders + military units / SAMs / `Fort`s stationed within 1 tile of a neighbor's boundary (`tension_delta`).
2. **Trade Interdependence:** Completed physical `TradeConvoy` volume between the pair (`standing_bonus`).
3. **Shared Enemies / Allies:** Mutual hostility toward a common `ActiveConflict` foe or shared `Raider` suppression near a neighbor's border (`standing_bonus`).
4. **Cultural Distance (`N2_CULTURE_DIPLOMACY_SPEC`):** RMS delta of 4-axis `CultureProfile` seeds produces a peace-threshold bias in `[0, +3000]` (reduces likelihood of spontaneous war between culturally aligned polities without forcing artificial aggression).

---

## 2. Treaties, Breaches & On-Map War Goals

### Treaties (`TreatyType : byte`)

| Type | Effect on Physical World | Structured Terms (Integer BPS / Minor) |
|---|---|---|
| `Peace` | Transitions `ActiveConflict` → `Deescalating` → `Cooperative`; enforces truce duration (`expiration_tick`); locks in resolved `WarGoal` territory transfers. | `truce_ticks`, `transferred_tile_coords[]` |
| `Trade` | Enables physical `TradeConvoy` trucks & cargo barges between connected `SupplyDepot`/`Port`/`MainHQ` sites; generates mutual treasury delta. | `trade_ratio_a_bp`, `trade_ratio_b_bp` (`10_000 = 100%`), `tariff_bp` |
| `OpenBorders` | Grants land transit & rail/highway passage without triggering border friction. | `military_access: bool`, `civilian_transit: bool` |
| `Airspace` | Grants air corridor overflight rights; SAMs hold fire on permitted faction aircraft. | `military_overflight: bool`, `radar_sharing: bool` |
| `NonAggression` | Prohibits AI war declaration while active; breaking incurs full breach penalty. | `expiration_tick` |
| `DefensivePact` | Automatically invites/triggers `AllyDefense` `CasusBelli` if either party is attacked. | `mutual_defense: bool` |
| `Alliance` | Full military & economic alignment (`DiplomaticState.Alliance`, open borders, airspace, radar track sharing). | `mutual_defense: true`, `trade_ratio` bonus |
| `Tribute` | Periodic double-entry transfer (`payer CASH → recipient CASH`) from vassal/weaker polity to overlord/raider. | `tribute_minor_per_cycle`, `cycle_ticks` |
| `Vassalage` | Subordinate polity keeps its city/sites but pays tribute and shares airspace/ports with overlord. | `overlord_polity_id`, `tribute_bp` |

- **Treaty Breach Rule (`Civis FR-DIPL-004`):** Declaring war while an active binding `Peace`, `NonAggression`, `DefensivePact`, or `Alliance` treaty exists emits `TreatyBroken` (`diplomacy.treaty.broken.v1`), sets `TreatyStatus.Broken`, and applies **`BREACH_REPUTATION_PENALTY = -500`** to global standing + `LegitimacyMilli` penalty!

### On-Map War Goals & `CasusBelli` (No Endless Grind, No Game-Over)

Wars are declared with a concrete `CasusBelli` (`TerritorialDispute`, `SanctionBreakthrough`, `AllyDefense`, `ResourceCorridorSeizure`, `ProxyConflict`, `RetaliationStrike`, or `GodIntervention`) and a physical on-map `WarGoal`:

| `WarGoalType` | Physical Target (`goal_target_id`) | Resolution Condition | Continuous Outcome (No Match-End!) |
|---|---|---|---|
| `AnnexTile` | Specific `TileCoord` / `BaseSite` (`AuxBase`, `Port`, `FOB`) | Attacker holds `CaptureProgressBp == 10_000` on target site/tile for truce check. | Peace treaty permanently flips ownership of the target tile & `BaseSite` to victor; both polities keep playing. |
| `DestroyHQ` | Target polity's `MainHQ` `SiteId` | Target `MainHQ` reaches `HealthBp == 0` or is captured. | Target polity collapses or surrenders; remaining outer sites either flip to victor or fracture into neutral `LocalFaction`s. |
| `DemilitarizeSite` | Specific `Airfield`, `NavalBase`, or `Fort`/SAM site | Target military site is destroyed (`HealthBp == 0`) or disarmed. | Peace treaty imposes demilitarization truce on that tile; civilian city continues untouched. |
| `Vassalize` | Target `PolityId` | Warscore threshold (`>= 7_500 bp`) via site captures / force attrition. | Target polity becomes a tribute-paying `Vassal` retaining its map footprint. |
| `ClearRaiders` | `RaiderCamp` `SiteId` | Camp razed/captured. | Convoy/district drain ceases immediately; nearby Neutral Lords gain `+100` opinion. |

### Lord-vs-Lord Autonomous Diplomacy
- Every pair `(Lord A, Lord B)` uses the **exact same `DiplomaticRelation` matrix** as `(Player, Lord A)`.
- Two AI Lords can sign `Trade` pacts (sending real cargo trucks between their outer-tile HQs), form `Alliance`s, accumulate border friction, or fight localized border skirmishes over an unclaimed resource tile **without player intervention** — making the outer map feel genuinely alive like WorldBox + Manor Lords.

---

## 3. WorldBox-Style Civ Controls (`SandboxGodSystem`)

A dedicated **God Toolbar** (always accessible, works **even while paused** via `SystemUpdatePhase.ModificationEnd`!) lets the player sculpt and direct the living sandbox at any moment.

### All God Commands Route Through `CommandLedger`
Every button/brush click emits a validated **`civitas.p1.command` v1** envelope (`schemas/god_command.schema.json`) processed by `CommandLedger` (idempotent `command_id`, `expected_revision`, `actor.kind = "god" | "player"`), guaranteeing:
1. Full determinism & audit trail (distinguishing attributed God actions from organic Leader decisions per `CVG-019`),
2. Zero duplicate-click race conditions, and
3. 100% parity between UI toolbar clicks and live-process BDD tests hitting `POST /civis/god` on `CivisTestBridgeSystem` (`127.0.0.1:8643`)!

### God Toolbar Capabilities

| Category | God Action (`god_action`) | UX & Behavior |
|---|---|---|
| **Polity & Site Brushes** | `SpawnPolity` | Click any map tile to drop a new `Lord` (`MainHQ`), `LocalFaction`, or `Raider` (`RaiderCamp`) with starter treasury & garrison. Uses **Find It** reflection prefab picker (if installed) to let the player stamp any vanilla/DLC/modded building as the HQ compound! |
| | `PlaceBaseSite` | Stamp an `AuxBase`, `FOB`, `Port`, `NavalBase`, `Airfield`, `SupplyDepot`, `Fort`, or `RaiderCamp` for any polity (including Player) on any valid tile (`Anarchy`-compatible outer-tile placement). |
| | `PaintTile` | Brush-paint or erase map tile ownership for any `PolityId` (instant border redraws, recalculating border friction graph). |
| | `SpawnUnit` | Drop a standing `UnitGroup` (`Infantry`, `Armor`, `Artillery`, `PatrolCraft`, `Frigate`, `Carrier`, `LandingCraft`, `Fighter`, `CAS`, `SEAD`, `Bomber`) directly onto the map for any polity. |
| **WorldBox Diplomatic Powers** | `WhisperOfWar` | Click Polity A → click Polity B (or Player): immediately transitions `(A, B)` to `ActiveConflict`, attaches `CasusBelli.GodIntervention` + default `WarGoal`, and issues an active offensive planning trigger to Polity A. |
| | `ForcePeace` | Click Polity A → click Polity B: immediately signs a `Peace` treaty, transitions `(A, B)` to `Cooperative` (`standing >= +200`), and **immediately reverts all active combat orders between A and B to `RTB`** (units disengage cleanly without despawning). |
| | `TriggerRebellion` | Click any non-HQ `BaseSite` (e.g., an enemy Lord's rear `FOB` or `AuxBase`): splits that site + its tile into a newly spawned `LocalFaction` (or `Raider`) in `ActiveConflict` with its former owner! |
| | `SetRelation` | Direct standing/state override (`Alliance`, `Cooperative`, `Strained`, `Sanctioned`, `ColdWar`, `ActiveConflict`). |
| **Per-Polity AI & Sandbox Toggles** | `SetPolityFlags` | Live toggles per polity: `AiEnabled` (frozen/passive vs. autonomous), `InfiniteSupply` (disable logistics starvation for sandbox testing), `DiplomacyLocked` (prevent autonomous war/peace declarations), `Invulnerable`, `TradeEnabled`, plus `AggressionBp` slider (`0..10_000`). |

### Soft-Wrapping `Find It` via Reflection (Zero Hard Dependency)
- On `SandboxGodSystem.OnCreate()`, probe loaded assemblies for `FindIt` (`TDW`, PDX 77240).
- If present, bind reflection delegates to `Find It`'s Prefab Picker async API (`SelectPrefab` / `GetSelectedPrefabs`) so the "Custom Building / Fort Stamp" button opens `Find It`'s full searchable asset browser.
- If absent (`AC-19` graceful degradation), seamlessly fall back to a compact built-in list of vanilla CS2 industrial/civic/military-compatible prefabs + `BaseSite` markers without throwing or disabling the God Toolbar.
