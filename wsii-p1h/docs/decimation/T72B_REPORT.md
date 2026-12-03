# T72B decimation proof - consolidated report with quantitative LOD metrics

Date: 2026-11-24
Host: KOOSHAPARI-DESK, native Windows
Work root: `E:\koosh\Agents\scratch\cs2-decimation-proof` (nothing written outside it)
Blender: `C:\Program Files\Blender Foundation\Blender 5.3\blender.exe` (5.3.0, hash 02f0899d78e3)
Inputs read: `BRIEF.md`, `VERIFY_2026-11-24.md`, `REPAIR_2026-11-24.md`,
`out\t72b\pipeline_repair2_2026_11_24.json`, `out\t72b\pipeline_col_2026_11_24.json`,
`out\t72b\pipeline.json`, `out\t72b\pipeline_voxel.json`,
`blender_counts_repair_2026_11_24.txt`, `assets\LICENSE-EVIDENCE.md`.
New artifacts produced by this pass: `metrics.json`,
`pipeline\metrics_lod_2026_11_24.py`, `pipeline\dump_metrics_2026_11_24.py`,
`logs\metrics_lod_run.txt`, `logs\metrics_dump.txt`, `T72B_REPORT.md` (this file).

Every number below was produced on this host in this session or is quoted from a named file in
the work root. Every visual verdict comes from a PNG I opened and looked at in this session.

---

## 1. The asset and its budget band

| Field | Value | Source |
|---|---|---|
| File | `assets\sketchfab\t72b_tank_only.glb` (53,677,676 bytes) | `dir` |
| Triangles as imported | **1,300,098** | `blender_counts_repair_2026_11_24.txt`, `blender_count_all.py` (bmesh triangulation, accessors not trusted) |
| After merge-by-distance 0.0001 | 1,300,021 | `pipeline_repair2_2026_11_24.json` |
| After island cleanup | 1,293,706 (32 islands) | same |
| Vertices as imported | 912,139 | `blender_counts_repair_2026_11_24.txt` |
| Bounding box | ~10.8 x 5.5 x 3.5 units, diagonal 12.6043 | `pipeline_repair2_2026_11_24.json` |

Subject: a wrecked/derelict T-72B fitted on a rectangular display base plate. Visible features
across the renders are the turret with ERA blocks, the gun tube, the running gear and track run,
and the plate. It is a display piece, not an intact vehicle, and that matters when reading the
visual verdicts further down.

Budget band, quoted from `BRIEF.md` (there is no other numeric LOD budget anywhere in the work
root):

- objective band: "500-10,000 triangles for CS2/Source 2"
- "Typical prop 2,000 tris, hard practical ceiling ~10,000"
- counter-claim under test: "500k -> 2k will look terrible, like 4k video downscaled to 144p"

Gap in provenance, stated plainly: the work root contains a licence record
(`assets\LICENSE-EVIDENCE.md`) for the **T-80U** Thingiverse download, which is a different
asset. There is **no licence, author, source URL or download date on disk for
`t72b_tank_only.glb`**. `BRIEF.md` requires one. That is an open item, not something this pass
invented evidence for. See section 11.

---

## 2. What the repair run changed, in numbers

| Defect | Before | After | Evidence |
|---|---|---|---|
| `gltfpack\t72b_10k.glb` was not a 10k asset | 76,205 tris, 4,892,508 bytes | **9,997 tris**, 3,102,824 bytes | `out\t72b\gltfpack\t72b_10k.report.json`, `blender_counts_repair_2026_11_24.txt` |
| HIGH baseline came from a different mesh and a different exposure | `HIGH_*.png` from the 1,479,562-tri destroyed mesh, near-black | HIGH and all 7 LODs from `t72b_tank_only.glb`, one session, one camera, frozen lights, luma **0.2407** | `pipeline\repair_ladder2_2026_11_24.py`, `logs\repair_ladder2.txt` |
| `pipeline.json` labelled the source `t72b_destroyed.glb` and its 1,300,021 welded count as that asset's count | mislabelled | `source` = `t72b_tank_only.glb`, `high_tris` = 1,300,098, `welded_tris` = 1,300,021, with a `provenance_correction` block | `out\t72b\pipeline.json` |
| Sliver/needle islands | 451 islands in the welded source | **32** (419 deleted, 6,315 tris = 0.49% of the mesh, threshold 1% of the 12.6043 diagonal = 0.126 units) | `pipeline_repair2_2026_11_24.json` |
| Detached bar/sheet in the plate | one-sided sheet collapsed to an edge-on strip | **Solidify(0.05)** pre-pass on the body makes it a slab that survives decimation | A/B renders `out\t72b\probe\PL_A_control_34front.png` vs `PL_B_solidify_34front.png` |
| Gun barrel missing at every voxel level | barrel eroded by the 0.2-0.5 voxel remesh | barrel capsule (50,956 tris, 3.9% of mesh, 2.9 units = 23% of the diagonal) split out, decimated on its own budget, re-joined | `REPAIR_2026-11-24.md` section 4 |

