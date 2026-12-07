# Consumer validation of the shipped T72B GLBs

Date of run: 2026-11-25 (filename follows the 2026-11-24 request label).
Host: KOOSHAPARI-DESK, native Windows. Work root: `E:\koosh\Agents\scratch\cs2-decimation-proof`.
Scope: the eight GLBs under `out/t72b` that git tracks. Raw sources under `assets/sketchfab`,
the pre-fix `baseline_2026_11_24_before_fix/` copies and the 15-file `matrix/` diagnostic sweep
are excluded. `out/epic_body` and `out/t80u` are also out of scope for this pass.

## 0. What this pass is for

Every previous check of these assets used our own triangle counter (`blender_count_all.py`), our
own renderer (Blender + the project's own camera rig) and our own metric code
(`metrics_lod_2026_11_24.py`). That is a custom harness: it can only prove the files are readable
by the tools that produced them.

This pass asks a different question, with tools that are not ours:

- **Khronos glTF-Validator 2.0.0-dev.3.10** for spec conformance,
- **three.js r187 `GLTFLoader`** for a real engine-grade loader,
- **@gltf-transform/core 4.5.1** (`NodeIO` + `ALL_EXTENSIONS` + a meshopt decoder) for a second,
  independent engine-pipeline parser that also decompresses `EXT_meshopt_compression`.

Nothing was installed globally. The three packages were installed into
`tools/consumer/node_modules` (gitignored) with
`npm install --no-audit --no-fund gltf-validator three @gltf-transform/core @gltf-transform/extensions`,
and the scripts resolve them by absolute path. `npm view gltf-validator version` was reachable
beforehand; no other network access was needed.

## 1. Verdict

| Question | Answer |
|---|---|
| Does every shipped GLB validate? | **Yes, now**: 0 errors, 0 warnings on all eight. Before this pass, two files had a hard error. |
| Does every shipped GLB load in a real loader? | **Yes**: three.js and glTF-Transform both parse all eight, and every triangle/vertex count agrees with the independent Blender count on the same bytes. |
| Are they self-contained? | **Yes**: 0 external URIs, 0 dependencies, one embedded buffer and one embedded 2048x2048 PNG per file. |
| Worst defect found | **A zero-length `TANGENT` vector in COL_10000 and COL_5000** (one vertex each), which the Khronos validator rejects with `ACCESSOR_VECTOR3_NON_UNIT`. Repaired surgically and re-proved; see section 5. |
| Second-worst finding | **The normal map is 66.8%-97.5% of every shipped file.** VOX_500 is 3.28 MB of texture around 81.6 KB of geometry, at 498 triangles. LOD texture budgets were never cut with the LODs. |
| Still unproven | **Source 2 import.** No CS2/Source 2 authoring toolchain exists on this host; section 8 states exactly what was checked. |

## 2. STEP 1 - official Khronos glTF-Validator

Run:

```
node pipeline\consumer_validation\01_validator.mjs
```

`validateBytes()` is called on the raw file bytes with `maxIssues: 100000`, so no issue list is
truncated. Full unedited reports are in `out/t72b/consumer_validation/validator_<level>.json`,
summarised in `validator_summary.json`.

### Table 1 - Khronos glTF-Validator, per shipped file

| Level | File bytes | Errors | Warnings | Infos | Hints |
|---|---:|---:|---:|---:|---:|
| COL_10000 | 5,118,292 | 0 | 0 | 1 | 0 |
| COL_5000 | 4,097,128 | 0 | 0 | 1 | 0 |
| VOX_10000 | 5,147,448 | 0 | 0 | 1 | 0 |
| VOX_5000 | 3,763,976 | 0 | 0 | 1 | 0 |
| VOX_2000 | 2,897,656 | 0 | 0 | 1 | 0 |
| VOX_1000 | 3,188,724 | 0 | 0 | 1 | 0 |
| VOX_500 | 3,359,916 | 0 | 0 | 1 | 0 |
| GLTFPACK_10000 | 3,800,924 | 0 | 0 | 2 | 0 |

Validator: gltf-validator 2.0.0-dev.3.10; Node v26.12.1. Run 2026-11-25T11:47:18.375Z.

Validator messages, verbatim, after the tangent repair:

| Level | Severity | Code | Pointer | Message |
|---|---|---|---|---|
| COL_10000 | info | `UNUSED_OBJECT` | `/meshes/0/primitives/0/attributes/TEXCOORD_0` | This object may be unused. |
| COL_5000 | info | `UNUSED_OBJECT` | `/meshes/0/primitives/0/attributes/TEXCOORD_0` | This object may be unused. |
| VOX_10000 | info | `UNUSED_OBJECT` | `/meshes/0/primitives/0/attributes/TEXCOORD_0` | This object may be unused. |
| VOX_5000 | info | `UNUSED_OBJECT` | `/meshes/0/primitives/0/attributes/TEXCOORD_0` | This object may be unused. |
| VOX_2000 | info | `UNUSED_OBJECT` | `/meshes/0/primitives/0/attributes/TEXCOORD_0` | This object may be unused. |
| VOX_1000 | info | `UNUSED_OBJECT` | `/meshes/0/primitives/0/attributes/TEXCOORD_0` | This object may be unused. |
| VOX_500 | info | `UNUSED_OBJECT` | `/meshes/0/primitives/0/attributes/TEXCOORD_0` | This object may be unused. |
| GLTFPACK_10000 | info | `UNSUPPORTED_EXTENSION` | `/extensionsUsed/1` | Cannot validate an extension as it is not supported by the validator: 'EXT_meshopt_compression'. |
| GLTFPACK_10000 | info | `UNUSED_OBJECT` | `/meshes/0/primitives/0/attributes/TEXCOORD_0` | This object may be unused. |

Validator messages, verbatim, before the tangent repair. These were produced against the pre-fix
bytes recovered with `git show HEAD:<path>` so the evidence is reproducible rather than a
transcript; reports are in `out/t72b/consumer_validation/prefix/`:

| Level | Severity | Code | Pointer | Message |
|---|---|---|---|---|
| COL_10000 | info | `UNUSED_OBJECT` | `/meshes/0/primitives/0/attributes/TEXCOORD_0` | This object may be unused. |
| COL_10000 | error | `ACCESSOR_VECTOR3_NON_UNIT` | `/meshes/0/primitives/0/attributes/TANGENT` | Vector3 at accessor indices 34988..34990 is not of unit length: 0. |
| COL_5000 | info | `UNUSED_OBJECT` | `/meshes/0/primitives/0/attributes/TEXCOORD_0` | This object may be unused. |
| COL_5000 | error | `ACCESSOR_VECTOR3_NON_UNIT` | `/meshes/0/primitives/0/attributes/TANGENT` | Vector3 at accessor indices 10176..10178 is not of unit length: 0. |

Two notes on reading this table:

1. **`UNSUPPORTED_EXTENSION` is a real limit of the pass.** The validator cannot inspect the
   meshopt-compressed payload of `gltfpack/t72b_10k.glb`, so for that one file the validator
   checked the JSON layer only. The buffer contents were checked by two independent decoders
   instead (three.js `MeshoptDecoder` and glTF-Transform), and both agree with Blender.
2. **`UNUSED_OBJECT` on TEXCOORD_0 is accurate, not cosmetic.** Every material binds its only
   texture to UV set 1 (`texCoord: 1`), so `TEXCOORD_0` is genuinely dead, and it is
   byte-identical to `TEXCOORD_1` (verified per file, section 4). It is ~0.3%-6.2% of each file.

## 3. STEP 2 - real loader smoke tests

### 3.1 three.js `GLTFLoader` (r187)

Run: `node pipeline\consumer_validation\02_three_loader.mjs`. Each GLB is parsed from an
`ArrayBuffer` through `GLTFLoader.parse()` with `setMeshoptDecoder(MeshoptDecoder)`.

Two browser globals are stubbed, and this is the only synthetic part of the test:
`globalThis.self = globalThis`, and `createImageBitmap` reads the PNG IHDR for width/height
instead of decoding pixels. That proves the loader reached the point of handing a decoded image
to a texture, it does not prove the PNG pixel data is right. The stubs are recorded in
`three_loader.json` under `stubs`.

Every file parses. No file needed a workaround beyond the meshopt decoder that
`EXT_meshopt_compression` requires.

### 3.2 glTF-Transform (`NodeIO`)

Run: `node pipeline\consumer_validation\03_gltf_transform.mjs`. All eight read successfully,
including the meshopt file, whose accessors glTF-Transform decompresses itself.

### Table 2 - real loader results

| Level | three.js parses | three tris | GLTFLoader meshes/prims | three bbox diag | glTF-Transform parses | GT tris | GT verts | Blender tris (shipped bytes) | Blender verts | Previous committed Blender tris |
|---|---|---:|---|---:|---|---:|---:|---:|---:|---:|
| COL_10000 | yes | 9935 | 1/1 | 12.6083 | yes | 9935 | 16588 | 9935 | 16588 | same |
| COL_5000 | yes | 4937 | 1/1 | 12.5819 | yes | 4937 | 10049 | 4937 | 10049 | same |
| VOX_10000 | yes | 9999 | 1/1 | 12.6762 | yes | 9999 | 29378 | 9999 | 29378 | 9997 / 29391 (stale) |
| VOX_5000 | yes | 4998 | 1/1 | 12.6436 | yes | 4998 | 14713 | 4998 | 14713 | 4999 / 14720 (stale) |
| VOX_2000 | yes | 1998 | 1/1 | 12.6352 | yes | 1998 | 5906 | 1998 | 5906 | 1998 / 5910 (stale) |
| VOX_1000 | yes | 998 | 1/1 | 12.7580 | yes | 998 | 2910 | 998 | 2910 | 998 / 2906 (stale) |
| VOX_500 | yes | 498 | 1/1 | 12.7181 | yes | 498 | 1404 | 498 | 1404 | 498 / 1416 (stale) |
| GLTFPACK_10000 | yes | 9999 | 1/1 | 12.6761 | yes | 9999 | 29221 | 9999 | 29221 | 9997 / 29191 (stale) |

The `Previous committed Blender tris` column is the number in
`blender_counts_repair_2026_11_24.txt`. **That file was written at 07:38 on 2026-11-24, but the
voxel GLBs were re-exported at 08:57-09:08 and the gltfpack file at 09:05.** Its numbers therefore
describe superseded files, which is why five rows disagree with all four current measurements. The
counter was re-run on the shipped bytes for this pass:
`logs/blender_counts_consumer_2026_11_24.txt`. Four independent readings - Khronos validator,
three.js, glTF-Transform and Blender - now agree exactly on triangles and vertices for all eight
files, so there is no count dispute left, only a stale log (section 7).

three.js GLTFLoader extension requirements (timings are measured separately in
09_parse_timing.mjs, because per-file first-parse time is not stable across runs):

| Level | extensionsUsed | extensionsRequired | meshopt decoder needed |
|---|---|---|---|
| COL_10000 | none | none | no |
| COL_5000 | none | none | no |
| VOX_10000 | none | none | no |
| VOX_5000 | none | none | no |
| VOX_2000 | none | none | no |
| VOX_1000 | none | none | no |
| VOX_500 | none | none | no |
| GLTFPACK_10000 | KHR_mesh_quantization, EXT_meshopt_compression, KHR_texture_transform | KHR_mesh_quantization, EXT_meshopt_compression | yes |

The seven Blender-exported files declare no extensions at all, so they are loadable by any glTF
2.0 consumer. The gltfpack file does not: it *requires* two extensions, so a consumer without
`EXT_meshopt_compression` fails on it. That was confirmed rather than assumed - the diagnostic
script crashed with `THREE.GLTFLoader: setMeshoptDecoder must be called before loading compressed
files` until the decoder was registered.

Per-file first-parse time is not stable run to run (the first pass of `02_three_loader.mjs` in this
session measured 6-64 ms across the eight files, a re-run measured 8-67 ms), so it is reported once,
from a dedicated measurement, instead of being embedded in the table. I measured the warm-up
difference rather than assuming it (`pipeline/consumer_validation/09_parse_timing.mjs`, output
`parse_timing.txt`):

| File | first parse | re-parse 2 | re-parse 3 |
|---|---:|---:|---:|
| COL_10000 (9,935 tris, 5.1 MB) | 74 ms | 20 ms | 23 ms |
| VOX_1000 (998 tris, 3.2 MB) | 6 ms | 7 ms | 14 ms |

So the warm-up is real but small: a steady-state parse of the heaviest file is ~20 ms, and the
large file is ~3x the cheap one, which tracks its 4.1 MB embedded PNG more than its triangle count.
No file is slow enough to matter.

Materials and textures as the loaders resolved them:

| Level | material | metalness | roughness | baseColorTexture | normalTexture (UV set) | texture resolved | image bytes | external URIs |
|---|---|---:|---:|---|---|---|---:|---|
| COL_10000 | `mat_T72B_10000` | 0 | 0.55 | none | T72B_10000_normal (texCoord 1) | yes 2048x2048 | 4,127,925 | 0 |
| COL_5000 | `mat_T72B_COL_5000` | 0 | 0.55 | none | T72B_COL_5000_normal (texCoord 1) | yes 2048x2048 | 3,502,923 | 0 |
| VOX_10000 | `mat_T72B_VOX_10000` | 0 | 0.55 | none | T72B_VOX_10000_normal (texCoord 1) | yes 2048x2048 | 3,440,433 | 0 |
| VOX_5000 | `mat_T72B_VOX_5000` | 0 | 0.55 | none | T72B_VOX_5000_normal (texCoord 1) | yes 2048x2048 | 2,908,222 | 0 |
| VOX_2000 | `mat_T72B_VOX_2000` | 0 | 0.55 | none | T72B_VOX_2000_normal (texCoord 1) | yes 2048x2048 | 2,553,104 | 0 |
| VOX_1000 | `mat_T72B_VOX_1000` | 0 | 0.55 | none | T72B_VOX_1000_normal (texCoord 1) | yes 2048x2048 | 3,017,949 | 0 |
| VOX_500 | `mat_T72B_VOX_500` | 0 | 0.55 | none | T72B_VOX_500_normal (texCoord 1) | yes 2048x2048 | 3,276,481 | 0 |
| GLTFPACK_10000 | `mat_T72B_VOX_10000` | 0 | 0.55 | none | T72B_VOX_10000_normal (texCoord 1) | yes 2048x2048 | 3,440,433 | 0 |

What this says about the shipped appearance, stated plainly because the earlier reports talk about
an "albedo bake" that is **not in these files**: each GLB carries one PBR material with no
base-colour texture, `baseColorFactor` 0.62/0.63/0.65, metallic 0, roughness 0.55, and a single
2048x2048 normal map bound to UV set 1. In a viewer the asset is flat grey plus normal detail.
There is no albedo, no ORM/metallic-roughness map and no AO map inside the GLBs.

## 4. STEP 3 - edge cases and packaging

Run: `node pipeline\consumer_validation\04_edge_cases.mjs`. Geometry is read through three.js
`BufferAttribute.getX/getY/getZ`, i.e. after `KHR_mesh_quantization` dequantisation and after the
node hierarchy is applied, so these are the floats an engine would vertex-process. Container and
JSON integrity are checked against the raw GLB bytes.

### Table 3 - edge cases

| Level | NaN/Inf pos | NaN/Inf nrm | NaN/Inf tan | zero-length normals | zero-length tangents | max \|normal\|-1 | max \|tangent xyz\|-1 | tris with repeated index | exactly-zero-area tris | UV tris with \|det\| < 1e-9 | TEXCOORD_0 == TEXCOORD_1 |
|---|---|---|---|---:|---:|---:|---:|---:|---:|---:|---|
| COL_10000 | 0/0 | 0/0 | 0/0 | 0 | 0 | 1.49e-7 | 8.16e-5 | 0 | 0 | 13 | true |
| COL_5000 | 0/0 | 0/0 | 0/0 | 0 | 0 | 1.35e-7 | 7.78e-5 | 0 | 0 | 6 | true |
| VOX_10000 | 0/0 | 0/0 | 0/0 | 0 | 0 | 1.30e-7 | 7.95e-5 | 0 | 0 | 2 | true |
| VOX_5000 | 0/0 | 0/0 | 0/0 | 0 | 0 | 1.24e-7 | 7.91e-5 | 0 | 0 | 0 | true |
| VOX_2000 | 0/0 | 0/0 | 0/0 | 0 | 0 | 1.33e-7 | 7.59e-5 | 0 | 0 | 0 | true |
| VOX_1000 | 0/0 | 0/0 | 0/0 | 0 | 0 | 1.40e-7 | 7.37e-5 | 0 | 0 | 0 | true |
| VOX_500 | 0/0 | 0/0 | 0/0 | 0 | 0 | 1.17e-7 | 6.46e-5 | 0 | 0 | 0 | true |
| GLTFPACK_10000 | 0/0 | 0/0 | 0/0 | 0 | 0 | 6.00e-3 | 6.00e-3 | 0 | 0 | 181 | true |

Reading the columns:

- **NaN and infinities:** none in any position, normal or tangent component, in any file. The
  maxima in the table are magnitudes, not anomalies: normals are unit to 1.5e-7 (float round-trip)
  and tangents to 8.2e-5.
- **GLTFPACK_10000's 6.0e-3 deviations are quantization, not damage.** gltfpack stores normals and
  tangents as `BYTE` normalized vectors, whose worst-case error is 1/127 = 7.9e-3, so a 6.0e-3
  deviation is expected. Its positions are `UNSIGNED_SHORT` (0..16383) with the node matrix
  providing scale; three.js dequantises them and the resulting bbox matches the source
  (table below), so the dequantisation path is proven end to end.
- **Degenerate geometry:** no repeated-index triangles, no exactly-zero-area triangles, in any
  file. The collapse LODs are shredded in appearance (per `T72B_REPORT.md`), but that is
  thin-shard geometry, not degenerate geometry.
- **UV degeneracy:** a handful of triangles have a sub-texel UV determinant (13, 6, 2, 0...). For
  GLTFPACK the count jumps to 181, and 41 of those are exactly zero, because gltfpack quantizes
  UVs to 12 bits: a triangle whose UV extent is under 1/4096 collapses to zero UV area. This is
  a real but tiny consequence of `-cc`, and it is the thing that normal-map sampling loses on
  those triangles.
- **`TEXCOORD_0 == TEXCOORD_1` is true for all eight files** - the two UV sets are duplicated
  value-for-value. Only set 1 is used by the material, hence the validator's `UNUSED_OBJECT`.
- I also measured UV area at the 1e-6 threshold and it is not informative (61% of COL_10000's
  triangles are under it, which simply means they are small but valid). Only the 1e-9 column is
  reported as a degeneracy signal.

Bounding box against HIGH (`assets/sketchfab/t72b_tank_only.glb`, POSITION accessor min/max
transformed by world matrices through glTF-Transform: 10.8038 x 3.4787 x 5.4813, diagonal
12.6043 - matching the 12.6043 in `T72B_REPORT.md`):

| Level | bbox size (x, y, z) | diagonal | diagonal delta vs HIGH | per-axis size delta % | min-corner delta (x, y, z) |
|---|---|---:|---:|---|---|
| COL_10000 | 10.8111, 3.4706, 5.4813 | 12.6083 | +0.032% | +0.067, -0.232, 0 | -0.0072, 0, 0 |
| COL_5000 | 10.8257, 3.3157, 5.4877 | 12.5819 | -0.178% | +0.202, -4.685, +0.116 | -0.0072, +0.1549, -0.0063 |
| VOX_10000 | 10.8586, 3.4926, 5.5299 | 12.6762 | +0.57% | +0.507, +0.398, +0.885 | -0.032, +0.0015, -0.0231 |
| VOX_5000 | 10.8316, 3.4659, 5.5251 | 12.6436 | +0.312% | +0.256, -0.368, +0.798 | -0.0074, +0.0033, -0.0183 |
| VOX_2000 | 10.8279, 3.4720, 5.5091 | 12.6352 | +0.245% | +0.223, -0.192, +0.506 | -0.0107, +0.0006, -0.0106 |
| VOX_1000 | 10.9340, 3.4782, 5.5782 | 12.7580 | +1.219% | +1.205, -0.015, +1.767 | -0.0564, +0.0494, -0.0241 |
| VOX_500 | 10.9048, 3.4354, 5.5708 | 12.7181 | +0.903% | +0.935, -1.245, +1.632 | -0.0272, +0.0494, -0.0241 |
| GLTFPACK_10000 | 10.8586, 3.4923, 5.5297 | 12.6761 | +0.569% | +0.507, +0.39, +0.883 | -0.032, +0.0015, -0.0231 |

No LOD has a bounding box that is wildly different from HIGH: the worst case is VOX_1000 at
+1.77% on one axis and +1.22% on the diagonal. Two specific deltas are worth naming because they
are geometry, not floating point:

- **COL_5000 loses 16.3 cm of height off the bottom of the plate** (y size -4.685%, min-corner
  y +0.1549). The plate's underside was flattened by the collapse. It is the largest single-axis
  deviation in the set and it is consistent with the "surface shredded" verdict for that level.
- **VOX_1000 and VOX_500 are 5.6 cm and 2.7 cm wider on -x** (min-corner x -0.0564 / -0.0272),
  i.e. the remesh pushed the skirt outwards at the low budgets.

Packaging:

| Level | file bytes | JSON chunk | BIN chunk | JSON share | chunk count | buffers | images | textures | materials | accessors | glTF version | generator (verbatim) | self-contained |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|---|---|
| COL_10000 | 5,118,292 | 1,796 | 5,116,468 | 0.04% | 2 | 1 | 1 | 1 | 1 | 6 | 2.0 | `Khronos glTF Blender I/O v5.3.43` | yes |
| COL_5000 | 4,097,128 | 1,808 | 4,095,292 | 0.04% | 2 | 1 | 1 | 1 | 1 | 6 | 2.0 | `Khronos glTF Blender I/O v5.3.43` | yes |
| VOX_10000 | 5,147,448 | 1,820 | 5,145,600 | 0.04% | 2 | 1 | 1 | 1 | 1 | 6 | 2.0 | `Khronos glTF Blender I/O v5.3.43` | yes |
| VOX_5000 | 3,763,976 | 1,808 | 3,762,140 | 0.05% | 2 | 1 | 1 | 1 | 1 | 6 | 2.0 | `Khronos glTF Blender I/O v5.3.43` | yes |
| VOX_2000 | 2,897,656 | 1,800 | 2,895,828 | 0.06% | 2 | 1 | 1 | 1 | 1 | 6 | 2.0 | `Khronos glTF Blender I/O v5.3.43` | yes |
| VOX_1000 | 3,188,724 | 1,796 | 3,186,900 | 0.06% | 2 | 1 | 1 | 1 | 1 | 6 | 2.0 | `Khronos glTF Blender I/O v5.3.43` | yes |
| VOX_500 | 3,359,916 | 1,792 | 3,358,096 | 0.05% | 2 | 1 | 1 | 1 | 1 | 6 | 2.0 | `Khronos glTF Blender I/O v5.3.43` | yes |
| GLTFPACK_10000 | 3,800,924 | 3,004 | 3,797,892 | 0.08% | 2 | 2 | 1 | 1 | 1 | 6 | 2.0 | `gltfpack 1.3` | yes |

Every file is a well-formed GLB: magic ok, declared length equals actual length, exactly two
chunks (JSON + BIN), JSON is 0.04%-0.08% of the file. `buffers` is 2 only for GLTFPACK, where the
second buffer is the `EXT_meshopt_compression` fallback buffer declared by the extension, still
inside the same BIN chunk. Dependency count is 0 for all eight: no `uri` on any buffer or image,
so nothing can fail offline.

`generator` is read from the file's own JSON, verbatim. (glTF-Transform rewrites `asset.generator`
to itself in memory when it reads, which is why `gltf_transform.json` shows its own name; the
table above uses the bytes on disk.)

