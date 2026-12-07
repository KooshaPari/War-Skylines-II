# CS2 Decimation Proof - Shared Brief

## Objective
Prove, with artifacts, that a modern military asset at 500k-1,500k triangles can be reduced to
500-10,000 triangles for CS2/Source 2 with visually acceptable quality, using a real pipeline
(quadric-error decimation + UV rebuild + high-to-low normal/AO/albedo bake + LODs), not blind
reduction.

Counter-claim being disproved: "500k -> 2k will look terrible, like 4k video downscaled to 144p."

## Context
- Mod target: CS2 (Source 2). Typical prop 2,000 tris, hard practical ceiling ~10,000.
- Claimant says public models are 500k-1.5M tris and unusable.
- Requirement: show before/after renders at matched framing/lighting plus numeric metrics.

## Environment (verified 2026-11-21)
- Blender: C:\Program Files\Blender Foundation\Blender 5.3\blender.exe
- Python: C:\Python314\python.exe and C:\Users\koosh\AppData\Local\Programs\Python\Python311\python.exe
- Node: C:\Program Files\nodejs\node.exe
- Git: C:\Program Files\Git\cmd\git.exe
- NOT installed: gltfpack, meshlabserver, trimesh (may pip install into a venv).
- C: free 442.1 GB (below 500 GB policy threshold). ALL work goes on E:.
- E: free 3265 GB.

## Paths
- Root: E:\koosh\Agents\scratch\cs2-decimation-proof\
- assets\        downloaded source asset + license evidence
- pipeline\      scripts
- out\           LOD exports, renders, metrics
- reports\       worker reports
- Each worker writes reports\<worker>.md and a machine-readable reports\<worker>.json.

## Rules
- Any asset must have a verifiable license permitting reuse/modification. Record source URL,
  author, license name, license URL, and download date. Prefer CC0, then CC-BY.
- Never point browser automation at a personal browser profile.
- Verify triangle counts by actually parsing the mesh (Blender or trimesh), not by trusting the
  listing.
- Keep total scratch under 10 GB. Delete failed downloads.
- No publishing/uploading of downloaded assets.
- Report blockers precisely and immediately; do not silently substitute.

## Deliverable contract
Each worker: a markdown report + JSON summary + all referenced files present on disk. State
explicitly what succeeded, what failed, and the exact command/URL/error for anything blocked.
