# T72B decimation evidence (migrated from scratch)

Migrated from volatile scratch `E:\koosh\Agents\scratch\cs2-decimation-proof\` into this repo as
read-only text evidence. Binaries (GLBs, PNGs, FBX, renders) are **not** copied; their absolute
paths and hashes live in the source JSONs and in `t72b-decimation-state.md`-style records. Source
scratch tree is untouched.

## Verdict (one paragraph)

A wrecked T-72B display asset (1,300,098 triangles as imported) was decimated to a full LOD
ladder inside the 500-10,000 triangle band. The shipped GLBs are valid, self-contained glTF 2.0
(0 errors / 0 warnings on Khronos glTF-Validator), load in three.js r187 and glTF-Transform, and
agree on triangle/vertex counts across four independent readers. The only level quantitatively
close to the source is the collapse LOD at ~10k triangles (IoU 0.9745, PSNR 27.79 dB, SSIM 0.9040);
round 2 shows meshoptimizer SE beats it at every rung down to 1k, while voxel wins at 500. Every
shipped level meets the triangle band, but no level has been tested in Source 2 / CS2, no image
acceptance threshold exists in `BRIEF.md`, and the T-72B source is CC BY 4.0 (attribution required)
with two open chain-of-custody gaps. Nothing here proves in-engine correctness.

## A. PROVEN BY MEASUREMENT

Counts and section references.

1. Triangle counts agree across four independent readers (Khronos validator, three.js r187
   GLTFLoader, @gltf-transform/core NodeIO, Blender bmesh) on all eight shipped files.
   `CONSUMER_VALIDATION_2026-11-24.md` §1, §3 Table 2.
   - COL_10000: 9,935 tris / 16,588 verts
   - COL_5000: 4,937 / 10,049
   - VOX_10000: 9,999 / 29,378
   - VOX_5000: 4,998 / 14,713
   - VOX_2000: 1,998 / 5,906
   - VOX_1000: 998 / 2,910
   - VOX_500: 498 / 1,404
   - GLTFPACK_10000: 9,999 / 29,221
2. Source HIGH is 1,300,098 tris as imported (Blender bmesh), 1,300,021 after merge-by-distance
   0.0001, 1,293,706 after island cleanup (451 -> 32 islands, 6,315 tris = 0.49% deleted).
   `T72B_REPORT.md` §1, §2, §9.
3. All eight shipped GLBs validate at 0 errors / 0 warnings (1 info each; 2 infos for gltfpack).
   `CONSUMER_VALIDATION_2026-11-24.md` §2 Table 1.
4. Self-contained packaging: 0 external URIs, one embedded buffer + one embedded 2048x2048 PNG per
   file; well-formed GLB chunks; zero dangling references.
   `CONSUMER_VALIDATION_2026-11-24.md` §4 (packaging table).
5. No NaN/Inf in position/normal/tangent; no repeated-index or zero-area triangles; normals unit to
   1.5e-7; tangents unit to 8.2e-5 (gltfpack: 6.0e-3, expected BYTE quantization).
   `CONSUMER_VALIDATION_2026-11-24.md` §4 Table 3.
6. One zero-length TANGENT in COL_10000 (vertex 8747) and COL_5000 (vertex 2544) diagnosed as a
   UV-degenerate sliver and surgically repaired (12 bytes each, neighbour-average, projected to
   normal plane), re-proven by validator + counters + loaders.
   `CONSUMER_VALIDATION_2026-11-24.md` §5.
7. Bounding boxes match HIGH within +1.77% worst case on one axis; COL_5000 loses 16.3 cm of
   plate height.
   `CONSUMER_VALIDATION_2026-11-24.md` §4 (bbox table).
8. Rig genuinely shared: HIGH mean luma 0.2407 reproduced exactly from the PNG; COL_10000
   silhouette bbox within 6 px; COL mean RGB within ~1%.
   `T72B_REPORT.md` §3 (rig checks).
9. Texture ladder corrected (retracted false 19,732,864-byte claim): 8 GLBs genuinely downsampled
   one further factor of two; total saving 4,085,956 bytes (35.1%).
   `TEXTURE_LADDER_2026-11-24.md` § "Real size and hash proof" (table).
   Per-level GLB bytes saved: COL_10000 886,272; COL_5000 736,428; VOX_10000 721,996; VOX_5000
   593,800; VOX_2000 177,920; VOX_1000 184,940; VOX_500 62,596; GLTFPACK_10000 722,004.
10. Normal maps legal: 100% unit within 2% on surface texels; blue-dominant; positive mean Z.
    `TEXTURE_LADDER_2026-11-24.md` § "Normal-map legality" (table).
11. No albedo bake exists; materials use constant grey baseColorFactor + normal map on
    normalTexture only (parent JPEGs are emissive). Albedo truth recorded.
    `T72B_REPORT.md` changelog; `TEXTURE_LADDER_2026-11-24.md` § "Albedo truth".
12. Round 2: meshoptimizer SE wins at 10k/5k/2k/1k (10k IoU 0.982834 / PSNR 30.76 / SSIM 0.9286
    vs COL_10000 0.974492 / 27.79 / 0.9040); voxel wins at 500 (IoU 0.921529 vs MO_SE_500
    0.875457). Khronos validator 0 errors / 0 warnings on all 45 round-2 GLBs.
    `QUALITY_ROUND2_2026-11-24.md` §Experiment 1, §Metrics.
13. Normal variant AUTO30 best overall (SSIM deltas +0.0003 to +0.0020 over CTL).
    `QUALITY_ROUND2_2026-11-24.md` §Experiment 2.
14. Candidate ladder all five rungs inside 500-10,000 band (9,775 / 4,941 / 1,958 / 967 / 498).
    `CANDIDATE_LADDER_2026-11-24.md` § "Addendum 2026-11-26".
15. Provenance: t72b_tank_only.glb is a local Blender derivative of t72b_destroyed.glb (embedded
    JPEGs byte-identical; 100% of 652,892 vertices within 7.5e-5 of a parent vertex; 179,464 tris
    = 12.13% removed by the 16%-height cut). Licence CC BY 4.0 by 3dtomchuk from embedded
    asset.extras.
    `assets/LICENSE-EVIDENCE.md` ASSET ENTRY 2 §2.2-2.3.

## B. MEASURED BUT UNVALIDATED

1. No Source 2 / CS2 import test: no CS2 install on this host (empty shell dir, no appmanifest_730,
   no resourcecompiler). Material translation, tangent recompute, draw calls, LOD switching,
   texture budget (BC compression), scale/orientation all untested.
   `T72B_REPORT.md` §11.1-11.2; `CONSUMER_VALIDATION_2026-11-24.md` §8.
2. No image acceptance threshold exists in `BRIEF.md` ("visually acceptable" with no number); no
   level declared pass/fail on IoU/PSNR/SSIM. Only the 500-10,000 triangle band is a stated
   criterion.
   `T72B_REPORT.md` §5, §11.5.
3. Metrics score geometry only (clay renders); baked 2048x2048 normal maps (fill 0.9992-1.0) not
   scored numerically; `*_SHADED_34front.png` renders exist but use a different shading basis.
   `T72B_REPORT.md` §11.3.
4. VOX flat-shading bias: voxel levels render flat-shaded (`use_smooth_shade=False`) vs HIGH
   smooth-shaded, measured +4.4% to +10.4% luma, included in VOX PSNR/SSIM.
   `T72B_REPORT.md` §3, §11.4.
5. gltfpack file: Khronos validator checked JSON layer only (UNSUPPORTED_EXTENSION
   EXT_meshopt_compression); buffer contents checked by three.js + glTF-Transform instead.
   `CONSUMER_VALIDATION_2026-11-24.md` §2 note 1.
6. Collapse path has no LOD below 4,937 triangles (floor 4,935); 2k/1k/500 not produced on that
   path and cannot be on this mesh.
   `T72B_REPORT.md` §7b, §11.7.
7. Not single closed manifolds: VOX 5-9 islands, COL 24-43 islands (all above 1% threshold,
   structural).
   `T72B_REPORT.md` §11.8.
8. Single renderer, single light rig, four fixed views, 16 samples; no turntable, no alternate
   lighting, no perceptual study.
   `T72B_REPORT.md` §11.9.
9. Voxel 5k-9,997 plateau: pre-fix unexplained (16.7-19.1 dB across 20x triangle range); post-fix
   experiment attributes it to voxel size (eta^2 = 0.9991) via plate thickness vs voxel size.
   `T72B_REPORT.md` §10, §13; `QUALITY_ROUND2_2026-11-24.md` (not in this evidence set's round-2
   numbers beyond the stated experiment).
10. Candidate ladder's QUALITY_ROUND2_2026-11-24.json records winner selection only, no numeric
    IoU/PSNR/SSIM fields.
    `CANDIDATE_LADDER_2026-11-24.md` § "Quality numbers and recommendations".

## C. LICENCE (does it permit redistributing the decimated asset?)

Answer: **Yes, with conditions.** CC BY 4.0 (Creative Commons Attribution 4.0 International) by
3dtomchuk, for "Destroyed Russian tank T-72b" (Sketchfab). Commercial use, modification and
redistribution permitted; requires (a) attribution to 3dtomchuk and (b) an indication that changes
were made. Meets BRIEF.md's second tier (CC0 preferred, then CC-BY). `BRIEF.md` requires
attribution before publishing.

Attribution string (from `assets/LICENSE-EVIDENCE.md` ASSET ENTRY 2 §2.3):
"Destroyed Russian tank T-72b" by 3dtomchuk, licensed CC BY 4.0
(https://creativecommons.org/licenses/by/4.0/), source
https://sketchfab.com/3d-models/destroyed-russian-tank-t-72b-246100389e1f49fc9d325473abc04723
- modified: base trimmed, mesh decimated to <N> triangles, UVs rebuilt, normal map baked.

Two residual chain-of-custody gaps a human must close before publication
(`assets/LICENSE-EVIDENCE.md` ASSET ENTRY 2 §2.4):
1. How/when `t72b_destroyed.glb` was obtained (no download log; only mtime 2026-11-22T13:01:54Z).
2. No archived copy of the model page / licence metadata on disk; licence currently rests on the
   file's own embedded extras.

Nothing was uploaded or republished; asset stays on local disk. `assets/LICENSE-EVIDENCE.md` line 116.

## Triangle and texture-ladder facts (with section refs)

- Triangle budget band: 500-10,000, typical prop 2,000, hard ceiling ~10,000.
  `BRIEF.md` §Context; `T72B_REPORT.md` §1.
- Counter-claim under test: "500k -> 2k will look terrible, like 4k video downscaled to 144p".
  `BRIEF.md` §Objective.
- Shipped collapse LODs: COL_10000 9,935 tris, COL_5000 4,937 tris; 2k/1k/500 not produced on
  that path (floor 4,935).
  `T72B_REPORT.md` §7b.
- Voxel ladder (pre-fix): 9,997 / 4,999 / 1,998 / 998 / 498; post-fix recounts 9,999 / 4,998 /
  1,998 / 998 / 498.
  `T72B_REPORT.md` §3 (table), §13.
- Texture ladder: embedded PNG downsampled one further factor of two (1024->512, 512->256,
  256->128); normal maps remain legal; paired frozen-rig renders show SSIM delta -0.031 to -0.065
  vs the 2048 map; silhouette IoU 1.000000 (texture swap does not move geometry).
  `TEXTURE_LADDER_2026-11-24.md` §"Real size and hash proof", §"Visual cost with the frozen rig".
- Normal map is 66.8%-97.5% of every shipped file (VOX_500: 3.28 MB texture around 81.6 KB
  geometry).
  `CONSUMER_VALIDATION_2026-11-24.md` §3.2 (packaging table) and §4 (byte breakdown table).
- Duplicate TEXCOORD_0 == TEXCOORD_1 in all eight files (dead, 0.3%-6.2% of file); not fixed.
  `CONSUMER_VALIDATION_2026-11-24.md` §4 (edge cases).

## Reproduce

Drivers (three), per `T72B_REPORT.md` §12 and `CONSUMER_VALIDATION_2026-11-24.md` §9:

1. Blender 5.3.0 (`blender_count_all.py`) for triangle counts.
2. Python 3.11 (`pipeline/metrics_lod_2026_11_24.py`, `pipeline/dump_metrics_2026_11_24.py`)
   for IoU/PSNR/SSIM metrics.
3. Node (`pipeline/consumer_validation/01..08*.mjs`) for Khronos validation, three.js and
   glTF-Transform loading, edge cases, tangent repair.

Binaries and all other artifacts live (read-only, not copied) at:
`E:\koosh\Agents\scratch\cs2-decimation-proof\`
- Shipped GLBs: `out\t72b\*.glb`, `out\t72b\gltfpack\t72b_10k.glb`
- Renders: `out\t72b\renders\` (39 PNGs, 1280x720 RGBA)
- Metrics: `out\t72b\round2\metrics_round2_exp1.json`, `metrics.json`, `metrics_after_fix_2026_11_24.json`
- Consumer validation: `out\t72b\consumer_validation\*`
- Drivers: `blender_count_all.py`, `pipeline/metrics_lod_2026_11_24.py`, `pipeline/consumer_validation/*.mjs`
- Tool binaries: `tools/gltfpack/gltfpack.exe` (gltfpack 1.3), `tools/consumer/node_modules`

SHA-256 for the shipped gltfpack asset reproducibility:
`41848acecf1c11a9751e61419864da91c707660eeaa2a800631f03321dc07d6e` (3,800,924 bytes),
byte-identical to a fresh `gltfpack -i lod_vox_10000/lod_10000.glb -o <tmp> -cc` run.

## Copied files

Markdown (7): `T72B_REPORT.md`, `CONSUMER_VALIDATION_2026-11-24.md`, `QUALITY_ROUND2_2026-11-24.md`,
`TEXTURE_LADDER_2026-11-24.md`, `CANDIDATE_LADDER_2026-11-24.md`, `BRIEF.md`,
`assets/LICENSE-EVIDENCE.md`.

JSON (5): `out/t72b/pipeline.json`, `out/t72b/gltfpack/t72b_10k.report.json`,
`out/t72b/round2/metrics_round2_exp1.json`, `out/t72b/texladder2/build_corrected_ladder.json`,
`out/t72b/csii_fbx/export_textured_manifest.json`.

No `.glb`/`.fbx`/`.png`/`.gltf` or binary >200 KB was copied.