Index and reference integrity, checked explicitly per file against the raw JSON: every
`images[i].bufferView` in range, every `textures[i].source` in range, every
`materials[*].*Texture.index` in range, every accessor index on every attribute in range, every
`primitive.mode == 4`. **Zero dangling references in all eight files.** The one texture is bound
to the material and its image is embedded as a bufferView, so `texture resolved: yes` above is
not a phantom.

Vertex attribute layout (from glTF-Transform, per primitive):

| Level | attributes | index type | primitive mode |
|---|---|---|---|
| COL_10000 | POSITION VEC3/5126; NORMAL VEC3/5126; TEXCOORD_0 VEC2/5126; TEXCOORD_1 VEC2/5126; TANGENT VEC4/5126 | indexed, 9935 tris | 4 (TRIANGLES) |
| COL_5000 | POSITION VEC3/5126; NORMAL VEC3/5126; TEXCOORD_0 VEC2/5126; TEXCOORD_1 VEC2/5126; TANGENT VEC4/5126 | indexed, 4937 tris | 4 (TRIANGLES) |
| VOX_10000 | POSITION VEC3/5126; NORMAL VEC3/5126; TEXCOORD_0 VEC2/5126; TEXCOORD_1 VEC2/5126; TANGENT VEC4/5126 | indexed, 9999 tris | 4 (TRIANGLES) |
| VOX_5000 | POSITION VEC3/5126; NORMAL VEC3/5126; TEXCOORD_0 VEC2/5126; TEXCOORD_1 VEC2/5126; TANGENT VEC4/5126 | indexed, 4998 tris | 4 (TRIANGLES) |
| VOX_2000 | POSITION VEC3/5126; NORMAL VEC3/5126; TEXCOORD_0 VEC2/5126; TEXCOORD_1 VEC2/5126; TANGENT VEC4/5126 | indexed, 1998 tris | 4 (TRIANGLES) |
| VOX_1000 | POSITION VEC3/5126; NORMAL VEC3/5126; TEXCOORD_0 VEC2/5126; TEXCOORD_1 VEC2/5126; TANGENT VEC4/5126 | indexed, 998 tris | 4 (TRIANGLES) |
| VOX_500 | POSITION VEC3/5126; NORMAL VEC3/5126; TEXCOORD_0 VEC2/5126; TEXCOORD_1 VEC2/5126; TANGENT VEC4/5126 | indexed, 498 tris | 4 (TRIANGLES) |
| GLTFPACK_10000 | POSITION VEC3/5123; NORMAL VEC3/5120 normalized; TEXCOORD_0 VEC2/5123 normalized; TEXCOORD_1 VEC2/5123 normalized; TANGENT VEC4/5120 normalized | indexed, 9999 tris | 4 (TRIANGLES) |

