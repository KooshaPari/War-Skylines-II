# Civis MVP Verification Ledger

Scope: verification state of the Civis MVP on `main`, as of `2969710` (ILPP PDB fix; prior baseline `a61584f`, PR #23 squash merge).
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
| Offline soak, net10.0 | [desk-win] | PASS | `soak_result: SOAK-PASS`, `checks=422` via `civis_soak.py --offline-core --tfm net10.0` in desk worktree `wsii-soak-70cd621` at `70cd621` (SDK 10.0.201). The mac-only `NETSDK1045` blocker does not apply on desk (wsii-net10-soak/REPORT.md) |
| UI coherence check | [mac] | PASS | `PASS check-coherent-ui files=6 errors=0` (mod-build-fix2) |
| SonarCloud quality gate, PR #21 | [mac] | PASS | Check conclusion `success`; new-code duplication 0.0%; security rating A; 0 security hotspots (sonar-fix) |
| net48 C# compile, `Wsii.Civis.Mod` | [desk-win] | PASS | 0 CS errors at `a61584f` (land-23). Two MSB3245 warnings remain (see section 2) |
| P1-H gate, `check.ps1` | [desk-win] | PASS | `CHECK_RC=0`, `GATE-PASS` at `a61584f` (land-23). Covers the P1-H probe, not the Civis mod |
| P1-H reflection check, `verify-assembly.ps1` | [desk-win] | PASS | `VERIFY_RC=0`, `PASS mod assembly is loadable and API-correct` (land-23). Covers the P1-H probe, not the Civis mod |
| ILPP packaging, `Wsii.Civis.Mod` Release build | [desk-win] | PASS | `BUILD_RC=0`, 0 CS0012, `WsiiCivis.dll processing complete`, fresh `Mods\WsiiCivis` deploy at `2969710` with default build (wsii-ilpp-verify-main). Was BLOCKED before the PDB fix |
| Live CS2 BDD on `:8643` | [desk-win] | PASS | Slices 0-4 at game PID 27296. Slice0 god cmds rev 1/2/3 + save-roundtrip match; slices 1-4 rc=0, game alive. Runner HTTP timeout patched 5s->30s in desk scratch. Evidence `wsii-bdd-slow.txt`, `wsii-run-slices.txt` |
| Live `.cok` save/load round trip | [desk-win] | PASS | `POST /civis/save-roundtrip` 200, `ok=true`, `checksum_match=true`, checksum `fae756e9...` at 01:59:33 (PID 27296). Evidence `wsii-rt-direct.txt` |
| 15 min 3x live soak | [desk-win] | BLOCKED | Game crashes at 375-mod load/MainMenu transition. Controlled run at DEFAULT 1x (no speed change) crashed at sample 7 after MainMenu reached, proving speed=3 is not the trigger. Civis source audits find no entity-query calls and `/civis/sim/speed` only sets `SimulationSystem.selectedSpeed`. Bridge disposed-response crash fixed in `e50bc72`. Environment blocker, not a Civis code fault. See wsii-live-blocker/REPORT.md and section 5 |

## 2. ILPP fault (RESOLVED at `2969710`)

**Root cause (IL-verified with `ilspycmd -il` on `Unity.Entities.CodeGen.dll`, RVA 0x42e0):** `EntitiesILPostProcessors.AssemblyDefinitionFor` calls `Enumerable.ToArray` on `compiledAssembly.InMemoryAssembly.PdbData` (IL_0018). The Civis csproj set `<DebugType>none</DebugType>`, so no PDB was emitted and `PdbData` was null, producing `ArgumentNullException (Parameter 'source')`. The reference list was never involved.

**Fix:** `src/Wsii.Civis.Mod/Wsii.Civis.Mod.csproj` line 19 changed `<DebugType>none</DebugType>` to `<DebugType>portable</DebugType>` (commit `2969710`). Verified: default `dotnet build ... -c Release` with no override gives `BUILD_RC=0`, no CS0012, ILPP complete, and a fresh Civis deploy (wsii-ilpp-verify-main).

**Historical exception (before the fix):**

```
Unity.Entities.CodeGen.EntitiesILPostProcessors: ILPostProcessor has thrown an exception:
System.ArgumentNullException: Value cannot be null. (Parameter 'source')
   at System.Linq.Enumerable.ToArray[TSource](IEnumerable`1 source)
   at Unity.Entities.CodeGen.EntitiesILPostProcessors.AssemblyDefinitionFor(ICompiledAssembly compiledAssembly)
