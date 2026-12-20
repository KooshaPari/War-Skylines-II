# T72B normal-map texture ladder, corrected 2026-11-25

## Correction status

The earlier report claimed that `out/t72b/texladder/glbs/` was a completed, savings-bearing
normal-map ladder. That claim was false. The original builder read each shipped GLB and wrote the
same bytes without calling the downsampler. Its savings column subtracted old pre-ladder file
sizes from copied shipped files, so the apparent 19,732,864-byte saving was an accounting error.

This document replaces that report. The genuine corrected ladder is in
`out/t72b/texladder2/glbs/`. Every GLB has a real smaller embedded PNG, a changed SHA-256, valid
Khronos validation, legal tangent-space normal statistics, paired frozen-rig renders, and measured
visual cost. The shipped levels under `out/t72b/` were not overwritten. The failed diagnosis is in
`TEXTURE_LADDER_FAILURE_DIAGNOSIS_2026-11-25.md`.

## Root cause and fix

The failure was in `pipeline/texladder/build_separate_ladder.py`: it read shipped GLB bytes and
wrote them unchanged at lines 71 to 74. No downsample call existed on that path. The size report at
lines 78 to 84 and 92 compared those copied byte counts with stale pre-ladder counts from
`out/t72b/texladder/downsample_normal.json`, producing a plausible but invented saving.

Re-running the original 2048-to-candidate downsample is not enough: the shipped maps are already
the output of that routine at 1024, 512, and 256 pixels, so the same operation is byte-idempotent.
`pipeline/texladder/build_corrected_ladder.py` therefore reads the PNG actually embedded in each
shipped GLB and downsamples it one further exact factor of two using the same unit-vector box
average and renormalisation routine:

- 1024x1024 becomes 512x512 for COL_10000, COL_5000, VOX_10000, VOX_5000 and GLTFPACK_10000.
- 512x512 becomes 256x256 for VOX_2000 and VOX_1000.
- 256x256 becomes 128x128 for VOX_500.

Only the embedded image payload and dependent GLB length/offset fields change. For
GLTFPACK_10000, all `EXT_meshopt_compression` byte offsets at or after the image were shifted and
their payloads were compared byte-for-byte before and after. No geometry, material, camera,
lighting, or acceptance threshold changed.

## Why these map sizes

The original candidate sizes were justified by measured UV coverage in
`out/t72b/texladder/uv_density.json`, `out/t72b/texladder/uv_raster.json`, and
`out/t72b/texladder/ladder_tables.md`. The corrected ladder applies one additional exact factor of
two to those preserved maps, so the new sizes are a stricter texture budget test, not a guess.

## Real size and hash proof

“Before” is the untouched shipped GLB. “After” is the corrected GLB in
`out/t72b/texladder2/glbs/`. Full SHA-256 values are in
`out/t72b/texladder2/build_corrected_ladder.json`; the short hash below is the first eight hex
characters of the new full SHA-256.

| Level | Embedded PNG | PNG bytes before | PNG bytes after | GLB before | GLB after | Saved | Saved % | New SHA-256 prefix |
|---|---:|---:|---:|---:|---:|---:|---:|---|
| COL_10000 | 1024 to 512 | 1,411,254 | 524,982 | 2,401,624 | 1,515,352 | 886,272 | 36.9% | `650578f6` |
| COL_5000 | 1024 to 512 | 1,187,236 | 450,807 | 1,781,444 | 1,045,016 | 736,428 | 41.3% | `06a1ef43` |
| VOX_10000 | 1024 to 512 | 1,164,914 | 442,917 | 2,871,932 | 2,149,936 | 721,996 | 25.1% | `4cc6b759` |
| VOX_5000 | 1024 to 512 | 951,673 | 357,871 | 1,807,428 | 1,213,628 | 593,800 | 32.9% | `502860c6` |
| VOX_2000 | 512 to 256 | 281,407 | 103,485 | 625,956 | 448,036 | 177,920 | 28.4% | `792980c1` |
| VOX_1000 | 512 to 256 | 279,243 | 94,304 | 450,020 | 265,080 | 184,940 | 41.1% | `545cc767` |
| VOX_500 | 256 to 128 | 93,958 | 31,361 | 177,392 | 114,796 | 62,596 | 35.3% | `4e021d2d` |
| GLTFPACK_10000 | 1024 to 512 | 1,164,914 | 442,917 | 1,525,404 | 803,400 | 722,004 | 47.3% | `4d0211c5` |
| **Total** | | | | **11,641,200** | **7,555,244** | **4,085,956** | **35.1%** | |

Every corrected GLB has `differs_from_shipped=true` and its written embedded PNG was re-read and
compared with the newly encoded PNG. The earlier claimed total of 19,732,864 bytes is retracted.

## Khronos validation

`node pipeline/texladder/validate_corrected_ladder.mjs` was run with gltf-validator
`2.0.0-dev.3.10`. The requirement was 0 errors and 0 warnings for each file; no new threshold was
invented. All eight files passed.

| Level | Errors | Warnings | Result |
|---|---:|---:|---|
| COL_10000 | 0 | 0 | PASS |
| COL_5000 | 0 | 0 | PASS |
| GLTFPACK_10000 | 0 | 0 | PASS |
| VOX_1000 | 0 | 0 | PASS |
| VOX_10000 | 0 | 0 | PASS |
| VOX_2000 | 0 | 0 | PASS |
| VOX_500 | 0 | 0 | PASS |
| VOX_5000 | 0 | 0 | PASS |

