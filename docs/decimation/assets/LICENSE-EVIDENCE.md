# LICENSE EVIDENCE - CS2 decimation proof source asset

Recorded: 2026-11-20 (Pacific) / 2026-11-21 (UTC)
Scout: asset-scout worker (delegated)

> **Read this orientation note first.** This file grew in two passes and its
> original title is narrower than its contents. Four different third-party assets
> back four different parts of the proof, and they do **not** share a licence:
>
> | Asset | Backs | Licence status |
> |---|---|---|
> | `Body_with_plasmas_unsupported.stl` (981,077 tris, thing:4650272, JanZizka) | the headline `out/epic_body/` ladder | CC BY 4.0, attribution required - licence URL captured from the canonical page 2026-11-24, see "ENTRY 0" below |
> | `1/16 RC TANK T-80U` (thing:5398540, xiao yang) | the `out/t80u/` ladder | CC0 1.0 - see "Asset identity" below |
> | T-72B GLBs (3dtomchuk, Sketchfab) | the `out/t72b/` ladder | CC BY 4.0, attribution required - see "ASSET ENTRY 2" |
> | `military_landvehicle_kit.glb` (britdawgmasterfunk) | layout recon only, no ladder | CC BY 4.0, attribution required - the title's "(CC0)" is contradicted by the machine-readable licence field, see 2.6 |
>
> **Licence captures added 2026-11-24.** Both former DISPUTED items were settled by fetching the
> canonical records. Sidecars: `assets/license/thingiverse-4650272.md` and
> `assets/license/military-landvehicle-kit.md`. URLs, HTTP status, fetch times, verbatim strings
> and SHA-256 for every saved capture are in those two files, and summarised in "Captured licence
> evidence - 2026-11-24" at the end of this document.
>
> ENTRY 1 below calls the T-80U "the source asset". That is true of the `out/t80u/`
> ladder and not of the 981k headline ladder. `README.md` carries the one-page
> summary table.

---

## ENTRY 0 - the 981,077-triangle source used by `out/epic_body/`

Added 2026-11-24 to close a gap: the headline asset of this repo is **not** the
T-80U documented below.

| Field | Value |
|---|---|
| File used | `assets\raw\epic\files\Body_with_plasmas_unsupported.stl`, 46.78 MB, 981,077 tris |
| Identity | "Epic scale Main battle tank" by **JahnZizka**, Thingiverse thing:4650272 |
| Evidence of identity | `assets\raw\epic\README.txt` (archive of the item, saved as `assets/license/epic-4650272-README.txt`): "Epic scale Main battle tank by JahnZizka on Thingiverse: https://www.thingiverse.com/thing:4650272" |
| Licence evidence shipped in the archive | `assets\raw\epic\LICENSE.txt` (saved as `assets/license/epic-4650272-LICENSE.txt`, 90 bytes, SHA-256 `e5d0cb694636944cdb9dee22880311ac1389844dfb2c94f6bd91776e29b6360a`): "This thing was created by Thingiverse user JahnZizka, and is licensed under cc." That text alone names no variant and no version. |
| Licence evidence from the canonical page (captured 2026-11-24) | `assets/license/thingiverse-4650272.page.html` - HTTP **200**, `text/html`, 30,830 B, fetched 2026-11-24 17:58:43Z, SHA-256 `724e8c48d5ee236d689730e11d2e883305c1c3def0b48ced2b469f3a9957ca36`. Its one schema.org `application/ld+json` block carries `"license":"http://creativecommons.org/licenses/by/4.0/"` inside `mainEntityOfPage` (`@type: CreativeWork`), plus `"author":{"@type":"Person","name":"JanZizka","url":"https://www.thingiverse.com/JanZizka"}`. Extracted block: `assets/license/thingiverse-4650272.jsonld.json` (SHA-256 `b835a6d970e651ba5aef325cf63a508b3e4a09362663867ab0272c5469c5032c`). Full capture record: `assets/license/thingiverse-4650272.md`. |
| Licence URL | `http://creativecommons.org/licenses/by/4.0/` - explicit and machine-readable, from the page's JSON-LD (capture 2026-11-24, see below) |
| Licence version | **4.0** - CC BY 4.0, Creative Commons Attribution 4.0 International |
| Status | **CC BY 4.0 - redistributable with attribution.** Attribution to **JanZizka** plus an indication that changes were made. The 981k derivatives and the renders that depict them inherit that obligation. |
| What the capture could not show | The rendered licence selector is not in the HTML: the React body returns `<template data-dgst="BAILOUT_TO_CLIENT_SIDE_RENDERING">`, so the visible page is client-side rendered and the licence appears only in the JSON-LD. `api.thingiverse.com/things/4650272` returns **401** `{"error":"Unauthorized access. No authentication was provided.","code":401,"type":"NO_TOKEN_PROVIDED"}` (an app token is required), `/oembed` is not an endpoint on this site, and `archive.org/wayback/available` returns `{"archived_snapshots": {}}` - **no Wayback snapshot exists**. None of these change the licence value; they bound the capture. |
| Author spelling | The page names the account **JanZizka** (brand, author name, author URL all agree). The archive's `LICENSE.txt` says `JahnZizka`. Both profile URLs return **403** to a non-browser fetch, so only the page spelling is evidenced; use `JanZizka`. |
| Remix caveat | The item declares itself a remix: chassis `thing:4260666` (Mkhand Forgeworld), track guards `thing:3647995`, skull insignia `thing:399182`, plasma sponsors `thing:3749755`. The creator offers the assembled work under CC BY 4.0. The upstream items' own licences are **not** established here. |

