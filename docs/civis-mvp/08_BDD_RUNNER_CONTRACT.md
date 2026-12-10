# 08 — BDD Runner HTTP Contract (WBS 1.2, Python half)

`tools/civis_bdd_runner.py` is the stdlib-only Tier 2 driver for
`docs/civis-mvp/05_BDD_ACCEPTANCE.feature`. It never launches the game; use
`tools/cs2ctl.py` for that. It calls `CivisTestBridgeSystem` at
`http://127.0.0.1:8643` and writes one JSON report to stdout.

## CLI

```
python3 tools/civis_bdd_runner.py --dry-run          # parse + plan, no network
python3 tools/civis_bdd_runner.py --tag slice-1      # tag filter, repeatable
python3 tools/civis_bdd_runner.py --base-url http://127.0.0.1:8643
```

Exit codes: `0` pass or dry-run, `1` failed assertion or HTTP error,
`2` bridge UNREACHABLE, `3` parse/plan error.

## Endpoints used

| Method | Path | Runner expectation |
|---|---|---|
| `GET` | `/civis/health` | JSON with `mod_version` (bridge handshake) |
| `GET` | `/civis/state` | canonical snapshot: `polities`, `diplomatic_relations`, `treaties`, `unit_groups`, `convoys`, `ledger_invariant_ok`, `state_checksum` |
| `POST` | `/civis/god` | `civitas.p1.command` v1 envelope; JSON with `status` = `Accepted` or `Replayed` (`Rejected:<reason>` fails) |
| `POST` | `/civis/command` | same envelope and status contract for player/diplomacy/unit commands |
| `POST` | `/civis/sim/speed` | JSON `{"speed": 0..3, "ticks": N}`; response `ok` truthy |
| `POST` | `/civis/save-roundtrip` | JSON response `checksum_match` truthy |

## Assertion fields

Relation steps read `source_polity_id`, `target_polity_id`, `state`, `standing`,
and `casus_belli` from `diplomatic_relations` in the response body of the
command step that caused the transition (or from `/civis/state` for observation
steps). Event-emptiness steps expect `combat_damage_events`, `wave_timer_events`
and `unhandled_exceptions` arrays in `/civis/state`. Soak steps expect
`soak_bounded: true`; no-match-end steps expect `match_end_screen: false`.

`tools/selftest-civis-bdd.py` starts a stub `http.server` on a random port and
proves dry-run, tag filtering, JSON report, PASS, FAIL and UNREACHABLE behavior
without the game or a real bridge.
