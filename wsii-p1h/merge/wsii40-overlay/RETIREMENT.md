# Pending retirement: WsiiGuard

Status: **EXECUTED 2026-12-02T00:56Z.** `Mods\WsiiGuard` was deleted after the companion proved
four-of-four coverage in game. Evidence is recorded under "Confirming evidence" below.

Update 2026-12-01T14:03Z: the guard now ships **inside the companion assembly** `WsiiP1H.dll` (sha
`421c6b8c`, 21,504 bytes), which hosts both the P1H probe systems and `StructuralGuard`. That makes
`Mods\WsiiGuard` redundant and leaves exactly one mod entry that this project maintains:

- `Mods\WarSkylinesII` - vendor binary 0.1.1.50, untouched, sha `a4c89aac`
- `Mods\WsiiP1H` - the single maintained companion: probe systems plus structural guard

The guard log therefore moves to `Mods\WsiiP1H\guard.log`. Expect several `trigger=` lines before
`patched method count: 4`, because resolution retries when `WarSkylinesII` loads after the companion.

## Why these two folders exist

Both were separate mod entries created while the crash guard and the P1H probe were being proven
in isolation. Since 2026-12-01 both are compiled into the `WarSkylinesII` assembly:

- `WsiiGuard` -> `Wsii.P1H.Guard` (four named prefixes, no finalizer, no transpiler)
- `WsiiP1H` -> `Wsii.P1H.P1HHost`, `CommandLedger`, `PhaseProbeSystem`, `AutoLoadSystem`

The merged build was verified locally: `Build succeeded. 0 Warning(s) 0 Error(s)`,
`WarSkylinesII.dll` 50,821,632 bytes, one `IMod` in the assembly, `Wsii.P1H.commands.txt` embedded,
offline semantics all green with fixture `8 lines / 2 accepted / 1 replayed / 5 rejected`.
Deployed at SHA-256 `550b6b0d9360408c7b443f655ff919ed65f7098a407f976563ec0c19d637cebe`.

## Fingerprints at time of writing

Location: `%LocalLow%\Colossal Order\Cities Skylines II\Mods\`

| Folder | files | bytes | notes |
| --- | --- | --- | --- |
| `WsiiGuard` | 3 | ~14 KB | `WsiiGuard.dll` 14049e6d, `mod.json` 07f84fd5, `guard.log` 35618e80 |
| `WsiiP1H` | 4 | ~24 KB | `WsiiP1H.dll` 421c6b8c (now contains the guard), `mod.json` cf3285fb, `commands.txt` 9deab93b, `p1h.log` |

## Duplicate-registration hazard before the proof load

While the three folders coexist, a launch registers the same systems twice: the merged assembly
hosts `P1HProbeSystem`, `P1HMenuProbeSystem` and `AutoLoadSystem` while the old `WsiiP1H` assembly
registers its own copies, and both `WsiiGuard` and the merged guard patch the same four methods.
Two `AutoLoadSystem` instances racing to load a save would muddy or break the proof load.

Mitigation applied: `autoload.flag` exists only in `Mods\WarSkylinesII`, and the one in
`Mods\WsiiP1H` was removed. The old mods therefore stay loaded but inert on the auto-load path, so
the evidence that appears under `Mods\WarSkylinesII` is attributable to the merged assembly alone.
Duplicate guard patches are harmless because the prefix returns false either way, and
`patched method count: 4` is asserted per log file.

## Confirming evidence (2026-12-02T00:26:52Z)

`Mods\WsiiP1H\guard.log` on a real load:

```
00:26:52.581Z [WsiiGuard] runtime harmony: 0Harmony 2.3.3.0
00:26:52.597Z [WsiiGuard] using Harmony.Patch overload with 5 parameters
00:26:52.951Z [WsiiGuard] patched WarSkylinesII.GroundIntegration.GroundInvasionSystem.OnUpdate
00:26:52.963Z [WsiiGuard] patched WarSkylinesII.GroundIntegration.GroundInvasionSystem.LoadDefenses
00:26:53.005Z [WsiiGuard] patched WarSkylinesII.Stats.WarStatisticsSystem.OnUpdate
00:26:53.015Z [WsiiGuard] patched WarSkylinesII.Stats.WarStatisticsSystem.EnsureHistoryCity
00:26:53.015Z [WsiiGuard] trigger=initial patched now=4 remaining=0 total=4
00:26:53.016Z [WsiiGuard] patched method count: 4
```

`scripts\verify-mods.ps1` then returned **MOD SET VERIFIED**, exit 0: shipped-binary sha, four-of-four
coverage, P1H fixture `accepted=2 replayed=1 rejected=5 lines=8`, no crash markers, and
`GroundInvasionSystem` still present in the vendor binary.

Retirement executed at 00:56Z: `Mods\WsiiGuard` deleted, 3 files, 20,160 bytes. The mod set is now
`.CitiesMenuObserver`, `.CivicSurvival`, `WarSkylinesII`, `WsiiP1H`.

Note for the record: `trigger=initial` with `remaining=0` means the companion loaded **after** the
vendor assembly in this session, so the retry was armed but not required. It remains necessary for
the opposite ordering, which was the observed failure before the fix.

## Precondition that is still outstanding

The merged assembly has **not loaded yet**. Assemblies load at game start, and the running process
still holds the pre-merge code. Retirement requires a load that produces:

- `Mods\WarSkylinesII\guard.log` containing `patched method count: 4`
- `Mods\WarSkylinesII\p1h.log` containing `accepted=2 replayed=1 rejected=5 lines=8`
- no `[CRITICAL]`, `NullReferenceException`, `InvalidProgramException` or `MissedDependenciesError`
  in `Player.log` during that load

Do not delete either folder before that evidence exists, otherwise a broken merge leaves no working
guard and the 0.1.1.50 crash path returns unguarded.

## Verified rollback

`E:\koosh\Agents\scratch\wsii-src-build\archive\WarSkylinesII-0.1.1.47-shipped.dll` hashes to
`a4c89aac1972cabd8ecff1e8a7b2b117816252fe5e0a0e83fb8f7956a5a08252`, identical to the deployed dll
before the merge. Copying it back over `Mods\WarSkylinesII\WarSkylinesII.dll` restores the
pre-merge state exactly. The three Burst companions (`_win_x86_64.dll`, `_linux_x86_64.so`,
`_mac_x86_64.bundle`) are archived beside it.

## Execution once the precondition is met

1. Confirm the three log lines above, in the same load.
2. Record the retirement here with a timestamp and the confirming log excerpt.
3. Delete `Mods\WsiiGuard` and `Mods\WsiiP1H`.
4. Verify `content_load.json` no longer references either id (surgical string removal only, valid
   JSON, entry count asserted; never re-serialise the file).
5. Update `docs/` and the P1-H note so the deployment describes one entry.
