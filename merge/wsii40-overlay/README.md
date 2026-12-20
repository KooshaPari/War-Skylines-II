# WSII 0.2.0 single-entry overlay

Purpose: collapse three deployed mod folders (`WarSkylinesII`, `WsiiGuard`, `WsiiP1H`) into one
assembly, so the operator maintains a single entry.

## Why an overlay and not a fork

The WSII upstream source ships as `WSII_DEV_0.1.1.47_20260928.zip` (`Source/WSII40/`). This
directory holds only our deltas, so the upstream tree stays unmodified and re-appliable.

## What is here

- `WsiiMerge/` - sources compiled into the WarSkylinesII assembly:
  - `P1HHost.cs` - the former `WsiiP1H.Mod`, converted from `IMod` to `internal static class
    P1HHost` with `Install(UpdateSystem)` / `Dispose()`. Log folder is now `Mods\WarSkylinesII`.
  - `Guard.cs` - the former standalone `WsiiGuard`, same four targets, prefix only.
  - `CommandLedger.cs`, `PhaseProbeSystem.cs`, `AutoLoadSystem.cs` - unchanged logic, marked
    `partial` because the Unity.Entities source generator emits partial declarations.
  - `fixtures/commands.txt` - embedded as logical name `Wsii.P1H.commands.txt`.
- `Mod.cs` - the patched upstream entry point (full file, for reading).
- `Mod.cs.patch`, `WarSkylinesII.csproj.patch` - reviewable diffs against the pristine zip.

## Deliberate deviations from a plain union

- `Wsii.P1H/StructuralPatches.cs` is **not** merged. It patched 13 type names with a prefix and a
  finalizer, which is the shape that produced `InvalidProgramException` then
  `MissedDependenciesError` on a real load. The narrow four-target guard replaces it.
- Exactly **one** `IMod` remains in the assembly: `WarSkylinesII.Mod`. Two `IMod` types in one
  assembly would make mod discovery ambiguous.
- Guard installs before the P1H host so structural-change skips are in place before any sim system.

## Build recipe (measured green)

```
$env:CsiiToolPath='<toolchain dir containing Mod.props and Mod.targets>'
$env:ManagedPath='C:\Program Files (x86)\Steam\steamapps\common\Cities Skylines II\Cities2_Data\Managed'
dotnet build Source\WSII40\WarSkylinesII.csproj -c Release
```

Do not pass paths with `-p:`; a value containing a drive letter splits at the colon and yields
`MSB1008: Only one project can be specified`.

Result on 2026-12-01: `Build succeeded. 0 Warning(s) 0 Error(s)`, `WarSkylinesII.dll`
50,821,632 bytes, with `Wsii.P1H.P1HHost`, `Wsii.P1H.Guard`, `Wsii.P1H.CommandLedger` and the
embedded `Wsii.P1H.commands.txt` present, and the Unity source generator satisfied.

## Not done here

- The merged assembly is not deployed. `Mods\WsiiGuard` and `Mods\WsiiP1H` still exist and must be
  retired only after the merged build passes one real load, with a tombstone recorded.
- Harmony is referenced from `%UserProfile%\AppData\LocalLow\Colossal Order\Cities Skylines II\
  Mods\.CivicSurvival\0Harmony.dll` (2.1 MB net48). The BepInEx `core\0Harmony.dll` also compiles,
  but `Harmony.UnpatchSelf()` does not exist in the older assembly, so `UnpatchAll(HarmonyId)` is
  used for compatibility with both.
