# Gap matrix: CSII_Prototype_V2 P1 contract versus War Skylines II 0.1.1.50

Basis: `acceptance/ACCEPTANCE_PLAN.md` (AC-01..AC-30) from `CSII_Prototype_V2_FULL_2026-11-21.zip`,
compared against the decompiled `WarSkylinesII.dll` from release `v0.1.1.50`.
Companion document: `CAPABILITY_INVENTORY.md`.

Status legend:

- **Present**: the behaviour the case asks for exists and is persisted.
- **Partial**: a real implementation exists but is narrower, static, or lacks the causal/accounting part.
- **Absent**: no implementation visible in the binary.
- **Unverified**: could not be established from the artifact alone.

Important framing: these statuses describe *WSII as shipped*. Several Absent rows are Absent by
design, because WSII is a combat mod and the V2 contract describes an economy simulation. The point
of the matrix is to separate "we must build this" from "this already exists and only needs wiring".

## Matrix

| Case | Requirement (short) | WSII status | Evidence / what is missing |
|---|---|---|---|
| AC-01 | Content and provenance admission | **Absent** | `DefenseRegistry`/`WeaponRegistry` accept any registered profile. No licence, provenance, or admission gate. |
| AC-02 | Conservation, locations, reservations | **Partial** | `WarDefenseSupplyReservation` plus material inventories exist. No location or lot model, no conservation invariant. |
| AC-03 | Production has real constraints | **Partial** | `WarIndustryState` targets with `LastReason`/`LastDelta`. No recipes, no input consumption ledger, no mass balance. |
| AC-04 | Freight cannot teleport or duplicate | **Absent** | `WarFactoryMaterialInventory.DeliveryRemainingGameHours` is a timer. No vehicles, routes, or cargo entities. |
| AC-05 | Contracts and finance settle actual events | **Absent** | `WarEconomyService.TrySpendMilitaryFunds(em, amount, reason, ...)` discards `reason`. One scalar treasury, no postings. |
| AC-06 | Civilian and defense choices compete | **Absent** | Civilian and military casualties are two counters. No shared budget or priority competition. |
| AC-07 | Strategic threats and readiness are causal | **Present** | Threat spawn router, radar detection, engagement policy, `DefenseRating`. This is WSII's core competence. |
| AC-08 | One actual asset and service owner | **Partial** | `StrategicDamageService` binds real game buildings with categories such as `FireService`. Not general ownership. |
| AC-09 | Lifeline cascades have buffers and unequal effects | **Absent** | No lifeline graph, no service dependency cascade. |
| AC-10 | Repair requires more than money | **Partial** | Per-state integrity, `RepairDelayHours`, `RepairPerHour`. No parts, labor, or crew requirement. |
| AC-11 | Departments, funds and authority matter | **Absent** | No department or authority model. |
| AC-12 | Distribution and political memory persist | **Partial** | Nation-level geopolitics, coalitions, war ledger and news persist. No household distribution politics. |
| AC-13 | Delegates plan within real constraints | **Absent** | No delegation or controller layer, consistent with `READINESS.md` saying controller feasibility is unproved. |
| AC-14 | Complete crisis loop and three doctrines | **Absent** | No connected loop end to end. |
| AC-15 | Interface explains and controls real state | **Partial** | Substantial war UI and telemetry revisions. No cause-tracing from shortage to origin. |
| AC-16 | Per-city persistence in the actual game | **Present** | ~35 `ISerializable` components, plus `WarSavePreferences`. Author states AT persistence is implemented. |
| AC-17 | Saves, migrations and recovery reject impossible states | **Partial** | `SchemaVersion` gates on every component with range clamping. No checksum, no tamper rejection, no impossible-state rejection. |
| AC-18 | Replay and phase order are deterministic | **Unverified** | Systems derive from `SystemBase`/`GameSystemBase` with implicit update order. No replay log, no command IDs. |
| AC-19 | Capabilities, versions and provider absence | **Partial** | `DefenseProfileApiVersion = 1`, `DefenseAmmoAdapterRegistry`, extension reapply on load. No capability negotiation or absence contract. |
| AC-20 | Faults cannot leave half an action | **Unverified** | No transaction boundary visible around purchase or damage paths. Needs runtime probing. |
| AC-21 | Asset intake and native import | **Present** | `.cok` packs with `.cid` sidecars, `BundledPrefabRegistration`, `ExternalStaticPrefabUtility`, model manifests with validation JSON. |
| AC-22 | Visual and GPU performance | **Partial** | `CombatVfxBudget`, `CombatVfxPolicy`, sprite pooling. No published measurement. |
| AC-23 | Simulation CPU, UI and memory performance | **Partial** | `WarPerformanceProbe` exists. No measured 100k-city result. |
| AC-24 | Soak and bounded state | **Partial** | Explicit caps: 12 AT units, projectile and recovery limits, ledger overflow component. No soak evidence. |
| AC-25 | Offline operation and privacy | **Present** | No network calls in the assembly paths inspected. |
| AC-26 | Declarative content is not arbitrary execution | **Absent** | Content is registered as live C# delegates via the extension API. That is code, not declarative data. |
| AC-27 | Disable, re-enable and city preservation | **Unverified** | Needs a real test with saves. |
| AC-28 | Reproducible build, traceability and handoff | **Partial** | Release publishes ZIP hash, `.sha256` asset, and a 274-entry hash manifest. Source and build are not public. |
| AC-29 | Compare recovery, extension and original-host routes fairly | **Absent** | Single implementation, no comparison harness. |
| AC-30 | Keep future intent explicit without fake acceptance | **Present** | `PLAYTEST.txt` and release notes are unusually honest about what is unverified. |