Reports are in `out/t72b/texladder2/validator_*.json` and the summary is
`out/t72b/texladder2/validator_summary.json`. Informational messages only note an unused
TEXCOORD_0 attribute and, for the packed file, that this validator does not implement
EXT_meshopt_compression. They are not warnings or errors.

## Normal-map legality

`pipeline/texladder/check_corrected_normals.py` examined every embedded corrected map. About 28%
to 54% of each corrected map is exact-black unused background. Including that background would
make mean Z non-positive, so legality is evaluated over texels carrying a baked normal. The result
file is `out/t72b/texladder2/corrected_normal_legality.json`.

| Level | Map | Surface texels | Unit within 2% | Mean surface Z | Mean blue |
|---|---:|---:|---:|---:|---:|
| COL_10000 | 512x512 | 188,099 | 100.0% | +0.6783 | 0.8392 |
| COL_5000 | 512x512 | 159,546 | 100.0% | +0.6483 | 0.8241 |
| VOX_10000 | 512x512 | 154,854 | 100.0% | +0.2558 | 0.6279 |
| VOX_5000 | 512x512 | 120,807 | 100.0% | +0.2271 | 0.6136 |
| VOX_2000 | 256x256 | 30,119 | 100.0% | +0.2331 | 0.6166 |
| VOX_1000 | 256x256 | 34,398 | 100.0% | +0.2986 | 0.6493 |
| VOX_500 | 128x128 | 10,795 | 100.0% | +0.3355 | 0.6678 |
| GLTFPACK_10000 | 512x512 | 154,854 | 100.0% | +0.2558 | 0.6279 |

All eight maps are non-constant, blue dominant, positive mean Z on surface texels, and 100% unit
within 2%. No normal map was re-baked and no albedo map was invented.

## Visual cost with the frozen rig

`pipeline/texladder/render_pairs_corrected_2026_11_25.py` rendered with Blender 5.3.0 using the
unchanged `dlod.setup_rig` and `dlod.frame_camera`, the same lights, 1280x720, 16 samples, and four
views: 34front, side, rear, and barrel. Only the embedded normal-map image changed between each
pair. Render outputs are in `out/t72b/texladder2/renders/` and the run record is
`out/t72b/texladder2/render_pairs_corrected.json`.

Frozen HIGH gate:

- HIGH 34front mean luma: 0.2407, target 0.2407, delta +0.0000.
- HIGH against archived HIGH: IoU 1.000000, SSIM 1.000000, PSNR infinite, RGB mean absolute
  difference 0.000.
- Source: `out/t72b/texladder2/pair_metrics_corrected.json`.

For every changed level, the reference is the same mesh rendered with its preserved 2048 map and
the test is the corrected smaller map. Metrics are imported from
`pipeline/metrics_lod_2026_11_24.py`. Values below are means over the four views.

| Level | Corrected map | IoU | PSNR vs 2048 | SSIM vs 2048 | SSIM delta | Mean abs diff | p99 abs diff | Lit pixels >8/255 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| COL_10000 | 512 | 1.000000 | 33.36 dB | 0.96893 | -0.03107 | 2.67/255 | 26.5 | 8.37% |
| COL_5000 | 512 | 1.000000 | 30.93 dB | 0.95971 | -0.04029 | 3.77/255 | 35.0 | 13.50% |
| VOX_10000 | 512 | 1.000000 | 33.45 dB | 0.96618 | -0.03381 | 2.87/255 | 24.8 | 9.38% |
| VOX_5000 | 512 | 1.000000 | 33.24 dB | 0.96223 | -0.03777 | 2.87/255 | 24.0 | 9.92% |
| VOX_2000 | 256 | 1.000000 | 32.14 dB | 0.95483 | -0.04516 | 3.47/255 | 27.8 | 13.55% |
| VOX_1000 | 256 | 1.000000 | 32.38 dB | 0.94539 | -0.05461 | 3.62/255 | 22.5 | 15.76% |
| VOX_500 | 128 | 1.000000 | 30.71 dB | 0.93467 | -0.06533 | 4.46/255 | 27.5 | 20.22% |

No pass/fail threshold is invented. The table is the measured cost of the real byte saving.
Silhouette IoU remains 1.000000 because a texture swap does not move geometry. The strongest cost
is at VOX_500, which has the highest UV coverage and the smallest corrected map. GLTFPACK_10000 is
the packed form of VOX_10000 and uses the same corrected map and statistics but was not given a
separate paired render because its mesh and texture state match VOX_10000.

## Albedo truth

There is no albedo or diffuse bake for T72B. The only T72B texture work here is tangent-space
normal detail over a constant grey `baseColorFactor`. The two JPEGs in the source asset are
`emissiveTexture` images, not `baseColorTexture`, and are not normal maps. No albedo image was
created to satisfy an older interpretation. Evidence is in `logs/texladder_albedo_truth_rerun.txt`
and the correction recorded in `T72B_REPORT.md`.

## Changelog

- `8015306` preserve vanished worker's untracked texladder evidence and scripts.
- `83ba670` publish the false report that this document supersedes.
- `8fea627` diagnose the byte-identical copy bug and false savings calculation.
- `5edaf76`, `0e61ff6`, `fcf2eb1`, `22720dd`, `8c3122c` build and prove the eight genuinely
  downsampled corrected GLBs.
- `9cdbc4b` validate all eight corrected GLBs at 0 errors and 0 warnings.
- `2bd7c12` verify corrected maps are legal tangent-space normals.
- `5b230c7`, `210113e`, `b7f3851` establish and repair the frozen paired-render script.
- `0ca51c5` add paired metrics using the project's published definitions.
- `3439e19` record corrected renders, metrics, and the passing HIGH gate.
- This commit replaces the texture-ladder report with measured corrected evidence.