Component type 5126 is float32, 5123 is unsigned short, 5120 is signed byte. The seven Blender
exports are all-float and unquantised. The gltfpack file is quantised per `KHR_mesh_quantization`:
14-bit positions, byte-normalised normals/tangents, 12-bit UVs. Both layouts are legal, and both
loaders reproduce the source bounding box from them.

Where the bytes actually go:

| Level | file bytes | normal map bytes | normal map share | geometry+attributes (BIN minus image) | duplicate TEXCOORD_0 cost | duplicate share |
|---|---:|---:|---:|---:|---:|---:|
| COL_10000 | 5,118,292 | 4,127,925 | 80.7% | 988,543 | 132,704 | 2.6% |
| COL_5000 | 4,097,128 | 3,502,923 | 85.5% | 592,369 | 80,392 | 2.0% |
| VOX_10000 | 5,147,448 | 3,440,433 | 66.8% | 1,705,167 | 235,024 | 4.6% |
| VOX_5000 | 3,763,976 | 2,908,222 | 77.3% | 853,918 | 117,704 | 3.1% |
| VOX_2000 | 2,897,656 | 2,553,104 | 88.1% | 342,724 | 47,248 | 1.6% |
| VOX_1000 | 3,188,724 | 3,017,949 | 94.6% | 168,951 | 23,280 | 0.7% |
| VOX_500 | 3,359,916 | 3,276,481 | 97.5% | 81,615 | 11,232 | 0.3% |
| GLTFPACK_10000 | 3,800,924 | 3,440,433 | 90.5% | 357,459 | 233,768 | 6.2% |

