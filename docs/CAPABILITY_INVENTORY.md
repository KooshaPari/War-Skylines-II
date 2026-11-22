# War Skylines II 0.1.1.50: capability inventory from the shipped binary

Status: evidence-based inventory derived from the release artifact, not from release notes.
Date: 2026-11-22.
Artifact: `War_Skylines_II_0.1.1.50_Early_Access_Unstable.zip`
SHA-256: `9f9c3ff2d49e7854a114afa01cb67c698736a86a668d6a77bd41085f4d6419ed` (matches the
published release hash and the published `.sha256` asset).
Method: `ilspycmd 11.0.0.9375` full decompile of `Build/Content/WarSkylinesII.dll` (50,958,336
bytes), plus embedded-resource listing. No game code was executed.

## 1. What the public surface actually is

| Item | Value |
|---|---|
| Public repo `realbalakona/War-Skylines-II` | 1 commit (`30247f5`), 1 branch, 1 file (`README.md`, 22 words) |
| Tags | `v0.1.1.47` and `v0.1.1.50`, both on that single commit |
| Release assets (all) | 3 build ZIPs plus one 117-byte `.sha256` |
| Source in any asset | none |

Conclusion: the project is publicly distributed, not openly developed. There is no commit stream
to follow and no source tree to fork. The binary is the only available description of the design.

## 2. Binary composition

| Measure | Value |
|---|---|
| Decompiled C# files | 398 |
| Decompiled C# size | 4.25 MB |
| Assembly size | 50.96 MB |
| Embedded resources | 12 VFX PNGs, ~76 WAV audio files, 1 bundled texture |
| Assembly dependencies | `Game.dll`, Unity Entities/Mathematics/Burst, Colossal.Serialization |

The size is dominated by embedded media, not code. The code itself is compact and readable after
decompilation, with minimal obfuscation: original class and method names are intact throughout.

## 3. Namespace map (18 namespaces, ~250 types)

| Namespace | Role |
|---|---|
| `WarSkylinesII` | `Mod` entry point, performance probe, logging |
| `WarSkylinesII.Core` | War state, event bus, casualty ledger, simulation clock, terrain/water resolvers, bootstrap |
| `WarSkylinesII.Conflict` | Attack packages, waves, war director |
| `WarSkylinesII.Threats` | A-10, Shahed, cruise/ballistic/glide missiles, radar contacts, countermeasures |
| `WarSkylinesII.Combat` | Ballistics, gun/SAM fire control, interceptors, impact consequences, civilian casualty finalize |
| `WarSkylinesII.Defense` | Defense registry, profiles, purchases, logistics, crew experience, placement, radar network |
| `WarSkylinesII.Targeting` | Strategic damage, targeting, repair |
| `WarSkylinesII.Economy` | Military funds, industry production, factory materials, treasury bridge, upkeep |
| `WarSkylinesII.Strategic` | Nations, diplomacy, coalitions, campaign calendar, world-war ledger, news, story branches |
| `WarSkylinesII.Stats` | Defense statistics, war statistics, wave history |
| `WarSkylinesII.Integration` | Chirper and media integration |
| `WarSkylinesII.GroundIntegration` | Ground invasion host integration, placement tool, world adapter |
| `GroundInvasion` | Route planning, ground vehicle simulation, projectile stepping, weapon controller, waves |
| `GroundInvasion.Unity` | Runtime model and presentation layer |
| `WarSkylinesII.Visuals` | VFX systems, particles, sprites, audio services |
| `WarSkylinesII.UI` | Debug/production UI, telemetry revision, research catalog |
| `WarSkylinesII.API` | Third-party extension API |
| `Unity.Entities.CodeGeneratedRegistry` | Generated ECS type registry |

## 4. State model

Roughly 60 ECS component structs; about 35 implement `Colossal.Serialization.Entities.ISerializable`,
so they are saved with the city.

Core persistent singletons:

| Component | Fields |
|---|---|
| `WarState` | `Phase`, `Intensity`, `WaveNumber`, `WarElapsedSeconds`, `MilitaryFunds`, `TotalManpower`, `AssignedManpower`, `DefenseRating`, `ActiveAttack` |
| `WarEconomyState` | economy `Mode` (including `Unlimited`), last military-tax transfer |
| `WarLogisticsState` | logistics mode and supply state |
| `WarIndustryState` | `GunAmmunition`, `GuidedMissiles`, `StrategicInterceptors` plus targets, `LastReason`, `LastProduct`, `LastDelta` |
| `WarFactoryMaterialInventory` | `Metals`, `Chemicals`, `Machinery`, `Electronics`, four `Incoming*`, `DeliveryRemainingGameHours`, `CompletedDeliveries` |
| `WarDirectorControl` | director pacing and control flags |

