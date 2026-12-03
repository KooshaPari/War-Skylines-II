# T72B round-2 quality report, 2026-11-24/25

## Question and scope

Round 2 asked two narrow questions:

1. Can gltfpack/meshoptimizer break Blender's measured collapse floor instead of relying on Blender's collapse modifier?
2. Can smooth or transferred normals remove the voxel flat-shading SSIM/luma penalty?

This report does not redefine acceptance. `BRIEF.md` contains no numeric acceptance threshold, so the comparison is reported as measured deltas against the round-1 shipped levels. No shipped level was overwritten. Texture-ladder work under `pipeline/texladder/` and `out/t72b/texladder/` was not touched.

## Rig validity

`pipeline/round2_verify_2026_11_25.py` was re-run with `C:\Users\koosh\AppData\Local\Programs\Python\Python311\python.exe`. All eight HIGH comparisons, four views in each experiment directory, matched both the archived HIGH and pre-fix baseline HIGH at IoU `1.000000`, PSNR `99.00 dB`, and max pixel difference `0`. The 34front HIGH luma was `0.2407`. Regenerated verification outputs hashed to blobs already committed in `b68a459`, so there was no new diff.

`tools/gltfpack/gltfpack.exe` is `gltfpack 1.3`, 2,985,984 bytes, with git object hash `aaec1c70003db60dfcd1ccf039d7e44db236f301`. `tools/` is ignored; the executable was not committed. No global install, npm/npx install, or virtualenv was used. See `reports/round2_toolchain_rig_2026_11_25.md`.

The source was the same cleaned mesh used by the collapse ladder: 1,300,098 source triangles, welded to 1,300,021, then island cleanup from 451 to 32 islands and 6,315 deleted triangles, for 1,293,706 cleaned triangles. The barrel was split out (50,956 source triangles) and simplified with its own budget, then reassembled. Final triangle counts were re-measured after assembly. See `out/t72b/round2/meshopt/exp1_meshopt.json` and `out/t72b/round2/exp1_manifest.json`.

## Metrics and validation

All metric numbers below are four-view means from the same clay rig: hard alpha IoU at alpha >= 128/255, RGB PSNR in dB on the union of hard silhouettes, and SSIM on the union-silhouette crop of Rec.709 luma. Lighting delta is absolute mean luma against HIGH's `0.2407`, not an SSIM value.

The official Khronos `gltf-validator` 2.0.0-dev.3.10 under `tools/consumer/node_modules`, run by `pipeline/round2_validate_2026_11_25.mjs` with Node v26.12.1, validated all 45 round-2 GLBs: 10 meshoptimizer levels, 15 voxel normal variants, and 20 intermediates. Result: `0 errors, 0 warnings, 30 infos, 0 hints`. Evidence: `out/t72b/round2/validator_round2.json` and `logs/round2_validator_resume.txt`.

All four contact sheets were inspected directly: `out/t72b/round2/sheets/exp1_34front.png`, `exp1_barrel.png`, `exp2_34front.png`, and `exp2_barrel.png`. Their wording is reflected in the conclusions below.

## Experiment 1: meshoptimizer versus Blender collapse and voxel

Source: `out/t72b/round2/metrics_round2_exp1.json`. Baselines: `metrics_after_fix_2026_11_24.json`. SA means gltfpack's default simplification; SE means `-se 0.2`.