This is the most consequential packaging finding after the tangent error. Every LOD ships its own
2048x2048 normal map, unmodified, so the *cheapest* level carries the *largest relative* texture
cost: VOX_500 is 498 triangles (81.6 KB of geometry) plus 3.28 MB of PNG, and VOX_1000 is 998
triangles plus 3.02 MB. The LOD ladder cuts geometry by 20x from COL_10000 to VOX_500 and cuts
texture by 20%: 4.13 MB to 3.28 MB. For a Source 2 target with a texture budget, the normal maps
are the DDS problem, not the triangles.

## 5. The one defect that was fixed, and the proof

### What was wrong

`ACCESSOR_VECTOR3_NON_UNIT` in COL_10000 and COL_5000 - one `TANGENT` element per file with
xyz = (0,0,0), while `w` = 1. Diagnosis
(`pipeline/consumer_validation/05_diagnose_zero_tangents.mjs`, output
`zero_tangent_diagnosis_pre_fix.txt`):

| Level | vertex | position | normal | UV | triangle | UV determinant | other tangents in that triangle |
|---|---|---|---|---|---|---|---|
| COL_10000 | 8747 | -0.97218, 1.01567, 1.07626 | 0.2715, 0.3624, 0.8916 | 0.007539, 0.007540 | 4957, indices [8747, 8728, 8742] | -1.09e-9 | 1.0, 1.0 |
| COL_5000 | 2544 | 1.32277, 1.09731, 1.21616 | 0.0629, -0.86478, 0.49819 | 0.211958, 0.008576 | 4426, indices [2527, 2544, 2523] | -1.66e-11 | 1.0, 1.0 |