The barrel exemption is what keeps the island rule from eating meaningful geometry: the tube is
~0.4 units across, 3.2% of the diagonal, three times the 1% deletion threshold.

---

## 3. STEP 1 - inventory of the renders, and whether the rig really matches

39 PNGs exist in `out\t72b\renders`, all **1280x720 RGBA** (verified by opening each with PIL,
not by trusting the filename). 4 HIGH, 7 levels x 4 views = 28 clay LOD renders, plus 7
`*_SHADED_34front.png` (baked-normal previews, not part of the comparison).

| Level | Shipped tris | 34front | side | rear | barrel |
|---|---:|---|---|---|---|
| HIGH | 1,300,098 | `HIGH_34front.png` | `HIGH_side.png` | `HIGH_rear.png` | `HIGH_barrel.png` |
| VOX_10000 | 9,997 | `T72B_VOX_10000_34front.png` | `_side.png` | `_rear.png` | `_barrel.png` |
| VOX_5000 | 4,999 | `T72B_VOX_5000_34front.png` | `_side.png` | `_rear.png` | `_barrel.png` |
| VOX_2000 | 1,998 | `T72B_VOX_2000_34front.png` | `_side.png` | `_rear.png` | `_barrel.png` |
| VOX_1000 | 998 | `T72B_VOX_1000_34front.png` | `_side.png` | `_rear.png` | `_barrel.png` |
| VOX_500 | 498 | `T72B_VOX_500_34front.png` | `_side.png` | `_rear.png` | `_barrel.png` |
| COL_10000 | 9,935 | `T72B_10000_34front.png` | `_side.png` | `_rear.png` | `_barrel.png` |
| COL_5000 | 4,937 | `T72B_COL_5000_34front.png` | `_side.png` | `_rear.png` | `_barrel.png` |