## Reading of the matrix

Score: 5 Present, 12 Partial, 9 Absent, 4 Unverified.

The shape of it: WSII is strong on everything kinetic and strategic (AC-07, AC-21, AC-16, AC-25,
AC-30), weak on everything economic and institutional (AC-01, AC-04, AC-05, AC-06, AC-09, AC-11,
AC-13, AC-14). Nothing in the weak set is a rewrite of the strong set. They are adjacent layers.

That maps cleanly onto the V2 bundle's own division: P1-R (semantics outside the game) is where the
economic layer should be proven first, and P1-H is where it must bind to WSII's existing state
entity, serialization, and service seams.

## Build order implied

1. **P1-R offline** from the V2 bundle. Goods, firms, accounts, recipes, freight, lifelines, delegation. No game code. Proves AC-02..AC-06, AC-09..AC-14 with executable tests.
2. **Contract adapter** mapping P1 command/result schema onto `WarSkylinesExtensionApi` and the state components (`WarState`, `WarEconomyState`, `WarLogisticsState`, `WarIndustryState`, `WarFactoryMaterialInventory`), adding the missing accounting and command-ID layer.
3. **P1-H binding**: freight as real entities, repair requiring parts and labor, one real damaged asset round trip, save/reload parity.
4. **Gates**: AC-17 hardening (checksums, impossible-state rejection), AC-18 determinism, AC-20 atomicity, then AC-22..AC-24 measurements.

## Immediate risks

- **Decompile-only dependency.** Until source is available, every change above is either a companion mod against the extension API, or a repair of decompiled IL. Hot paths in the decompile carry `IL_XXXX` artifacts and generic value-type casts rendered as comments.
- **No command layer.** Adding one is additive and safe, and is precisely what V2's `p1-protocol-v1.schema.json` already defines.
- **No test harness upstream.** Any acceptance evidence we produce lives in our lane, which is fine, but it will never be upstream evidence without source access.
- **Licensing.** Do not ship decompiled code or derived assets. Treat the binary as a black box for API compatibility only.