Each vertex belongs to exactly one triangle, and that triangle's UV determinant is 1e-9 to 1e-11,
i.e. a UV-degenerate sliver. Blender's tangent solver had no gradient to work with and wrote a
null vector. The neighbouring vertices in the same triangle have unit tangents, so this is a
one-vertex hole in an otherwise valid frame, not a broken region - but a null TBN basis is a
legitimate source of NaN normals or a black patch in a shader, and it makes the asset fail a
conformance gate.

### The fix

`pipeline/consumer_validation/06_fix_zero_tangents.mjs`, applied with no other change:

```
vertex 8747  [0,0,0,1] -> [-0.514049, -0.728587,  0.452674, 1]  (neighbour-average)
vertex 2544  [0,0,0,1] -> [ 0.844569,  0.312081,  0.435096, 1]  (neighbour-average)
```

Policy, enforced by the script and not just by intent: the replacement is the average of the unit
tangents of the other vertices of the incident triangles, projected into the plane perpendicular
to the vertex `NORMAL`, normalised, with `w` preserved. Before writing, the script verifies that
(a) every accessor except `TANGENT` hashes identically, (b) the JSON chunk hashes identically,
(c) the file length is unchanged; if any check fails it refuses to write.

| Level | sha256 before | sha256 after | vertices repaired | changed bytes | other accessors identical | JSON chunk identical | size identical |
|---|---|---|---|---|---:|---|---|---|
| COL_10000 | `8d3a5e0dacb5ed6a42b73046c28af22a5e4208742ef5c9f09a1d0fdcc4df075d` | `d52dc158def3b1df2bac919546741257ddadeae14b3cafcc0b24b5f4a672be58` | 8747 | 12 | true | true | true |
| COL_5000 | `a557d8eb8ce4666745128b3391781d0b9bf7eecf6901990dbde9bd330704fe40` | `a2d6d9a449eb3195c184f96012f812c8d5f0489c459d19b847168204f087aa43` | 2544 | 12 | true | true | true |

