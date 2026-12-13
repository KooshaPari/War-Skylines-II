# Civis MVP Verification Ledger

Scope: verification state of the Civis MVP on `main`, as of `a61584f` (PR #23 squash merge).
Sources: Mac lane reports under `~/CodeProjects/temp/` (`wsii-land-21`, `wsii-sonar-fix`, `wsii-desk-build`, `wsii-land-22-rebuild`, `wsii-mod-build-fix2`, `wsii-land-23-rebuild`, `wsii-ilpp-diagnose`, `wsii-ilpp-control`, `wsii-ilpp-repair-resume`, `wsii-ilpp-cache-rebuild`, `wsii-toolchain-reset`, `wsii-ilpp-canonical-seed`) plus `wsii-combat`, `wsii-reconcile`, `wsii-test-bridge` for the live-run status.

Hosts: `[mac]` is this control surface. `[desk-win]` is native Windows over `ssh desk`.

## Merge history

| PR | Merge SHA | Content |
|---|---|---|
| #21 | `86d59faf42308eed4c2e2cdfd28d262f6a5fd407` | SonarCloud-clean soak tooling (replaces PR #20) |
| #22 | `673c8f0975907fe917673eea4c824bbfd7dbcda1` | `using Wsii.Civis.Core.Naval;` for `WaterNavGrid` |
| #23 | `a61584f7825defa1a4b0020eb64c15a8d2d273b2` | net48 adapter fixes (21 CS errors) |

## 1. Verdict table

| Check | Host | Verdict | Evidence |
|---|---|---|---|
| Core C# headless checks, net9.0 | [mac] | PASS | `PASS Wsii.Civis.Core.Tests checks=422` (sonar-fix, mod-build-fix2) |
| p1r oracle suite | [mac] | PASS | `Ran 107 tests ... OK`, 107/107 (sonar-fix, mod-build-fix2) |
| Docs schema suite | [mac] | PASS | `Ran 8 tests ... OK`, 8/8 (sonar-fix, mod-build-fix2) |
| BDD selftest, all slices | [mac] | PASS | `SELFTEST-PASS`; run-slice0 to run-slice4, health, state, god-file, unreachable-health rc=2, checksum-mismatch rc=3 (sonar-fix; land-21 at `86d59fa`) |
| cs2ctl selftest | [mac] | PASS | `SELFTEST-PASS cs2ctl parsing, launch refusals, and no direct-exe launch path` (mod-build-fix2) |
| Offline soak, net9.0 | [mac] | PASS | `soak_result: SOAK-PASS` for `civis_soak.py --offline-core --tfm net9.0` (sonar-fix) |
| Offline soak, net10.0 | [mac] | NOT_RUN | Installed SDK is 9.0.300 and cannot target net10.0 (`NETSDK1045`) (sonar-fix) |
| UI coherence check | [mac] | PASS | `PASS check-coherent-ui files=6 errors=0` (mod-build-fix2) |
| SonarCloud quality gate, PR #21 | [mac] | PASS | Check conclusion `success`; new-code duplication 0.0%; security rating A; 0 security hotspots (sonar-fix) |
| net48 C# compile, `Wsii.Civis.Mod` | [desk-win] | PASS | 0 CS errors at `a61584f` (land-23). Two MSB3245 warnings remain (see section 2) |
| P1-H gate, `check.ps1` | [desk-win] | PASS | `CHECK_RC=0`, `GATE-PASS` at `a61584f` (land-23). Covers the P1-H probe, not the Civis mod |
| P1-H reflection check, `verify-assembly.ps1` | [desk-win] | PASS | `VERIFY_RC=0`, `PASS mod assembly is loadable and API-correct` (land-23). Covers the P1-H probe, not the Civis mod |
| ILPP packaging, `Wsii.Civis.Mod` Release build | [desk-win] | BLOCKED | `BUILD_RC=1`, MSB3073 from `ModPostProcessor` (section 2). Reproduced in all repair runs |
| verify-mods.ps1 (live evidence gate) | [desk-win] | NOT_RUN | Requires a running game with a loaded city (desk-build) |
| Live CS2 BDD on `:8643` | [mac] | NOT_RUN | No live run. Tier 2 "remain unrun on mac" (combat, reconcile, test-bridge) |
| `.cok` save/load and 15 min 3x soak | [mac] | NOT_RUN | Tier 3 "remain unrun on mac" (combat, reconcile, test-bridge) |

## 2. ILPP fault

**Exception (identical in every build run):**

```
Unity.Entities.CodeGen.EntitiesILPostProcessors: ILPostProcessor has thrown an exception:
System.ArgumentNullException: Value cannot be null. (Parameter 'source')
   at System.Linq.Enumerable.ToArray[TSource](IEnumerable`1 source)
   at Unity.Entities.CodeGen.EntitiesILPostProcessors.AssemblyDefinitionFor(ICompiledAssembly compiledAssembly)
