# 0.2.0 single-entry merge: why it was rolled back

Status: **rolled back on 2026-12-01T13:46Z**. The merged assembly is built and green, but it cannot
replace the deployed mod, because the source we have is older than the binary that ships.

## The decisive measurement

The only WSII source on this host is `WSII_DEV_0.1.1.47_20260928.zip` (two copies, identical
862 MB, one dated 2026-11-20 and one 2026-11-28). Its 1,166 entries contain **zero** files matching
`GroundInvasion` or `GroundIntegration`. A string scan of the assembly we built from it confirms the
same absence:

| Symbol | in built dll |
| --- | --- |
| `GroundIntegration` | absent |
| `GroundInvasionSystem` | absent |
| `LoadDefenses` | absent |
| `WarStatisticsSystem` | present |
| `EnsureHistoryCity` | present |

The deployed `WarSkylinesII.dll` (50,958,336 bytes, sha `a4c89aac`) **does** contain those types:
`Player.log` from the pre-merge session reports `GROUND INVASION READY: 2 heavy + 3 light`.

So replacing the shipped binary with our build drops the ground-invasion layer, which is a
functional regression well beyond the guard question. That binary was restored from
`archive\WarSkylinesII-0.1.1.47-shipped.dll`, verified at the same sha.

## What the live merged load proved before rollback

It was not a wasted load. Two defects that no static check could have found:

1. **Harmony identity mismatch.** The guard had compiled against the 6-parameter
   `Harmony.Patch(MethodBase, prefix, postfix, transpiler, finalizer, ilmanipulator)`, but the
   runtime loaded `0Harmony 2.3.3.0`, which only exposes the 5-parameter overload. Result:
   `MissingMethodException: Method not found` and no patches at all. Measured Harmony builds on this
   host:

   | Build | Version | Patch overloads |
   | --- | --- | --- |
   | `Mods\.CivicSurvival\0Harmony.dll` | 2.3.3.0 | `(original, prefix, postfix, transpiler, finalizer)` |
   | `BepInEx\core\0Harmony.dll` | 2.10.1.0 | the same 5-parameter plus a 6-parameter with `ilmanipulator` |
   | `BepInEx\plugins\AlphaDLSSEnabler\0Harmony.dll` | 2.10.2.0 | not inspected, dependency-blocked |

   Fix: select the lowest-arity valid overload at runtime.

2. **Load-order race.** A guard that lives in a different assembly from its targets ran before
   `WarSkylinesII` was loaded, resolved 2 of 4 methods, and logged `patched method count: 2` while
   appearing healthy. The two it missed are the `GroundInvasion` pair, which is exactly where the
   0.1.1.50 crash starts (`LoadDefenses`).

## Offline verification of the fix that is possible

The overload selection was executed outside the game against the real runtime assembly: loading
`0Harmony 2.3.3.0` from `.CivicSurvival` and invoking `Wsii.P1H.StructuralGuard.ResolvePatchMethod`
via reflection returns the five-parameter overload with `prefix` in position 1:

```
selected overload arity=5
   MethodBase original
   HarmonyMethod prefix
   HarmonyMethod postfix
   HarmonyMethod transpiler
   HarmonyMethod finalizer
```

That is the same overload the earlier build failed to bind, so the `MissingMethodException` cannot
recur. What cannot be checked offline is patch application itself: loading the 50 MB vendor assembly
in a plain PowerShell host hangs before any patch runs, because its Unity/Burst module initialisers
expect the game runtime. Real coverage of `patched method count: 4` therefore requires one in-game
load, and nothing else in this repository should be treated as evidence for it.

## Consequence for the one-entry goal
Merging guard and P1H into WarSkylinesII is **blocked on obtaining the 0.1.1.50 (or later) source**.
Do not repeat this build against the 0.1.1.47 archive and deploy it.

Until that source exists, the correct shape is the one now deployed:

- `WarSkylinesII` stays the vendor binary, untouched, at sha `a4c89aac`.
- `WsiiGuard` carries both fixes above: runtime-selected `Harmony.Patch`, and retry on
  `AppDomain.AssemblyLoad` for `WarSkylinesII`/`Game` until all four targets resolve. Deployed at
  sha `14049e6d`, size 12,800 bytes.
- `WsiiP1H` unchanged, still the P1H probe host.

That is three entries rather than one, deliberately, and it is the shape that actually guards the
crash path on the binary that ships.

## Oversight worth recording

The merged build was confirmed working for P1H (`accepted=2 replayed=1 rejected=5 lines=8`) before
anyone checked that the binary matched the source it was built from. The comparison that caught it
was a string scan for a type the guard could not resolve, not the build status. Check that the source
tree contains every symbol the deployed binary is known to have, before treating a green build as a
valid replacement.