The dispute is closed on recorded evidence: the canonical page states CC BY 4.0 with an explicit
licence URL. The obligation that travels with the 981k source and every derivative is attribution
to JanZizka plus an indication that changes were made. `assets/license/thingiverse-4650272.md`
carries the full capture, the 401/403/empty-Wayback results, and the hashes.

## Asset identity

| Field | Value |
|---|---|
| Asset | `1/16 RC TANK T-80U` - T-80U main battle tank, 1/16 scale, multi-part printable model |
| Author | **xiao yang** (Thingiverse handle `xz305913316`) |
| Original page | https://www.thingiverse.com/thing:5398540 |
| Original title | "1/16 RC TANK  T-80U (5398540)" |
| Original publish date (archive metadata `date`) | 2022-05-30 |
| Archive.org mirror item | https://archive.org/details/thingiverse-5398540 |
| Download URL used | https://archive.org/download/thingiverse-5398540/16_RC_TANK__T-80U_5398540.zip |
| Download timestamp | 2026-11-20 16:37-16:40 Pacific |
| Bytes downloaded | 225,290,775 (matches archive.org file listing exactly) |
| SHA-256 (zip) | `caa152f4ca7b6c4dca7c4e8da1509146ddbf11023078941a672e9173b9b2807c` |

## License

| Field | Value |
|---|---|
| License | **CC0 1.0 Universal (Public Domain Dedication)** |
| License URL (archive.org `licenseurl`) | https://creativecommons.org/publicdomain/zero/1.0/ |
| License text saved | `assets/license/CC0-1.0-legalcode.txt` (7,048 bytes, SHA-256 `a2010f34...cf0499`) |
| Permits reuse | Yes - CC0 waives copyright and related rights; commercial use and modification permitted |
| Attribution required | No (not required by CC0; credited here anyway) |

CC0 satisfies the brief's preferred license tier (CC0 over CC-BY). No attribution obligation, no
share-alike, no non-commercial restriction, no redistribution restriction.

## Evidence files on disk

| File | Contents |
|---|---|
| `assets/license/CC0-1.0-legalcode.txt` | Full CC0 1.0 legal code, fetched from creativecommons.org on 2026-11-20 |
| `assets/license/archive-org-metadata-thingiverse-5398540.json` | Raw `https://archive.org/metadata/thingiverse-5398540` response: identifier, title, creator, licenseurl, dates, file list |
| `assets/license/provenance-fields.json` | Extracted provenance fields (identifier, title, creator, licenseurl, date, description) |
| `assets/license/part-tricounts.txt` | Per-file STL triangle counts for all 173 parts |
| `assets/license/hashes.txt` | SHA-256 + size for zip, single-mesh STL, license text, metadata |

Key metadata values as served by archive.org (verbatim):

```
identifier : thingiverse-5398540
title      : 1/16 RC TANK  T-80U (5398540)
creator    : xiao yang (xz305913316)
licenseurl : https://creativecommons.org/publicdomain/zero/1.0/
date       : 2022-05-30
mediatype  : data
subject    : ["stl", "thingiverse", "R/C Vehicles"]
```