```

Build stops with `Mod.targets(103,5): error MSB3073 ... ModPostProcessor.exe ... exited with code -1`. C# compilation succeeds with 0 CS errors.

**Two MSB3245 warnings:** `Colossal.Entities` and `Colossal.Serialization.Entities` are not in the CS2 `Managed` folder. Neither is referenced by source, and both are dropped from the ILPP `-r` list (ilpp-diagnose). They are not the cause.

**Proof the fault is environmental:** A one-class control mod (`WsiiIlppControl`, one empty static class, no ECS, Jobs or Burst types) imports the same `Mod.props` and `Mod.targets`. It fails with the identical `ArgumentNullException` at `AssemblyDefinitionFor` and `BUILD_RC=1` (ilpp-control). `Wsii.P1H` builds clean but does not import `Mod.targets`, so it is not a valid control (ilpp-diagnose).

**Repair attempts:**

| # | Attempt | Outcome |
|---|---|---|
| 1 | Launch the game through the supported path (`cs2ctl.py launch`), stop with `stop --force` | Cache unchanged: 13,365 files, mtime `2026-09-06 03:11:39`. Build still `BUILD_RC=1` (ilpp-repair-resume) |
| 2 | Delete the live `UnityModsProject` cache | Preflight fail at `Mod.targets(74,5)`: `CSII_UNITYMODPROJECTPATH` points at a missing path. ILPP never ran. Cache restored from backup (13,365 files), then same ILPP exception (ilpp-cache-rebuild) |
| 3 | In-game toolchain reset | No supported path. `cs2ctl.py` has no reset command. UIA exposes no in-game buttons. Not executed (toolchain-reset) |
| 4 | Seed from `UnityModsProjectCanonical` (33 files), point env var at the copy | Different preflight: `Mod.targets(87,5)` `CSII_ENTITIESVERSION` path has no `Library/PackageCache/com.unity.entities@1.3.10`. ILPP never ran. Original fault not proven fixed or broken (canonical-seed) |

## 3. Desk state left behind

- Live cache `...\.cache\Modding\UnityModsProject`: restored, 13,365 files, mtime `2026-09-06 03:11:39.072859900 -0700`.
- Backup `...\.cache\Modding\UnityModsProject.bak-20261211-234305`: kept, 13,365 files, 1.2G.
- Fresh seed `...\.cache\Modding\UnityModsProject.fresh-20261212-170115`: kept, 33 files.
- `CSII_UNITYMODPROJECTPATH` (User): **conflict.** The brief states it was restored to `...\.cache\Modding\UnityModsProject`. The canonical-seed report records it set to the `.fresh-20261212-170115` path, with the revert commands listed but not executed. No Mac report records the revert. Confirm with a desk readback before the next run.
- `CSII_TOOLPATH` unchanged: `...\.cache\Modding`.
- Desk clean checkout `C:\Users\koosh\CodeProjects\wsii-desk-verify-86d59fa` at `a61584f`, clean tree.

## 4. Resume trigger and order

Trigger: a working ILPP control. Either a fresh CS2 modding toolchain install, or a known-good ILPP mod that builds on `[desk-win]`.

1. net48 packaging of `Wsii.Civis.Mod` (`BUILD_RC=0`, post-processed `WsiiCivis.dll`).
2. Live BDD via `tools/cs2ctl.py` and `:8643`.
3. net10.0 soak, and the `.cok` save/load round trip with the 15 minute 3x soak.