12 bytes per file: three float32 values. Nothing else in either file moved.

### Re-proof after the change, as required

| Check | COL_10000 | COL_5000 | Evidence |
|---|---|---|---|
| Khronos validator | 0 errors, 0 warnings (was 1 error each) | 0 errors, 0 warnings | `validator_summary.json`, per-file reports |
| Blender counter | 9,935 tris / 16,588 verts (unchanged) | 4,937 tris / 10,049 verts (unchanged) | `logs/blender_counts_postfix_2026_11_24.txt` |
| three.js GLTFLoader | parses, 9,935 tris, bbox diag 12.6083 (unchanged) | parses, 4,937 tris, bbox diag 12.5819 (unchanged) | `three_loader.json` |
| glTF-Transform | 9,935 tris / 16,588 verts (unchanged) | 4,937 / 10,049 (unchanged) | `gltf_transform.json` |
| zero-length tangents | 0 (was 1) | 0 (was 1) | `edge_cases.json` |
| max \|normal\|-1 | 1.49e-7 (unchanged) | 1.35e-7 (unchanged) | `edge_cases.json` |

The pre-fix bytes remain recoverable at `HEAD` in git; the pre-fix validator reports are committed
under `out/t72b/consumer_validation/prefix/`.

**This fix is a patch, not a repair of the cause.** The next Blender export of a LOD that contains
a zero-area UV triangle will reproduce it. The durable fix belongs in the pipeline: either
collapse/dissolve triangles whose UV determinant falls below ~1e-9 before export, or recompute
tangents after export (glTF-Transform's `tangents()` would do it, at the cost of changing every
tangent value in the file). Neither was done here, because both change more than 12 bytes.

