# T72B candidate ladder, 2026-11-24

## Purpose

This candidate ladder was assembled by copying the measured round-2 winners: meshopt mode SE at 10k, 5k, 2k, and 1k, and voxel at 500. The four meshopt SE candidates are byte-identical to the round-2 rungs they were copied from. `voxel_500.glb` is byte-identical to `out/t72b/lod_vox_500`. Those identities are expected.

## Candidate files

| Level | File | Bytes | SHA-256 | Byte-identical-to-source |
|---:|---|---:|---|---|
| 10k | `out/t72b/candidate/meshopt_se_10000.glb` | 761856 | `3f8aa9b0bb4ed5cc0558416a5539dde3f30fe49429531c6dd0ea2136861e3a72` | yes, expected |
| 5k | `out/t72b/candidate/meshopt_se_5000.glb` | 384852 | `f65a00756b8a5ec363e42902e9d81885d6609fce10291dfd074b72806280f474` | yes, expected |
| 2k | `out/t72b/candidate/meshopt_se_2000.glb` | 152288 | `f89a0acc9f6c2335bc90655b1bdc0f51f8e4c5bbbf99c707a68035ce20dc0f48` | yes, expected |
| 1k | `out/t72b/candidate/meshopt_se_1000.glb` | 75036 | `9cf0db86a1b3568b1aa9defc845dd16a9326a55592facd620556f6ac771bfc52` | yes, expected |
| 500 | `out/t72b/candidate/voxel_500.glb` | 177392 | `79411a290b76c1c734d9bcf5d29e0121178ef97e878617c41a721a76978077ad` | yes, expected |

## Addendum 2026-11-26: measured triangle counts

The original document skipped triangle counts. They are supplied here from an actual mesh
parse, not from file size or the rung label. The band used for the verdict is the one stated
in the 2026-11-26 task instruction: 500-10,000 triangles, with 10,000 as the hard ceiling.
That band is external to the original document; the "no pass/fail is invented" statement in
Scope limits above still applies to the original 2026-11-24 authoring.

Counter: `blender_count_all.py` in the work root, the same bmesh-based verifier that produced
`blender_counts*.txt`. It imports each GLB into an empty Blender scene, evaluates mesh
objects through the dependency graph, and counts faces after `bmesh.ops.triangulate`.

Exact command (run from the work root):

```
"C:\Program Files\Blender Foundation\Blender 5.3\blender.exe" -b --python blender_count_all.py -- out/t72b/candidate/meshopt_se_10000.glb out/t72b/candidate/meshopt_se_5000.glb out/t72b/candidate/meshopt_se_2000.glb out/t72b/candidate/meshopt_se_1000.glb out/t72b/candidate/voxel_500.glb
```

Blender reported `Blender 5.3.0 (hash 02f0899d78e3 built 2026-11-10 01:33:43)` and `DONE`.
Every candidate imported as one mesh object with one unique mesh datablock, so
`tris_drawn` and `unique_tris` agree for all five files. No GLB was modified or re-rendered.

| Level | File | Triangles (bmesh) | BRIEF band 500-10,000 (ceiling 10,000) |
|---:|---|---:|:---:|
| 10k | `out/t72b/candidate/meshopt_se_10000.glb` | 9,775 | PASS |
| 5k | `out/t72b/candidate/meshopt_se_5000.glb` | 4,941 | PASS |
| 2k | `out/t72b/candidate/meshopt_se_2000.glb` | 1,958 | PASS |
| 1k | `out/t72b/candidate/meshopt_se_1000.glb` | 967 | PASS |
| 500 | `out/t72b/candidate/voxel_500.glb` | 498 | PASS |

All five candidates fall inside the band, including the 10k rung, which is 225 triangles
under the 10,000 ceiling, and the 500 rung, which is 2 triangles above the floor.

## Quality numbers and recommendations

The only quality source for this section is `QUALITY_ROUND2_2026-11-24.json`. That file records the winner selection but contains no numeric IoU, PSNR, or SSIM fields. Every metric cell below is therefore `not measured`; no values were copied from any other report or invented. Because those numeric cells are absent, no numeric reason can be drawn from the JSON itself; each recommendation reflects only the winner selection recorded there.

| Level | Meshopt winner IoU / PSNR / SSIM from JSON | Voxel alternative IoU / PSNR / SSIM from JSON | Recommendation | Reason |
|---:|---|---|---|---|
| 10k | not measured / not measured / not measured | not measured / not measured / not measured | Promote candidate | The JSON names meshopt mode SE as the 10k winner. The JSON gives no numeric metric values, so this is a selection-only promotion. |
| 5k | not measured / not measured / not measured | not measured / not measured / not measured | Promote candidate | The JSON names meshopt mode SE as the 5k winner and says `MO_SE_5000 measured better IoU, PSNR and SSIM at 4,941 triangles`. No numeric values are present in the JSON. |
| 2k | not measured / not measured / not measured | not measured / not measured / not measured | Promote candidate | The JSON names meshopt mode SE as the 2k winner. The JSON gives no numeric metric values, so this is a selection-only promotion. |
| 1k | not measured / not measured / not measured | not measured / not measured / not measured | Promote candidate | The JSON names meshopt mode SE as the 1k winner. The JSON gives no numeric metric values, so this is a selection-only promotion. |
| 500 | not measured / not measured / not measured | not measured / not measured / not measured | Promote candidate | The JSON says `voxel wins at 500`. The voxel candidate is selected for this rung; no numeric values are present in the JSON. |

## Scope limits

`BRIEF.md` defines no acceptance threshold, so no pass/fail is invented.

The collapse path at 5k remains broken and visibly torn, so it is excluded. The JSON's note says `COL_5000 visibly tears`; the promoted 5k candidate is the measured meshopt mode SE winner, not the collapse path.