Serialization is disciplined: every persisted component carries a `SchemaVersion`, writes that
version first, and clamps read values back into range on load. That is a real, working save
migration pattern, and it is the single strongest engineering signal in the codebase.

## 5. Public extension API

`WarSkylinesII.API.WarSkylinesExtensionApi` (public static, `DefenseProfileApiVersion = 1`):

- content registration: `RegisterThreat`, `RegisterWeapon`, `RegisterDefense`, `RegisterDefenseBundle`, `RegisterAttackPackage`, `RegisterThreatSpawner`, `RegisterDefenseAmmoAdapter`
- lookups: `TryGetDefenseProfile`, `TryGetWeaponProfile`
- entity operations: `AttachPurchasedDefense`, `SetDefensePosition`
- funds: `SpendMilitaryFunds(em, amount, reason, out fundsAfter)`, `CreditMilitaryFunds(em, amount, source)`
- rules queries: `CanWeaponEngage`, `GetWeaponPriority`
- `ReapplyExtensions()` replays cached registrations after a load

This is a genuine integration seam for a companion mod: another assembly can register threats,
weapons, defenses, attack packages, spawn logic and ammunition adapters, and can spend or credit
military funds, all without touching the source.

## 6. What is genuinely built

- Air/missile defense combat: guns, SAMs, interceptors, seeker countermeasures, chaff and flares, ballistics with swept collision, per-weapon fire control.
- Threat simulation: aircraft flight and crash, Shahed swarms, cruise/ballistic/hypersonic/glide profiles, radar contacts and tracking rings.
- Ground invasion: sampled road/terrain route planning, vehicle motion with braking and recovery, articulated runtime models, projectile physics, anti-tank defenses.
- Strategic damage: buildings carry integrity, state and hit count; damage categories, repair delay and per-hour repair; casualties recorded for civilians and military.
- Economy, thin but real: military funds with a spend/credit service, military-tax transfer, upkeep, three munition products with production targets and a reason code, four factory materials with delivery timers.
- Strategic layer, deep: nations, relationships, diplomacy, agreements, coalitions, war ledger, news cadence, story branches, city-state alignment.
- Presentation: extensive VFX, audio, sirens, Windows UI panels, telemetry revision counters.
- Performance: a probe system and explicit budget classes for VFX.

## 7. What is thin or absent

| Area | Reality in the binary |
|---|---|
| Goods taxonomy | 4 factory materials plus 3 munition products. No 16-good or 50-firm model. |
| Economic agents | No firms, households, government accounts, ownership or equity. One treasury scalar plus a mode. |
| Accounting | `SpendMilitaryFunds` accepts a `reason` string and discards it. No postings, no double entry, no reconciliation. |
| Freight | Deliveries are a timer field (`DeliveryRemainingGameHours`), not vehicles on routes. |
| Recipes | No recipe or mass-balance engine. Production is rate-based on stock targets. |
| Manpower | Two integers. No crews, no availability, no per-unit binding. |
| Infrastructure | Service loss and repair exist only for strategic assets, not a general infrastructure graph. |
| Politics and civilians | Two casualty counters plus the separate nation-level geopolitics layer. No household response, no legitimacy, no policy. |
| Command protocol | No command IDs, no replay log, no idempotency, no uncertain-result state. Callers invoke services directly. |
| Save integrity | No checksums or tamper detection on mod state. |
| Tests | No test assembly, no fixtures, no harness in the shipped build. |

## 8. Engineering assessment

Strengths: coherent state ownership around a single state entity, disciplined versioned
serialization, a real extension API, clear namespace separation between combat domains, and
loads of finished presentation work. The hard simulation math (ballistics, guidance, countermeasures,
route planning) is present and non-trivial.

Weaknesses: one monolithic assembly with static service singletons (`s_StateEntity`) rather than
dependency injection, extensive `#if`-like branch proliferation in UI code, no automated tests,
no public command layer, and an economy that is narrative rather than simulated. The decompiled
source also lost some IL-level detail (generic value-type casts render as comments), so a
decompile-based fork would need manual repair in the hot paths.

## 9. Evidence locations

| Artifact | Path |
|---|---|
| Decompiled source (398 files) | `C:\Users\koosh\Agents\scratch\wsii-decompile\decompiled` |
| Type listing | `C:\Users\koosh\Agents\scratch\wsii-decompile\types.txt` |
| Embedded resources | `C:\Users\koosh\Agents\scratch\wsii-decompile\resources.txt` |
| Component inventory | `C:\Users\koosh\Agents\scratch\wsii-decompile\components.txt` |
| Release asset metadata | `C:\Users\koosh\Agents\scratch\skylines-zip-review\releases.json` |
| Upstream clone (README only) | `C:\Users\koosh\CodeProjects\War-Skylines-II` |

Do not commit the decompiled tree anywhere public. It is derived from the author's closed source.