## Licenses of files inspected but NOT used

| Source | Item | License seen | Disposition |
|---|---|---|---|
| archive.org / Thingiverse | `Epic scale Main battle tank` (thing:4650272) by JanZizka | `LICENSE.txt` in the zip says only "licensed under cc", with no variant and no URL. Earlier revisions of this table printed "CC-BY 4.0" next to that quote, which was an inference, not the evidence. **Resolved 2026-11-24:** the canonical page's JSON-LD states `"license":"http://creativecommons.org/licenses/by/4.0/"`, so CC-BY 4.0 turned out to be correct - but now it is evidenced, not inferred. Capture: `assets/license/thingiverse-4650272.page.html` and its sidecar. | **Used.** This is the 981,077-triangle source of the headline `out/epic_body/` ladder, not a comparison download. See "ENTRY 0" at the top for the full evidence. 981k tris including resin print supports, and it is a Warhammer-proxy, not a real vehicle. |
| archive.org / Thingiverse | `V3 scutum main battle tank ...` (thing:5144419) | CC-BY 4.0 | Downloaded for comparison only, **not** used; 40k proxy |
| archive.org / Thingiverse | `Battle Tank` (thing:3332336) | CC-BY 4.0 | Downloaded for comparison only, **not** used (155k tris total, below spec) |

These comparison downloads are retained under `assets/raw/` and are **not** referenced by the
pipeline. They may be deleted; nothing depends on them.

## Compliance notes

- Nothing was uploaded or republished. The asset stays on local disk.
- No personal browser profile was used; all access was plain HTTPS with curl/Python.
- No account, API key, or OAuth token was used or required for the source asset.

---

# ASSET ENTRY 2 - `assets\sketchfab\t72b_tank_only.glb` (T-72B display wreck)

Recorded: 2026-11-24 (Pacific), this session.
Status: **VERIFIED - BY LOCAL DERIVATION.** The licence, author and source URL of the underlying
work are established from local evidence, and the derivation of this file is proven by measurement,
not assumed. Two residual gaps remain and are listed in 2.4; neither is a licence question.

Nothing below is inferred from a filename.

## 2.1 Files in scope, measured this session

| File | Bytes | SHA-256 | mtime (UTC) | glTF `asset.generator` |
|---|---:|---|---|---|
| `assets\sketchfab\t72b_tank_only.glb` | 53,677,676 | `4ff65cb4bb760a89112a89b64bfb3a3757529309713d9aa392116f9a5bfceb13` | 2026-11-22T15:43:45Z | `Khronos glTF Blender I/O v5.3.43` |
| `assets\sketchfab\t72b_destroyed.glb` | 51,916,056 | `66880bd82673947baaea4c211ae1041aafe704ebe374e6a4475f1e6d50509f33` | 2026-11-22T13:01:54Z | `Sketchfab-13.17.0` |
| `pipeline\strip_base_z.py` (creator, untracked) | 3,027 | not hashed | not committed | n/a |

There are **no sidecar files** (`.txt`, `.json`, `.md`, `.url`) in `assets\sketchfab`, no browser
download metadata, and no git history for the directory: `.gitignore` does not exclude it, but the
directory has never been committed, so `git log --all -- assets/sketchfab` returns nothing.

## 2.2 Provenance chain, as measured

**(1) The parent file carries an embedded, machine-readable provenance block.** Reading the glTF
JSON chunk of `t72b_destroyed.glb` (script: `pipeline\probe_glb_provenance_2026_11_24.py`, output
`logs\probe_glb_provenance.txt`) gives `asset.extras` verbatim:

```
author    : 3dtomchuk (https://sketchfab.com/3dtomchuk)
license   : CC-BY-4.0 (http://creativecommons.org/licenses/by/4.0/)
source    : https://sketchfab.com/3d-models/destroyed-russian-tank-t-72b-246100389e1f49fc9d325473abc04723
title     : Destroyed Russian tank T-72b
generator : Sketchfab-13.17.0
```

**(2) A script in this work root creates the file in question.** `pipeline\strip_base_z.py`
(lines quoted from the file on disk):