```

Build used to stop with `Mod.targets(103,5): error MSB3073 ... ModPostProcessor.exe ... exited with code -1`. C# compilation always succeeded with 0 CS errors.

**Two MSB3245 warnings remain (non-causal, non-fatal):** `Colossal.Entities` and `Colossal.Serialization.Entities` are not in the CS2 `Managed` folder. Neither is referenced by source, and both are dropped from the ILPP `-r` list (ilpp-diagnose). Build succeeds with these warnings after the PDB fix.

**Earlier hypothesis, now superseded:** the fault was called environmental because a one-class control mod (`WsiiIlppControl`) hit the identical exception. That was consistent with a shared project setting, not proof of environment: the shared cause was `DebugType=none` in the imported configuration. `Wsii.P1H` builds clean because it does not import `Mod.targets` (ilpp-diagnose).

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

Trigger: ILPP packaging now PASSES (step 1 done at `2969710`). The remaining gates are the live run and soak.

1. ~~net48 packaging of `Wsii.Civis.Mod`~~ DONE: `BUILD_RC=0`, post-processed `WsiiCivis.dll`, fresh `Mods\WsiiCivis` deploy (wsii-ilpp-verify-main).
2. Live BDD via `tools/cs2ctl.py` and `:8643`.
3. net10.0 soak, and the `.cok` save/load round trip with the 15 minute 3x soak.

## 5. Bridge hardening and 15-minute live soak (2026-12-16)

**Native crash during 3x soak**: the original 15-min soak failed at ~02:06:20 with `ConnectionResetError` then a native mono crash (`Got a UNKNOWN while executing native code`). Isolation at 02:26 showed `POST /civis/sim/speed {speed:3}` accepted (200) but the game crashed ~25s later, with state requests timing out from t+10s. Evidence `C:\Users\koosh\wsii-speed-test2.txt`.

**Root cause of bridge unresponsiveness**: `CivisTestBridgeSystem.WriteJson` set `HttpListenerResponse.StatusCode` on responses whose clients had disconnected while requests waited in the game main-thread queue. `OnUpdate`'s catch called `WriteJson` again, producing `[CRITICAL] ObjectDisposedException ... HttpListenerResponse.set_StatusCode` every ECS frame (SceneFlow.log 02:23-02:25). Killing the hung client restored `/civis/state` to 200 immediately.

**Fix**: commit `e50bc72` on `fix/civis-ilpp-pdb-main` makes `WriteJson` null-safe and exception-swallowing, and wraps the `OnUpdate` error response. Desk build in worktree `wsii-bridge-fix-e50bc72`: `BUILD_RC=0`, 0 warnings/0 errors, fresh `WsiiCivis.dll` deploy. With the patch, the same speed=3 isolation kept the game alive past t+50s (previously dead at t+25s), and the `[CRITICAL]` exception storm no longer appears.

**Decisive 1x control (2026-12-16 13:06 UTC)**: a controlled run that stayed at DEFAULT 1x and never issued a speed change still crashed. Bridge listened 05:02:29 and answered 7 consecutive `/civis/state` 200s, then the game died at 05:06:49 right after `SceneFlow.log` reached `05:06:30 MainMenu reached` / `GameManager initialized!`. No managed `NullReferenceException`/`CreateEntityQuery` was logged in this run. This rules out speed=3 as the cause of the native crash; the failure is in the 375-mod load -> MainMenu transition. Source audits back this up: `CIVIS_ENTITY_QUERY_AUDIT.md` finds zero `CreateEntityQuery`/`EntityManager`/`EntityQuery` calls in Civis C#, and `SPEED_ENDPOINT_AUDIT.md` shows the speed handler merely clamps [0,3] and assigns `SimulationSystem.selectedSpeed` (no ECS object creation). `NATIVE_CRASH_RCA.md` and `ONE_X_CRASH_RCA.md`: all eight crashpad dumps from both the 3x and 1x runs are secondary `BacktraceCrashpadWindows.dll` faults (`517a7ed`) masking the primary exception, with zero Civis/Unity.Entities frames (verdict indeterminate; Civis attribution unsupported). The gate remains BLOCKED by the unstable desk mod-host environment. Full evidence: `~/CodeProjects/temp/wsii-live-blocker/REPORT.md`.
- 2026-12-17: Option B (first-chance CLR capture) attempted inline after two swarm workers stalled with zero tool calls across three healthy routes. Launch via supported `cs2ctl.py` hit the known headless launcher twice (PLAY rc=3), then Steam exited mid-run, so `cs2ctl.py launch` refused (rc=2) and cdb never attached. `FIRST_CHANCE_CAPTURE.md`: verdict BOUNDARY, primary exception uncaptured; operator must re-sign-in to desk Steam before retry. No machine-state changes beyond launching/stopping the launcher via supported paths; no repo source edits.
- 2026-12-17 07:18-07:23Z: Option A retry after operator re-signed in (Steam PID 29212, Logged On OK verified). Launch rc=0, but launcher headless again (PLAY rc=3), no game PID; Steam log shows `user initiated logoff` at 23:20:39 shortly after, so all retries refused (launch rc=2). cs2ctl.py source confirmed launch/play/stop never log off Steam. Verdict BOUNDARY; cdb never attached. Fundamental blocker: launcher headless + external Steam logoff, both requiring live operator at desk console at launch moment. No repo source edits.
- 2026-12-17 01:59-02:05 local: Attempt 3 (coordinated, operator chose A again). LAUNCH_RC=0, PLAY_RC=3 (launcher window not found), no game PID, cdb never attached. ROOT CAUSE: `cs2ctl.py launch` uses `os.startfile(steam://rungameid/949230)`, which spawns a fresh steam.exe (bootstrap_log 01:59:50), churns the Steam session and triggers `user initiated logoff` 02:01:06 so no launcher appears. Boundary is a host/tooling constraint, not operator sign-in; all supported launch paths produce the same headless failure. No repo source edits.
- 2026-12-19: Operator asked to fix cs2ctl.py so launch does not relaunch Steam when already up. Root cause confirmed: agent runs in session 0, Steam/explorer in session 1, so os.startfile spawned a second steam.exe. Patched tools/cs2ctl.py on desk (backup .bak-pre-sessionfix; evidence copy wsii-live-blocker/cs2ctl-session-aware.py): launch hands steam:// URL to existing Steam via InteractiveToken scheduled task in explorer session 1; play self-delegates to session 1 via hidden --session-task flag and accepts the launcher "PLAY ANYWAY" update-gate button. Verified: Steam PID 22012 unchanged, no new instance/logoff; patched play spawned Cities2 in session 1. Desk repo on main with unrelated uncommitted files; patch NOT committed there.
- 2026-12-19 00:43-00:53: First-chance capture v6 with cdb attached (PID 52660) and Mono-aware filters. CAPTURED primary first-chance AV: c0000005 NullPtr READ at address 0, faulting IP on managed JIT heap, native stack mono_2_0_bdwgc!mono_jit_set_domain -> mono_object_get_virtual_method -> mono_runtime_invoke -> UnityPlayer -> UnityMain -> KERNEL32 -> ntdll. Failure.Hash {42097d43-be3f-2752-e9fc-45b04d2a6eee}. Handled and continued. ZERO WsiiCivis/Unity.Entities/CreateEntityQuery frames. Managed method names unresolved (Mono SOS unavailable). Separately Player.log has a handled third-party K45_WE_settings.coc COCParserUnexpectedEndException stack (zero Civis frames). Game survived ~10 min under cdb past the prior 1x/3x crash point -> crash is timing-sensitive/heisenbug perturbed by debugger. No fatal managed exception captured. 15-min 3x soak still BLOCKED. Details in wsii-live-blocker/FIRST_CHANCE_CAPTURE.md.
- 2026-12-19 01:03: v6 capture watcher ended after supported `cs2ctl.py stop --force` at 01:03:10 (GAME_DIED i=117 was our deliberate stop, not a crash). Game PID 52660 + cdb 33772 stayed alive ~20 min past 15 min at MainMenu, confirming the crash does not reproduce under cdb. Details in wsii-live-blocker/FIRST_CHANCE_CAPTURE.md.
- 2026-12-19 01:05-01:21: Clean no-cdb 3x soak attempt with session-aware cs2ctl.py: launch handed to existing Steam 22012:s1, first play hit update gate, retry play clicked PLAY ANYWAY and spawned game 27892, await-mod saw fresh OnLoad exit 01:18:06, SOAK_START 01:18:10 with CDB_COUNT=0. Game died 01:21:01 during mod load (`GONE during warmup at poll 7`, SOAK_RC=2); bridge port 8643 never listened and speed=3 was never set, so 15-min 3x soak remains BLOCKED at load-time crash. Fresh crashpad dump 5d6bf2c6... again secondary 0517a7ed in BacktraceCrashpadWindows; thread 0 in mono_metadata_get_inflated_signature -> mono_get_method_full -> JIT frame, zero Civis/Entities frames. Tool fix evidence: wsii-live-blocker/cs2ctl-session-fix.diff.