| Level | Triangles | IoU hard | PSNR dB | SSIM crop |
|---|---:|---:|---:|---:|
| MO_SA_10000 | 9,775 | 0.982832 | 30.76 | 0.9286 |
| MO_SE_10000 | 9,775 | 0.982834 | 30.76 | 0.9286 |
| COL_10000 | 9,935 | 0.974492 | 27.79 | 0.9040 |
| VOX_10000 | 9,999 | 0.974547 | 28.51 | 0.8980 |
| MO_SA_5000 | 4,934 | 0.973878 | 28.21 | 0.9077 |
| MO_SE_5000 | 4,941 | 0.974226 | 28.30 | 0.9081 |
| COL_5000 | 4,937 | 0.831619 | 19.44 | 0.7595 |
| VOX_5000 | 4,998 | 0.970790 | 27.58 | 0.8782 |
| MO_SA_2000 | 1,910 | 0.944837 | 24.54 | 0.8745 |
| MO_SE_2000 | 1,958 | 0.947646 | 24.70 | 0.8771 |
| VOX_2000 | 1,998 | 0.942585 | 24.23 | 0.8498 |
| MO_SA_1000 | 889 | 0.908103 | 22.38 | 0.8506 |
| MO_SE_1000 | 967 | 0.925206 | 22.97 | 0.8588 |
| VOX_1000 | 998 | 0.921691 | 22.27 | 0.8370 |
| MO_SA_500 | 455 | 0.839793 | 20.57 | 0.8270 |
| MO_SE_500 | 483 | 0.875457 | 20.94 | 0.8380 |
| VOX_500 | 498 | 0.921529 | 22.04 | 0.8366 |

**Experiment 1 winner: meshoptimizer/mode SE wins at every rung where there is a comparable shipped level except 500 triangles.** At 10k it beats both COL_10000 and VOX_10000 on all three metrics. At 5k it decisively beats COL_5000, which has already torn badly at 4,937 triangles, and also beats VOX_5000 (IoU 0.974226 vs 0.970790, PSNR 28.30 vs 27.58, SSIM 0.9081 vs 0.8782). At 2k SE narrowly beats VOX_2000 on all three metrics. At 1k SE beats VOX_1000 on all three metrics, though SA at 889 triangles loses on IoU and SSIM. At 500, voxel wins: VOX_500 has IoU 0.921529 / PSNR 22.04 / SSIM 0.8366, versus MO_SE_500 at 0.875457 / 20.94 / 0.8380. So meshoptimizer breaks Blender's 5k collapse floor and continues to be competitive down to 1k, but it does not win the 500-triangle rung.

Visually, the 10k and 5k meshoptimizer renders stay closest to HIGH in the front and barrel sheets; COL_5000 visibly tears at the turret and hull. MO_SE_2000 is closer to HIGH than VOX_2000, while at 1000 and 500 all methods lose substantial silhouette detail and the voxel variants remain more coherent on the base.

## Experiment 2: normal variants on unchanged voxel geometry

Source: `out/t72b/round2/metrics_round2_exp2.json`. Geometry and triangle counts are unchanged within each rung. CTL is the shipped custom split normal; AUTO30 clears custom normals, welds at 0.0001, makes all faces smooth, and marks edges sharper than 30 degrees; AUTO180 clears and smooths everything; XFER clears custom normals and transfers HIGH's smooth loop normals.

| Level | Triangles | IoU hard | PSNR dB | SSIM crop | Mean luma delta |
|---|---:|---:|---:|---:|---:|
| VOX_10000_CTL | 9,999 | 0.974547 | 28.51 | 0.8980 | +0.0085 |
| VOX_10000_AUTO30 | 9,999 | 0.974547 | 28.47 | 0.8980 | +0.0081 |
| VOX_10000_AUTO180 | 9,999 | 0.974547 | 27.36 | 0.8946 | +0.0032 |
| VOX_10000_XFER | 9,998 | 0.974547 | 27.61 | 0.8885 | -0.0024 |
| VOX_5000_CTL | 4,998 | 0.970790 | 27.74 | 0.8920 | +0.0090 |
| VOX_5000_AUTO30 | 4,998 | 0.970790 | 27.74 | 0.8923 | +0.0093 |
| VOX_5000_AUTO180 | 4,998 | 0.970790 | 26.36 | 0.8844 | +0.0006 |
| VOX_5000_XFER | 4,998 | 0.970790 | 25.82 | 0.8743 | -0.0094 |
| VOX_2000_CTL | 1,998 | 0.942585 | 24.30 | 0.8618 | +0.0089 |
| VOX_2000_AUTO30 | 1,998 | 0.942583 | 24.45 | 0.8638 | +0.0100 |
| VOX_2000_AUTO180 | 1,998 | 0.942583 | 23.28 | 0.8524 | -0.0060 |
| VOX_2000_XFER | 1,998 | 0.942583 | 22.48 | 0.8347 | -0.0220 |
| VOX_1000_CTL | 998 | 0.921691 | 22.27 | 0.8370 | +0.0188 |
| VOX_1000_AUTO30 | 998 | 0.921691 | 22.34 | 0.8388 | +0.0199 |
| VOX_1000_AUTO180 | 998 | 0.921691 | 22.15 | 0.8389 | +0.0109 |
| VOX_1000_XFER | 998 | 0.921691 | 22.28 | 0.8326 | +0.0060 |
| VOX_500_CTL | 498 | 0.921529 | 22.04 | 0.8366 | +0.0199 |
| VOX_500_AUTO30 | 498 | 0.921529 | 22.11 | 0.8386 | +0.0213 |
| VOX_500_AUTO180 | 498 | 0.921529 | 21.73 | 0.8339 | +0.0071 |
| VOX_500_XFER | 498 | 0.921529 | 21.99 | 0.8287 | -0.0008 |