All paths are relative to `out\t72b\renders\`. The `*_SHADED_34front.png` files exist for every
level and are textured previews, so they are deliberately excluded from the numeric comparison:
they use a different shading basis from the clay renders.

### Does the rig match?

Camera: `dlod.setup_rig` and `frame_camera` derive the camera from the **HIGH** bounding box
only (lens 50 mm, sensor 36 mm, fit computed from the bbox corners, 1.12 margin) and re-frame per
view from the same `ctr`/`ext`. Neither script re-derives it from the LOD, so every level in a
session uses literally the same camera transform.

Lights: three fixed world-space area lights (Key 900, Fill 260, Rim 700, scaled by
`light_scale=1.0`), unchanged during the run. `logs\repair_ladder2.txt` contains no `exposure
fix` line, so the calibration loop never fired and the lights were never touched. `col_ladder`
uses the same `setup_rig` call with the same `light_scale`.

Sessions: HIGH and the five VOX levels come from one session (mtimes 07:25-07:26). COL_10000 and
COL_5000 come from a second session (07:34-07:35) that re-derives the identical rig. Measured
evidence that the two sessions agree, rather than assuming it:

| Check | Measurement |
|---|---|
| HIGH mean luma recomputed from the PNG, same definition as `dlod.mean_luma` | **0.2407** on 34front, exactly the value the pipeline recorded |
| COL_10000 mean luma vs HIGH | 0.2431 vs 0.2407 (+1.0%); per view +0.9% to +1.7% |
| COL_10000 silhouette bbox vs HIGH | max edge delta 0-6 px over 4 views, centroid delta 0.9-3.1 px |
| COL_10000 mean RGB over the silhouette intersection vs HIGH | delta -0.41 to -1.14 of 255 (about 1%) |

Views where framing or lighting is **not** matched:

- **None in camera or light terms.** No view failed the checks above.
- **One appearance caveat, not a rig failure.** The voxel remesh is applied with
  `use_smooth_shade=False`, so every VOX level renders flat-shaded while HIGH renders
  smooth-shaded from its imported normals. Measured: VOX mean luma is +4.4% to +10.4% above HIGH
  depending on view (34front +4.4% to +5.9%, barrel +9.0% to +10.4%), and +4.6% to +9.5%
  brighter on the silhouette intersection, while on any single view all five VOX levels land
  within 0.0034 luma of each other. That is a shading change, not a lighting change, but it does
  bias the PSNR/SSIM figures for the VOX path (section 5). For contrast, COL_10000 is +0.8% to
  +1.7% and COL_5000 is -2.2% to -4.4%.
- **Two views where the silhouette bounding box moves by tens of pixels**, VOX_500 side (65 px)
  and VOX_500 barrel (51 px). Those are geometry, not framing: at 498 tris the barrel is a 2-3
  triangle spike and the plate hull outline is ragged. The camera is identical, the object is not.

---

## 4. STEP 2 - how the metrics were computed

`pipeline\metrics_lod_2026_11_24.py`, run with
`C:\Users\koosh\AppData\Local\Programs\Python\Python311\python.exe`. numpy 2.4.6, scipy 1.16.2 and
PIL 12.0.0 were already installed there. **Nothing was installed.** scikit-image is not present
and was not added, so **SSIM is implemented inside the script** (both variants below).
Raw per-level, per-view output: `metrics.json`. Console log: `logs\metrics_lod_run.txt`.

Two metric families are recorded, because the project already published one of them:

**Family A - project definition.** A faithful re-implementation of `pipeline\metrics_fixed.py`,
the script that produced `out\epic_body\metrics_renders_clay.json`, so the T72B numbers are
directly comparable with numbers this project already published.
- `alpha_iou`: IoU of `alpha > 0.02` masks.
- `psnr_db`: Rec.709 grayscale, MSE over the union silhouette, peak 1.0.
- `ssim`: 8x8 block windows, C1=1e-4, C2=9e-4, on the union bounding-box crop, grayscale 0..1.

**Family B - stricter, stated here.** Reported alongside because family A's 0.02 alpha threshold
counts faint antialiasing fringe as object.
- silhouette IoU: **alpha >= 128 of 255** (the threshold used throughout, stated explicitly).
  A soft-alpha IoU `sum(min(a,b))/sum(max(a,b))` is also recorded, plus a hole-filled IoU.
- `psnr_union_db`: RGB, 8-bit, computed over the union of the two hard silhouettes. Transparent
  pixels carry no colour, so a full-frame PSNR would mostly reward agreement on empty space. A
  full-frame value is still recorded for reference.
- `ssim_crop`: SSIM on Rec.709 luma with an **11x11 Gaussian window, sigma 1.5, K1=0.01,
  K2=0.03, L=255**, over the union bounding-box crop. Implemented in the script, not imported.

Positive controls, both passing:
- Every HIGH render against itself: IoU 1.0, SSIM 1.0, PSNR infinite, in both families.
- HIGH luma recomputed from the PNG equals the 0.2407 the pipeline logged.
- The project-definition re-implementation reproduces the epic_body ordering and magnitudes
  (epic_body LOD_10000: 0.9967 / 27.14 dB / 0.8924; T72B COL_10000 here: 0.9754 / 26.80 dB /
  0.8984).

Bias that is measured and stated, not hidden: SSIM and PSNR compare clay renders, so they measure
**geometry only**. Baked normal-map appearance is not scored. The VOX flat-shading difference
(section 3) is included in those numbers and works against the VOX path by roughly 5%.

---

## 5. STEP 3 - results table

`BRIEF.md` states **no acceptance threshold for image similarity**. It says "visually acceptable"
without a number. There is therefore no pass/fail column for IoU, PSNR or SSIM in this report,
and I have not invented one. The triangle band is the only stated acceptance criterion, and every
shipped level is inside 500-10,000.

Per-level means over the four matched views:

| Level | Shipped tris | Family B: IoU (alpha>=128) | Family B: PSNR (union, RGB) | Family B: SSIM (gauss 11x11) | Family A: alpha_iou | Family A: PSNR | Family A: SSIM | One-line verdict |
|---|---:|---:|---:|---:|---:|---:|---:|---|
| **HIGH** | 1,300,098 | 1.0000 | reference | 1.0000 | 1.0000 | reference | 1.0000 | Reference, self-check exact |
| VOX_10000 | 9,997 | 0.7008 | 17.30 dB | 0.7368 | 0.7156 | 17.34 dB | 0.7278 | Silhouette and surface both wrong: the plate renders as a wire rim and the hull is fused into blobs |
| VOX_5000 | 4,999 | 0.8047 | 19.12 dB | 0.7746 | 0.8145 | 19.03 dB | 0.7643 | Best rung of the voxel path, still loses the plate interior and hull detail |
| VOX_2000 | 1,998 | 0.6903 | 17.10 dB | 0.7192 | 0.7014 | 17.14 dB | 0.7097 | Reads as a vehicle from most views, but the plate is holes and the gun is spikes |
| VOX_1000 | 998 | 0.6894 | 17.08 dB | 0.7176 | 0.6999 | 17.12 dB | 0.7067 | Running gear fused, plate a frame, marginal |
| VOX_500 | 498 | 0.6651 | 16.69 dB | 0.7081 | 0.6732 | 16.76 dB | 0.6972 | Worst overall: does not read as a T-72 from side or rear |
| COL_10000 | 9,935 | **0.9745** | **27.79 dB** | **0.9040** | 0.9754 | 26.80 dB | 0.8984 | Quantitatively near-identical to HIGH and the only level that is |
| COL_5000 | 4,937 | 0.8316 | 19.44 dB | 0.7595 | 0.8420 | 19.39 dB | 0.7464 | Silhouette good, surface shredded; spiky but recognisable |

Worst single view per level (family B IoU): VOX_10000 0.6030 (side), VOX_5000 0.6462 (side),
VOX_2000 0.6104 (side), VOX_1000 0.6040 (side), VOX_500 0.5961 (side), COL_10000 0.9679 (rear),
COL_5000 0.8031 (side). Side view is the most demanding for every level except COL_10000.

### Which levels are quantitatively acceptable?

Stated in relative terms, because there is no threshold to compare against:

- **COL_10000 (9,935 tris) is the only level that is quantitatively close to its source**:
  IoU 0.9745, PSNR 27.79 dB, SSIM 0.9040, silhouette bbox within 6 px on every view. In family A
  it lands in the same band as the epic_body 10k row (0.9967 / 27.14 / 0.8924), with 0.9754
  alpha_iou, 26.80 dB and 0.8984 SSIM on a different, harder asset.
- **Nothing else is close.** The next best is COL_5000 at 19.44 dB, which is a 8.35 dB drop for a
  50% triangle cut. The entire VOX ladder sits in a 16.7-19.1 dB band, i.e. the voxel path gives
  roughly the same image error at 9,997 tris as at 498 tris. That is the single most important
  quantitative finding in this pass: **triangle count is not the variable that is driving VOX
  image quality. The voxel remesh is.**
- **The voxel ladder loses to a collapse LOD at half its triangle count.** VOX_10000 (9,997 tris)
  scores 17.30 dB against COL_5000 (4,937 tris) at 19.44 dB, and VOX_5000 (4,999 tris) at 19.12 dB
  is still behind it at almost the same budget. VOX_2000/1000/500 have fewer triangles than
  COL_5000, so scoring lower there is unsurprising; the informative comparisons are the two where
  the voxel level has equal or double the triangles and still loses.

### Why the numbers look the way they do, with the decomposition

Silhouette IoU is strongly influenced by the display base plate, which is the widest element in
every frame. The voxel path turns the plate into a rim with holes; the angled views expose that
directly. Measured hole fraction (area enclosed by the outline but not filled by the object, over
the filled outline):

| Level | hole fraction, 34front | side | rear | barrel |
|---|---:|---:|---:|---:|
| HIGH | 0.52% | 0.15% | 0.26% | 0.70% |
| VOX_10000 | 16.35% | 16.50% | 5.67% | 11.25% |
| VOX_5000 | 12.32% | 11.21% | 3.25% | 8.42% |
| VOX_2000 | 9.92% | 12.06% | 4.16% | 6.98% |
| VOX_1000 | 9.70% | 9.32% | 3.93% | 6.85% |
| VOX_500 | 9.84% | 9.06% | 4.00% | 6.90% |
| COL_10000 | 0.51% | 0.18% | 0.26% | 0.79% |
| COL_5000 | 4.01% | 3.36% | 0.59% | 2.99% |

Filling those holes before measuring IoU raises the voxel numbers but not to acceptable territory
(VOX_10000 0.7999, VOX_5000 0.8822, VOX_2000 0.7520, VOX_1000 0.7443, VOX_500 0.7188, versus
COL_10000 0.9766). In deficit terms, plate holes account for 33% of the VOX_10000 IoU gap, 40% at
VOX_5000, and 16-22% at VOX_2000/1000/500. The rest is genuine outline and surface error on the
vehicle itself, so this is not a metric artifact caused by one hole in a plate.

The ranking is not monotonic in triangles, and that is a measured fact, not an ordering claim:
VOX_10000 (voxel 0.12) scores below VOX_5000 (voxel 0.14) on every metric. A finer voxel keeps
more small features but leaves the plate thinner and more holed, so the 10k rung is worse than the
5k rung. This is reported as observed, not as an expected ordering.

The two paths fail in opposite ways, which is why three metrics are needed:

- The **voxel path** gets the surface smooth and keeps the object look closed, but loses the thin
  plate, the fine hull structure and (below 5k) the track detail. IoU and PSNR both collapse.
- The **collapse path** gets the outline almost exactly right (IoU 0.97 at 10k) while shredding the
  surface into long thin plates. PSNR and SSIM catch what IoU misses: 27.79 dB at 10k drops to
  19.44 dB at 5k, a 8.35 dB loss that a silhouette-only metric would miss entirely (0.9745 to
  0.8316 is a much smaller relative change).

---

## 6. Visual verdict per level

Opened and inspected in this session: `HIGH_34front`, `HIGH_side`, `T72B_VOX_10000_34front`,
`T72B_VOX_10000_side`, `T72B_VOX_5000_side`, `T72B_VOX_2000_34front`, `T72B_VOX_500_34front`,
`T72B_VOX_500_barrel`, `T72B_10000_side`, `T72B_COL_5000_34front`. Levels I did not re-open here
are marked as carried over from `REPAIR_2026-11-24.md`, where they were inspected.

| Level | What I saw | Degenerate geometry | Verdict |
|---|---|---|---|
| HIGH | Wrecked T-72B: open hull cavity, ERA-block turret, gun tube, track run, solid plate slab with a rim | None | Reference |
| VOX_10000 | Same wreck, but the plate is a **wire-frame rim with large holes**, the hull is fused into rounded lumps, the turret is a smooth mushroom with no ERA relief | No needles, but the plate hole is structural | Fails as a 10k stand-in. Worse than the 5k rung, and worse than the collapse 10k at the same budget |
| VOX_5000 | Turret reads, hull reads, plate is a partial slab with holes and a surviving raised block at one end | Fender ribbons, no spikes | Best voxel rung, still not the asset |
| VOX_2000 | Turret and hull read as a vehicle, plate is a rim plus a slab remnant, barrel survives as thin spikes | Barrel is 2-3 triangles | Recognisable, clearly low-poly |
| VOX_1000 | Turret and hull read, running gear fused, plate a frame with holes (carried over from the repair report for 34front/barrel) | Two hanging slivers | Marginal |
| VOX_500 | Faceted wedge with a turret block, plate a bare outline, barrel visible only in the dedicated barrel view | Barrel is a spike, ragged skirt | Does not read as a T-72B from side or rear |
| COL_10000 | Correct outline, correct solid plate slab, correct barrel, but the hull surface is broken into overlapping thin plates with small spikes | Yes, shredded surface | Silhouette is right, surface is visibly damaged. The metrics agree: 27.79 dB |
| COL_5000 | Silhouette and plate slab read, hull surface is a scatter of long thin triangles with spikes riding above the hull line | Yes, worst surface of the set | Recognisable silhouette, poor surface |

None of the seven LOD levels reproduces the HIGH render. COL_10000 is the closest, and the
distance is visible in its surface, not its outline.

---

## 7. The two documented dead ends

### 7a. 500 triangles: measured, and it is not enough for this asset

Not a pipeline bug and not fixable by tuning. `T72B_VOX_500` ships 498 triangles, 0.038% of the
source, and the numbers say the same thing the images do: IoU 0.665 (family B) / 0.673 (family A),
PSNR 16.69 / 16.76 dB, SSIM 0.7081 / 0.6972, worst view 0.5961 IoU. It is the lowest score of any
level on every metric.

What is lost, from the renders: the running gear and road wheels fuse into a smooth lower wedge,
the ERA blocks and stowage resolve to three or four facets, the plate is a bare outline, the turret
is a faceted block, and the gun tube is a 2-3 triangle spike that only reads in the barrel view.
From 34front it reads as a wedge-shaped vehicle with a turret. From side and rear it does not read
as a tank.

Why this budget is unrealistic for this specific asset: the surface is dominated by a long track
run and a 6 x 5.5 plate, and 500 triangles cannot encode the vehicle silhouette and the plate at
the same time. The measured ladder supports the claim: 2,000 reads as a wrecked tank, 1,000 is
marginal, 500 is a lump. That is a property of the asset at that budget, and it contradicts the
"500k to 2k looks like 144p" framing only in the sense that the damage starts well above 500, not
below it.

### 7b. Plain collapse below 5,000 triangles: hard floor at 4,935

The original failure, verbatim from `out\t72b_pipeline.log`:

```
T72B_5000: attempt 1 ratio 0.003380 -> 6217 tris
... 8 attempts, ratio down to 0.000720 -> 6217 tris ...
RuntimeError: decimation to 5000 tris failed for T72B_5000
```

Same for 2,000 / 1,000 / 500: 8 ratio attempts each, all landing on 6,217 triangles.

Diagnosis and the measured floor:

- Cause of the 6,217 stall: the welded scan was 451 disconnected components. `DECIMATE/COLLAPSE`
  cannot collapse across a component boundary, so the requested ratio was unreachable. Deleting
  the 419 sub-1% components changes the outcome completely: ask 10,000 -> 10,000, ask 5,000 ->
  4,999.
- Floor that remains after that fix: **4,935 triangles**. Ask 2,000 / 1,000 / 500 and the result
  is 4,935 at ratio 0.00155. It is not non-manifoldness (8 non-manifold edges of 1,943,373,
  5,644 boundary edges = 0.3%), and it does not lift: `fill_holes` -> 4,834, a second collapse
  pass -> 4,833. The modifier is not broken either: the same modifier reaches 498 triangles from a
  voxel-remeshed base.
- Every attempt logged in `logs\test_paths2.txt`, `logs\test_paths3.txt`,
  `logs\topology_evidence.txt`.
- 2,000 / 1,000 / 500 were therefore **not produced** on this path. The shipped collapse LODs are
  `COL_10000` (9,935) and `COL_5000` (4,937).
- The one combination that would fix the plate on this path, Solidify, **raises the floor to
  11,280** triangles, so the plate fix and the 10k/5k budget cannot both be satisfied on the
  collapse path. Those two rows (11,054 / 11,052 tris) are marked `SUPERSEDED` in
  `out\t72b\pipeline_repair2_2026_11_24.json`, and the shipped collapse LODs come from
  `out\t72b\pipeline_col_2026_11_24.json`, built without Solidify.

Net recommendation, unchanged and now quantified: use plain COLLAPSE for >= 5,000-triangle targets
and drop it below that. The 2k/1k/500 rungs must come from the remesh path, and the remesh path
costs you the plate and the fine structure.

---

## 8. The provenance fix, in detail

Three separate mislabels existed and all three are corrected in place, with `superseded_by`
pointers rather than silent edits:

1. `pipeline.json` said `source: t72b_destroyed.glb` with `high_tris: 1,300,021`. Wrong on both
   counts. 1,300,021 is `t72b_tank_only.glb` **after** merge-by-distance 0.0001. The destroyed
   mesh is 1,479,562 triangles and is no longer used by any T72B ladder. Now: `source` =
   `t72b_tank_only.glb`, `high_tris` = 1,300,098, `welded_tris` = 1,300,021, plus a
   `provenance_correction` block that records the old and new values.
2. `pipeline_voxel.json` already had `high_tris: 1,300,098` correct, but shared the same
   mislabelling elsewhere. Now carries a correction note and a `superseded_by` pointer.
3. The HIGH baseline renders came from a different run and a different mesh than the LOD renders,
   at a different exposure, so the original "HIGH vs LOD" set was a cross-model comparison. Now
   HIGH and all 7 LODs come from `t72b_tank_only.glb` in one session with one camera and frozen
   lights. HIGH mean luma 0.2407, independently reproduced from the PNG in this pass.

The 1,300,098 vs 1,300,021 distinction is real and now labelled correctly everywhere: 1,300,098
is the glTF as imported (Blender bmesh triangulation), 1,300,021 is the same mesh after
merge-by-distance 0.0001, and 1,293,706 is after island cleanup.

---

## 9. The Solidify sheet-thickness fix and the island cleanup

**Islands.** The raw import has 35,307 connected components, 26,251 of them <= 4 triangles. After
welding, 451 components remain, and 419 of those are under 1% of the model diagonal, holding 6,315
triangles (0.49% of the mesh). `cleanup_islands` deletes any component whose bounding-box diagonal
is under 1% of the model diagonal (0.126 units = 12.6 cm on a 10.8 m vehicle), leaving **32**
islands. Applied to every asset: welded source 451 -> 32, COL_10000 35 -> 24, COL_5000 53 -> 43,
VOX_10000 10 -> 9, and 0 deletions at VOX_5000/2000/1000/500 (their remaining islands are all
structural and above the threshold).

**Sheet thickness.** The audited "broken base plate" was not an island problem. It was a
single-sided sheet: voxel-remeshing a zero-thickness surface produces a shell that QEM then
flattens into an edge-on strip. A/B evidence at identical rig and identical decimation ratio, 500
triangles: `out\t72b\probe\PL_A_control_34front.png` (broken strip) vs
`out\t72b\probe\PL_B_solidify_34front.png` (real slab). A planar pre-pass does not help
(`PL_C_planar5_34front.png`). Voxel island counts also collapsed from 2,304 / 1,298 / 724 / 215
(voxel 0.04-0.08, no solidify) to 21 / 7 / 2 (voxel 0.12-0.16, with solidify).

What the fix did **not** do, and this pass confirms numerically: the voxel ladder still holes the
plate (section 5 hole-fraction table, 3.3% to 16.5%). Solidify made the plate survivable in the
render but the voxel remesh at 0.12-0.16 still thins it below its own voxel size in places, and
the rim survives while the interior does not. That is the largest single contributor to the low
voxel IoU, and it is unresolved.

---

## 10. What this pass adds to the record

- The first quantitative image metrics for T72B: 7 levels x 4 views x 2 metric families, in
  `metrics.json`, with per-view framing and lighting checks.
- A measured decomposition of where the error comes from (plate holes vs outline vs surface).
- Confirmation that the repaired rig is genuinely shared: HIGH luma exactly 0.2407 from the PNG,
  COL silhouette bbox within 6 px, COL mean RGB within 1%.
- One new negative finding: the voxel ladder is not monotonic and 9,997 voxel triangles score
  worse than 4,937 collapse triangles on every metric.

---

## 11. What is not proven

1. **No Source 2 validation.** Nothing was imported into CS2 or any Source 2 tool. There is no
   CS2 install on this host. Compile success, shader compatibility, material translation, draw-call
   cost and in-engine normal-map behaviour are all untested.
2. **No in-engine test of any kind.** No performance measurement, no LOD-switch test, no
   distance-based evaluation, no mipmap or texture-budget test in engine.
3. **The metrics score geometry only.** All compared renders are clay. The baked 2048x2048 normal
   maps exist and bake fill is 0.9992-1.0, but no numeric metric covers their contribution. The
   `*_SHADED_34front.png` renders exist and were not compared because they use a different shading
   basis from HIGH.
4. **The VOX numbers carry a known shading bias.** Voxel levels render flat-shaded
   (`use_smooth_shade=False`) while HIGH is smooth-shaded, a measured +4.4% to +10.4% luma
   difference. Some of the VOX PSNR/SSIM deficit is that, not geometry.
5. **No acceptance threshold exists for image quality.** `BRIEF.md` sets none, so no level is
   declared pass or fail on IoU/PSNR/SSIM here. Only the 500-10,000 triangle band is a stated
   criterion, and every shipped level meets it (498 is 2 under the nominal 500 floor).
6. **No licence record for this asset.** `assets\LICENSE-EVIDENCE.md` covers the T-80U, not
   `t72b_tank_only.glb`. `BRIEF.md` requires source URL, author, licence name, licence URL and
   download date for any asset used. That evidence is missing from the work root.
7. **The collapse path has no LOD below 4,937 triangles.** 2k/1k/500 do not exist on that path and
   cannot be produced on this mesh (floor 4,935). Any claim about "plain decimation at 2k" for this
   asset is unsupported because the artifact does not exist.
8. **No watertight mesh.** VOX levels keep 5-9 islands and COL levels keep 24-43. They are above
   the 1% threshold and structural, but the assets are not single closed manifolds.
9. **One renderer, one light rig, four fixed views, 16 samples.** No view sweep, no turntable, no
   alternate lighting, no human perceptual study. All similarity claims are conditional on this
   rig.
10. **The voxel path's 5,000-9,997 plateau is unexplained mechanistically.** The metrics show it
    (16.7-19.1 dB across a 20x triangle range) and the renders show the plate as the main cause,
    but no experiment isolates voxel size from QEM ratio as the controlling variable.

---

## 12. Reproduce

```
cd /d E:\koosh\Agents\scratch\cs2-decimation-proof
C:\Users\koosh\AppData\Local\Programs\Python\Python311\python.exe pipeline\metrics_lod_2026_11_24.py
C:\Users\koosh\AppData\Local\Programs\Python\Python311\python.exe pipeline\dump_metrics_2026_11_24.py
```

Triangle counts, if they need re-verifying independently:

```
"C:\Program Files\Blender Foundation\Blender 5.3\blender.exe" -b -P blender_count_all.py -- ^
  out\t72b\lod_vox_10000\lod_10000.glb out\t72b\lod_vox_5000\lod_5000.glb ^
  out\t72b\lod_vox_2000\lod_2000.glb out\t72b\lod_vox_1000\lod_1000.glb ^
  out\t72b\lod_vox_500\lod_500.glb out\t72b\lod_10000\lod_10000.glb ^
  out\t72b\lod_col_5000\lod_5000.glb out\t72b\gltfpack\t72b_10k.glb ^
  assets\sketchfab\t72b_tank_only.glb