```python
path = os.path.join(ROOT, "assets", "sketchfab", "t72b_destroyed.glb")
...
meshes = [o for o in bpy.context.scene.objects if o.type == "MESH" and o.name.startswith("Model_material2_0")]
bpy.ops.object.join()
...
for frac in [0.16]:
    zcut = zmin + frac * h
    geom = [f for f in bm.faces if all(v.co.z < zcut for v in f.verts)]
    bmesh.ops.delete(bm, geom=geom, context="FACES")
...
out_glb = os.path.join(ROOT, "assets", "sketchfab", "t72b_tank_only.glb")
bpy.ops.export_scene.gltf(filepath=out_glb, export_format="GLB", use_selection=True,
                          export_apply=True, export_yup=True, export_materials="EXPORT")
```

It imports `t72b_destroyed.glb`, joins the `Model_material2_0` objects, deletes all faces whose
vertices sit below 16% of the model height, and exports `t72b_tank_only.glb`. It also writes
`out\t72b\tank_only_34.png`, which is present with an mtime in the same minute as the GLB
(2026-11-22 07:43 local). No run log of this script was kept (`findstr STRIPPED` over `logs\*.txt`
and `out\*.log` returns nothing), but its outputs are on disk.

**(3) The derivation is proven by measurement, not by the script existing.**
Scripts: `pipeline\compare_t72b_glbs_2026_11_24.py`, `pipeline\derive_test2_2026_11_24.py`;
outputs: `logs\t72b_derivation_2026_11_24.json`, `logs\t72b_derivation2_2026_11_24.json`,
`logs\compare_t72b_glbs.txt`.

| Test | Result |
|---|---|
| Embedded texture bytes | Both of `t72b_tank_only.glb`'s images are **byte-identical** to `t72b_destroyed.glb`'s: SHA-256 `1722ba24...a0a587f` (1,166,446 B, JPEG) and `b3fd6871...af9075` (421,239 B, JPEG) in both files |
| Material names | identical set `material2`, `blinn1`, `lambert3` in both |
| Bounding box (world, glTF axes) | min `[-5.0001, -0.4479, -2.6660]`, max `[5.8037, 3.0308, 2.8154]` for tank_only; destroyed is identical except min x `-5.5890`, i.e. the destroyed file contains 0.589 units of extra geometry that the cut removed |
| Vertex containment | tank_only has **652,892** unique world-space vertices; using a cKDTree against destroyed's **740,929**, **100%** of tank_only vertices are within 1e-4 units of a destroyed vertex. Median distance **4.4e-5**, p99 **5.4e-5**, max **7.5e-5**, i.e. float32 round-off only. This is a strict geometric subset. |
| Triangle count | tank_only **1,300,098**; destroyed **1,479,562**; delta **179,464** = **12.13%** of the parent removed |
| Exporter identity | tank_only was written by Blender 5.3's glTF exporter, destroyed by Sketchfab's own exporter; a Sketchfab download could not carry the Blender generator string |

Conclusion: `t72b_tank_only.glb` is a locally produced derivative of `t72b_destroyed.glb`, made by
`pipeline\strip_base_z.py`. It is the same work, modified.

## 2.3 Licence that therefore applies

| Field | Value |
|---|---|
| Licence | **CC BY 4.0** (Creative Commons Attribution 4.0 International) |
| Licence URL | https://creativecommons.org/licenses/by/4.0/ |
| Author / rights holder | **3dtomchuk** - https://sketchfab.com/3dtomchuk |
| Original work | "Destroyed Russian tank T-72b" |
| Original page | https://sketchfab.com/3d-models/destroyed-russian-tank-t-72b-246100389e1f49fc9d325473abc04723 |
| Evidence of licence | embedded `asset.extras` block of `t72b_destroyed.glb`, written by Sketchfab's exporter (Sketchfab-13.17.0) from the model page's licence selection |
| Permits reuse | Yes - commercial use, modification and redistribution permitted |
| Permits modification | Yes, but the licence **requires** (a) attribution to 3dtomchuk and (b) an indication that changes were made |
| Meets BRIEF.md tier | Yes - `BRIEF.md` asks for "CC0, then CC-BY". This is CC-BY, the second tier, not the preferred tier. It is allowed, with an obligation. |

Attribution string to use wherever this asset or its LODs are published:

```
"Destroyed Russian tank T-72b" by 3dtomchuk, licensed CC BY 4.0
(https://creativecommons.org/licenses/by/4.0/), source
https://sketchfab.com/3d-models/destroyed-russian-tank-t-72b-246100389e1f49fc9d325473abc04723
- modified: base trimmed, mesh decimated to <N> triangles, UVs rebuilt, normal map baked.
```

The local modification (the 16%-height trim plus every downstream decimation/LOD step) is not an
additional restriction, and CC BY 4.0 permits it. The obligation that travels with it is the
attribution-plus-changes notice above.

## 2.4 What is NOT verified, and who must close it

These are gaps in the acquisition record, not licence uncertainty. A human must supply them before
any publication of the asset or its renders:

1. **How and when `t72b_destroyed.glb` was obtained.** No sidecar, log, script, shell history or
   commit in this work root records a download. `reports\GAPS.md` and `reports\asset.md` state that
   `GET https://api.sketchfab.com/v3/models/{uid}/download` returns
   `401 {"detail":"Authentication credentials were not provided."}` without an OAuth token, so the
   file was supplied by a human session. Only the local mtime, 2026-11-22T13:01:54Z, is known.
   A human must state: the account or token used, the download date, and the download URL
   (`https://api.sketchfab.com/v3/models/246100389e1f49fc9d325473abc04723/download` if the official
   download endpoint was used).