## 6. What was not changed, and why

- **The duplicate `TEXCOORD_0`** was left in place. It is dead and byte-identical to
  `TEXCOORD_1`, so removing it would be a safe 0.3%-6.2% size win, but it changes the accessor
  layout and would invalidate the accessor indices in every downstream record for a cosmetic gain.
  It is reported, not fixed. If it is fixed later, the material's `texCoord: 1` must be rewritten
  to `0` in the same pass or the normal map detaches from the mesh.
- **The 2048x2048 normal maps** were left alone. Downscaling them is a quality decision with no
  published acceptance threshold in `BRIEF.md`, and it cannot be validated by a glTF validator.
- **The `-cc` quantization in the gltfpack file** was left alone. It sacrifices 41 triangles'
  UV gradients and 0.6% of normal/tangent precision for a 26% size cut against VOX_10000; that is
  a documented trade, not a defect.
- **`assets/sketchfab/t72b_tank_only.glb`** was read only. It has no licence record on disk
  (`T72B_REPORT.md` section 11.6), and that is still open.

## 7. Bookkeeping defects found (documentation, not geometry)

1. **`blender_counts_repair_2026_11_24.txt` is stale for 5 of 8 files.** Written 07:38; the GLBs
   it describes were replaced at 08:57-09:08. Its numbers (VOX_10000 9997/29391, VOX_5000
   4999/14720, VOX_2000 1998/5910, VOX_1000 998/2906, VOX_500 498/1416, GLTFPACK 9997/29191) do
   not match the shipped bytes (9999/29378, 4998/14713, 1998/5906, 998/2910, 498/1404,
   9999/29221). The file was **not** edited - rewriting a measurement log would be falsifying it.
   The current measurement lives in `logs/blender_counts_consumer_2026_11_24.txt`.
2. **`out/t72b/gltfpack/t72b_10k.report.json` was stale.** It claimed 3,102,824 output bytes and
   9,997 triangles from a 4,438,660-byte source; the shipped file is 3,800,924 bytes and 9,999
   triangles from a 5,147,448-byte source. Corrected **in place, with a `correction_2026_11_25`
   block that keeps the old values visible**, following the superseded-pointer convention of
   `T72B_REPORT.md` section 8. The correction also records a reproducibility proof: re-running
   `tools\gltfpack\gltfpack.exe -i out\t72b\lod_vox_10000\lod_10000.glb -o <tmp> -cc` on the
   shipped source produces a **byte-identical** file
   (sha256 `41848acecf1c11a9751e61419864da91c707660eeaa2a800631f03321dc07d6e`), so the shipped
   gltfpack asset is exactly what its recorded command produces from the shipped source.
3. **`T72B_REPORT.md` section 11.1 says "There is no CS2 install on this host."** That is now
   imprecise, and the precise form matters for section 8, so recording it: a directory
   `C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive` **exists** but
   contains **0 files, 0 bytes, 0 subdirectories** (recursive count 0), and there is **no
   `appmanifest_730.acf`** in `steamapps` (manifests present: 1206560, 1363080, 228980, 255710,
   431960, 949230). So CS2 is not installed; only an empty shell directory is left behind.
   `reports/cs2_toolchain.md` (2026-11-20/21) had already established this in more depth - the app
   was uninstalled on 2026-11-17 01:35:36 per `logs/content_log.txt`, the Workshop Tools are an
   owner-only DLC of app 730, and `resourcecompiler.exe` is absent. The state is unchanged today.
   The one thing that changed between that report and this one is that C: free space is now
   563.9 GB (above the 500 GB policy threshold, which it was not at 470.8 GB then), so the install
   target constraint recorded in `reports/install_cs2.md` is no longer a blocker for provisioning.
4. `T72B_REPORT.md` and `REPAIR_2026-11-24.md` describe an albedo bake; the shipped GLBs contain
   no base-colour texture. The bake output (`<name>_normal_dt.png`, `<name>_normal.png`) exists on
   disk as a separate artefact; only the normal map is embedded. Anyone reading those reports and
   then opening a GLB will see grey geometry, so the distinction is now stated in section 3.2.

## 8. What a real engine would still have to prove, and why it cannot happen here

Everything above proves the files are **valid, loadable, self-contained and numerically sane**.
None of it proves **Source 2 import**, and no test on this host can:

1. **There is no CS2 install and no Source 2 authoring toolchain.** Checked directly for this pass:
   `Counter-Strike Global Offensive` under `steamapps\common` is an empty directory (0 files,
   recursively); `appmanifest_730.acf` is absent; `resourcecompiler.exe`, `modeldoc`, `dmxconvert`
   and `vpk.exe` are not on `PATH`. The repo already recorded the same conclusion with more
   evidence in `reports/cs2_toolchain.md` (uninstalled 2026-11-17, Workshop Tools is an owner-only
   DLC of app 730, contents of `game\bin\win64` never materialised), and the compile path was
   prepared but never run: `pipeline/make_vmdl_input.py` (the Blender script that emits a smoke-test
   mesh) exists and `out/vmdl_compile/` is still empty. CS2 retail does not ship the authoring
   binaries in the first place; they arrive with the workshop toolset, which requires a licensed
   CS2 tool install and a Steam session, neither of which exists here.