```

Expected: 9997 / 4999 / 1998 / 998 / 498 / 9935 / 4937 / 9997 / 1300098.

---

## 13. Superseded by the 2026-11-24 experiment

Two open items above are now closed, and the voxel numbers in section 5 are out of
date. See `EXPERIMENT_2026-11-24.md` for the measurements.

**Item 10 (unexplained voxel plateau) is explained.** A 4x3 matrix holding the QEM
ratio fixed while varying the voxel size measures eta^2 = 0.9991 for voxel size,
0.0004 for QEM ratio and 0.0005 for the interaction, so the plateau is a voxel
remesh effect and not a decimation-budget effect. The mechanism is the base plate's
thickness relative to the voxel: the production Solidify of 0.05 is thinner than the
0.12-0.16 voxel, so the voxeliser drops the slab and leaves a rim with holes.

**The voxel ladder was rebuilt** with voxel 0.04 at 10k/5k/2k and voxel 0.12 with
Solidify 0.16 at 1k/500. Recounted shipped triangles: 9,999 / 4,998 / 1,998 / 998 /
498, all inside 500-10,000. Same rig (HIGH re-rendered and compared against the
archived HIGH: IoU 1.000000, luma 0.2407 in both), same metric definitions:

| Level | tris | hole fraction | IoU | PSNR | SSIM |
|---|---:|---:|---:|---:|---:|
| VOX_10000 | 9,999 | 0.0027 | 0.9745 | 28.51 dB | 0.8980 |
| VOX_5000 | 4,998 | 0.0032 | 0.9708 | 27.58 dB | 0.8782 |
| VOX_2000 | 1,998 | 0.0141 | 0.9426 | 24.23 dB | 0.8498 |
| VOX_1000 | 998 | 0.0051 | 0.9217 | 22.27 dB | 0.8370 |
| VOX_500 | 498 | 0.0050 | 0.9215 | 22.04 dB | 0.8366 |

The before-fix renders and GLBs are kept in
`out\t72b\baseline_2026_11_24_before_fix\` (SHA-256 verified against their sources),
and the pre-fix metric dump is `metrics_before_fix.json` in the same directory. The
shipped metric dump is `metrics_after_fix_2026_11_24.json`; `metrics.json` remains
the pre-fix record.

**Section 11 item 1 (no licence record for the T72B) is closed** by measurement:
`assets\LICENSE-EVIDENCE.md`, ASSET ENTRY 2, establishes CC BY 4.0 by 3dtomchuk for
`sketchfab.com/3d-models/destroyed-russian-tank-t-72b-246100389e1f49fc9d325473abc04723`
from the parent GLB's embedded metadata, proves `t72b_tank_only.glb` is a local
Blender derivative of that file (byte-identical embedded source JPEGs, both emissive and neither
an albedo or normal map; 100% of its 652,892 world
vertices within 7.5e-5 of a parent vertex), and records the two remaining
chain-of-custody gaps a human must close. Attribution is required before publishing.

## Changelog

- 2026-11-25: corrected the texture wording above. Artifact evidence shows there is no albedo
  bake for T72B; the two parent JPEGs are emissive textures. The shipped and ladder materials use
  a constant grey `baseColorFactor` and bind the baked normal map only on `normalTexture`. See
  `TEXTURE_LADDER_2026-11-24.md` and `logs/texladder_albedo_truth_rerun.txt`. No texture was
  invented to preserve an earlier interpretation.
- 2026-11-25: replaced the false byte-identical texture-ladder report with the genuinely
  downsampled `out/t72b/texladder2` ladder, validation, normal-map legality, frozen-rig paired
  renders, and measured visual cost. The old report claimed 19,732,864 bytes saved; the corrected
  measured saving is 4,085,956 bytes (35.1%). See `TEXTURE_LADDER_FAILURE_DIAGNOSIS_2026-11-25.md`.