2. **An archived copy of the model page / licence metadata.** The CC BY 4.0 declaration currently
   rests on the file's own embedded extras. There is no saved HTML, no
   `GET /v3/models/246100389e1f49fc9d325473abc04723` JSON, and no Wayback or archive.org snapshot of
   the Sketchfab page on disk. Store one under `assets\license\` so the licence claim does not
   depend on the asset file surviving.

Until item 1 is recorded, the *licence* is verified but the *chain of custody* is not. That
distinction is deliberate: it is not honest to call the licence UNVERIFIED when the licence text,
author and URL are readable in the file and the derivation is proven, and it is not honest to call
the record complete when nobody recorded how the parent arrived.

## 2.5 Reproduction

```
C:\Users\koosh\AppData\Local\Programs\Python\Python311\python.exe pipeline\probe_glb_provenance_2026_11_24.py
C:\Users\koosh\AppData\Local\Programs\Python\Python311\python.exe pipeline\compare_t72b_glbs_2026_11_24.py
C:\Users\koosh\AppData\Local\Programs\Python\Python311\python.exe pipeline\derive_test2_2026_11_24.py
```

## 2.6 Other assets in `assets\sketchfab` (recorded for completeness, not used as the LOD source)

| File | Bytes | Embedded `asset.extras` (verbatim) |
|---|---:|---|
| `military_landvehicle_kit.glb` | 139,575,468 | author `britdawgmasterfunk (https://sketchfab.com/britdawgmasterfunk)`, license `CC-BY-4.0 (http://creativecommons.org/licenses/by/4.0/)`, source `https://sketchfab.com/3d-models/military-landvehicle-kit-12-cc0-91f495435f624d8b97a768f692aa6ce9`, title `Military Landvehicle Kit 1.2 (CC0)` |
| `t72b_destroyed.glb` | 51,916,056 | see 2.2(1) |

**Discrepancy resolved 2026-11-24: CC BY 4.0 governs.** The kit's title says "(CC0)" while its
`license` field says CC-BY-4.0. The full JSON chunk of the GLB was parsed this session
(`pipeline/probe_glb_license_2026_11_24.py`, output `assets/license/military_landvehicle_kit.asset-block.json`).
The file is 139,575,468 bytes, SHA-256
`4d1deec6c365c49cefa309cefbe159449b2acb14e53f6814337bd2d3d881cb`, glTF 2.0, and `asset.extras`
has exactly four keys - `author`, `license`, `source`, `title` - with no other licence record
anywhere in the document. Two independent server-side records agree with the `license` field:

- `https://api.sketchfab.com/v3/models/91f495435f624d8b97a768f692aa6ce9` - HTTP **200**, 7,437 B,
  `Tue, 24 Nov 2026 17:59:07 GMT`, `license` object verbatim:
  `{"uri": "https://api.sketchfab.com/v3/licenses/322a749bcfa841b29dff1e8a1bb74b0b", "label": "CC Attribution", "fullName": "Creative Commons Attribution", "requirements": "Author must be credited. Commercial use is allowed.", "url": "http://creativecommons.org/licenses/by/4.0/", "slug": "by"}`
- `https://sketchfab.com/3d-models/military-landvehicle-kit-12-cc0-91f495435f624d8b97a768f692aa6ce9`
  - HTTP **200**, 106,663 B, `Tue, 24 Nov 2026 17:59:09 GMT`; the rendered licence row reads
  `License: CC Attribution` and links `http://creativecommons.org/licenses/by/4.0/` with
  `itemProp="license"`.

The author's own description explains the title: "CC0 / As sketchfab does not allow you to untick
the Attribution box when uploading this model is sorted as CC-BY. / Free to use in any capacity."
That is an explanation of the mismatch, not a licence grant that overrides the selected one.
Governing value: **CC BY 4.0**, attribution to britdawgmasterfunk. Full capture, hashes and the
verbatim licence strings: `assets/license/military-landvehicle-kit.md`. That file is referenced
only by `out\kit_34.png` / `out\kit_top.png` (layout recon), not by the T72B ladder.

---

# Captured licence evidence - 2026-11-24

Added this session to settle the two DISPUTED rows. Machine-readable licence fields and explicit
licence URLs were treated as decisive; page titles were not trusted. Raw captures, response
headers, fetch times and SHA-256 live in `assets/license/`, with one sidecar per asset.

## Asset A - Thingiverse thing:4650272 "Epic scale Main battle tank"

| Attempt | URL | HTTP | Result |
|---|---|---|---|
| 1 | `https://www.thingiverse.com/thing:4650272` | **200** | 30,830 B HTML. Licence comes from its `application/ld+json` block: `"license":"http://creativecommons.org/licenses/by/4.0/"`, author `JanZizka`. The visible licence selector is **not** in the HTML - the body bails out to client-side rendering. |
| 2 | `https://api.thingiverse.com/things/4650272` | **401** | `{"error":"Unauthorized access. No authentication was provided.","code":401,"type":"NO_TOKEN_PROVIDED"}` - an app token is required. |
| 3 | `https://www.thingiverse.com/oembed?url=...` | 200 | Not an oEmbed endpoint on this site (routed as a username). No licence data. Negative result. |
| 4 | `https://archive.org/wayback/available?url=thingiverse.com/thing:4650272` | 200 | `{"archived_snapshots": {}}` - **no snapshot exists**. |
| 5-6 | Author profiles `/JanZizka` and `/JahnZizka` | **403** | Both spellings 403 to a non-browser fetch; cannot disambiguate. The item page says `JanZizka`. |

Verdict: **CC BY 4.0, attribution required.** Attribution: "Epic scale Main battle tank" by
JanZizka, CC BY 4.0, https://www.thingiverse.com/thing:4650272, changes indicated. Remix caveat and
limits of the capture: `assets/license/thingiverse-4650272.md`.

## Asset B - `military_landvehicle_kit.glb`

Local truth alone settles it. Full embedded `asset.extras` and the two corroborating server records
are quoted in 2.6 above. Verdict: **CC BY 4.0, attribution required.** The "(CC0)" in the title is
contradicted by the machine-readable licence field, the model API and the rendered page, and the
author's description explains the title as a Sketchfab upload-form limitation.

## Hashes

Every capture file and its SHA-256 is listed in the two sidecars (`thingiverse-4650272.md`,
`military-landvehicle-kit.md`). Headline hashes:

| Capture | Bytes | SHA-256 |
|---|---:|---|
| `thingiverse-4650272.page.html` | 30,830 | `724e8c48d5ee236d689730e11d2e883305c1c3def0b48ced2b469f3a9957ca36` |
| `thingiverse-4650272.jsonld.json` | 2,411 | `b835a6d970e651ba5aef325cf63a508b3e4a09362663867ab0272c5469c5032c` |
| `military_landvehicle_kit.asset-block.json` | 618 | `22f569eb943f845f16aaaa25d566e14b085ae56a9e0dbbbc13f23116fae14dd7` |
| `sketchfab-91f495435f624d8b97a768f692aa6ce9.api.json` | 7,437 | `f5c3d1efa3b6519eef786c44e6b635c50d7bda245b01f8117e7c896ffc75156a` |
| `sketchfab-military-landvehicle-kit.page.html` | 106,663 | `cf05d9bc78cfb6b280130af04172b11f78a70500f07b290cd2b5fe3c2a9a4b77` |