**Experiment 2 winner: AUTO30 is the best normal variant overall.** It is essentially tied with CTL at 10k SSIM (0.8980 vs 0.8980), improves by 0.0003 at 5k, 0.0020 at 2k, 0.0018 at 1k, and 0.0020 at 500. AUTO180 helps only at 1k (+0.0019 over CTL) and loses at 10k, 5k, 2k, and 500. XFER never wins on SSIM, and is worst at 10k, 5k, and 2k. Luma deltas stay small in absolute units and do not erase the voxel look; they are not an SSIM gap.

Visual inspection confirms the geometry and voxel silhouette are unchanged across the four variants at each rung. AUTO30 is slightly softer than AUTO180 and XFER, but it does not make the model non-voxel. The flat-shading character comes from the low-resolution voxel silhouette and face distribution, not merely from the choice of custom normal.

## What remains impossible

- Blender collapse cannot produce a clean 5k level here: COL_5000 measured 0.831619 IoU, 19.44 dB, and 0.7595 SSIM and visibly tears. Meshoptimizer can produce a usable 4,934-tri level but only as a different pipeline, not by tuning collapse further.
- Normal edits cannot remove the voxel appearance. AUTO30 closes only small SSIM gaps and changes luma by roughly -0.0220 to +0.0213 absolute units across all variants; XFER and full smoothing can make the shading worse. The shape must change to change the look.
- At the 500-triangle floor, voxel still wins overall on IoU and PSNR. The best meshoptimizer SE level has a slightly higher SSIM crop (0.8380 vs 0.8366) but a much lower IoU (0.8755 vs 0.9215), so it is not an overall replacement.

## Evidence index

- `BRIEF.md`
- `pipeline/round2_verify_2026_11_25.py`, `logs/round2_verify.txt`, `out/t72b/round2/verify_round2.json`
- `pipeline/round2_exp1_meshopt_2026_11_25.py`, `logs/round2_exp1.txt`, `out/t72b/round2/meshopt/exp1_meshopt.json`, `out/t72b/round2/exp1_manifest.json`, `out/t72b/round2/metrics_round2_exp1.json`
- `pipeline/round2_exp2_normals_2026_11_25.py`, `logs/round2_exp2.txt`, `out/t72b/round2/normals/exp2_normals.json`, `out/t72b/round2/metrics_round2_exp2.json`
- `pipeline/round2_validate_2026_11_25.mjs`, `logs/round2_validator_resume.txt`, `out/t72b/round2/validator_round2.json`
- `out/t72b/round2/sheets/exp1_34front.png`, `exp1_barrel.png`, `exp2_34front.png`, `exp2_barrel.png`
- `metrics_after_fix_2026_11_24.json`
- `reports/round2_resume_checkpoint_2026_11_25.md`, `reports/round2_toolchain_rig_2026_11_25.md`

## Progress checkpoints

- `c3ebe8e` adoption and HIGH control re-check
- `0ddd42b` normal-variant delta probe re-run
- `332a775` local gltfpack and frozen-rig evidence
- `bb96932` Khronos revalidation at 0 errors / 0 warnings