2. **What an import would have to answer, none of which a glTF validator or three.js can:**
   - **Material translation.** One glTF material (grey base colour + normal map on UV set 1) has to
     become a CS2 material. Whether CS2's shader picks up that normal map at the right strength,
     with the right channel convention (glTF is +Y green, Source is -Y), is untested.
   - **Tangents.** Blender-authored `TANGENT` is ignored by most Source 2 pipelines, which
     recompute them at compile time from UVs. The zero-area UV triangles reported in section 4 are
     exactly the input that makes a tangent recompute produce garbage - so the fixed `TANGENT`
     channel may buy nothing in engine, and the UV slivers are the thing to fix. That is a
     prediction, not a measurement.
   - **Draw calls, LOD switching and streaming.** One draw call per file in three.js says nothing
     about CS2 `$lod` groups, meshlet/vis-leaf cost or in-engine triangle throughput.
   - **Texture budget.** With 2048x2048 normal maps in every LOD, whether CS2 accepts the material
     at the 500-triangle budget (and at what VRAM cost after BC compression) is unknown. Note that
     the GLB carries PNG; a Source 2 pipeline would recompress to BC5/BC7, which changes both size
     and normal fidelity.
   - **Scale and orientation.** The asset is ~10.8 x 3.5 x 5.5 units with no explicit unit
     declaration; whether that reads as a correctly sized T-72B on import depends on the import
     scale setting, which no glTF-side check can settle.
3. **What would make it possible:** a licensed CS2 workshop-tools install (or another Source 2
   title's tools) on a machine where Steam is signed in, then `resourcecompiler`/ModelDoc over a
   `.vmdl`, then an in-engine look. The runbook for that already exists in
   `reports/cs2_toolchain.md` section 5 (`tools/post_install_probe.py`, `tools/watch_cs2.py`,
   `pipeline/make_vmdl_input.py`) and was never executed because the payload never appeared.
   Provisioning the app-730 install plus the owner-only Workshop Tools DLC is a separate,
   operator-level task: it needs a Steam account that owns the library, and this pass does not
   touch Steam.

## 9. Reproduce

```
cd /d E:\koosh\Agents\scratch\cs2-decimation-proof

:: once, local packages into the gitignored tools tree (nothing global)
cd tools\consumer
npm init -y
npm install --no-audit --no-fund gltf-validator three @gltf-transform/core @gltf-transform/extensions
cd ..\..

:: STEP 1 validator, STEP 2 loaders, STEP 3 edge cases
node pipeline\consumer_validation\01_validator.mjs
node pipeline\consumer_validation\02_three_loader.mjs
node pipeline\consumer_validation\03_gltf_transform.mjs
node pipeline\consumer_validation\04_edge_cases.mjs

:: diagnostics and the repair (idempotent: does nothing if no zero tangent exists)
node pipeline\consumer_validation\05_diagnose_zero_tangents.mjs
node pipeline\consumer_validation\06_fix_zero_tangents.mjs --dry-run
node pipeline\consumer_validation\06_fix_zero_tangents.mjs

:: tables and derived packaging numbers
node pipeline\consumer_validation\07_make_report_tables.mjs
node pipeline\consumer_validation\08_packaging_derived.mjs

:: independent triangle count on the shipped bytes
"C:\Program Files\Blender Foundation\Blender 5.3\blender.exe" -b -P blender_count_all.py -- ^
  out\t72b\lod_10000\lod_10000.glb out\t72b\lod_col_5000\lod_5000.glb ^
  out\t72b\lod_vox_10000\lod_10000.glb out\t72b\lod_vox_5000\lod_5000.glb ^
  out\t72b\lod_vox_2000\lod_2000.glb out\t72b\lod_vox_1000\lod_1000.glb ^
  out\t72b\lod_vox_500\lod_500.glb out\t72b\gltfpack\t72b_10k.glb
```

Expected: validator 0/0 on all eight; three.js and glTF-Transform parse all eight at
9935 / 4937 / 9999 / 4998 / 1998 / 998 / 498 / 9999 triangles; Blender agrees.

## 10. Evidence index

| Path | What it is |
|---|---|
| `out/t72b/consumer_validation/validator_summary.json` | validator counts, `info` block and every message, all eight files |
| `out/t72b/consumer_validation/validator_<level>.json` | full unedited validator reports |
| `out/t72b/consumer_validation/prefix/validator_prefix_*.json` | validator reports on the pre-fix bytes from `git show HEAD:` |
| `out/t72b/consumer_validation/three_loader.json` | three.js parse results, counts, bbox, materials, external URIs, stubs used |
| `out/t72b/consumer_validation/gltf_transform.json` | glTF-Transform document graph, attributes, materials, texture bytes, HIGH bbox |
| `out/t72b/consumer_validation/edge_cases.json` | NaN/Inf, tangents, degeneracy, UV sets, bbox deltas, chunk layout, JSON index integrity |
| `out/t72b/consumer_validation/tables.md` | the tables in this report, generated from the JSON above |
| `out/t72b/consumer_validation/packaging_derived.txt` | normal-map share and duplicate-UV byte cost per file |
| `out/t72b/consumer_validation/parse_timing.txt` | repeated three.js parse times (warm-up vs steady state) |
| `out/t72b/consumer_validation/zero_tangent_diagnosis_pre_fix.txt` | which vertices, which triangles, which UV determinants |
| `out/t72b/consumer_validation/zero_tangent_fix_2026_11_24.json` | the repair record with hashes and byte-scope proof |
| `logs/blender_counts_consumer_2026_11_24.txt` | Blender count on the shipped bytes, all eight files |
| `logs/blender_counts_postfix_2026_11_24.txt` | Blender count on the two repaired files |
| `pipeline/consumer_validation/*.mjs` | the harness (00-series through 08) |
