# Space Colony: Blender (A) → Unity/VRChat (B) Boundary Specification v0.2

Date context: December 2026. Targets given: Unity 2022.3.22f1, VRChat Worlds SDK 3.10.x.
Evidence tags: **[D]** documented (primary docs), **[C]** community practice, **[J]** design judgement in this report.
All web reading 2026-12-10 via search index + one opened VRChat page; nothing was tested in a live Unity/Blender install — see §9 unverifiable items.

## 1. Verdict and spec summary

**[J] Ship one package per generation: `colony.fbx` + `colony.colony.json` (sidecar) + external textures folder (may be empty) + `validation-a.json` (A's self-report).** FBX is primary; JSON is the semantic authority; in-model naming is redundant cross-check, not the sole carrier.

| Item | v0.2 rule |
|---|---|
| Format | Binary FBX (Blender exporter), one file, modular mesh objects inside |
| Units | 1 unit = 1 m everywhere; Blender Metric, Unit Scale 1.0 |
| Frame (sidecar + Unity) | Unity frame: Y-up, left-handed, forward +Z, positions metres, quaternions `[x,y,z,w]` |
| Root origin | Bottom deck centre (0,0,0). Torus axis +Z, ring in XY, centre (0,R,0), R = outer radius minus tube radius |
| Acceptance invariant | Imported root: rotation (0,0,0), scale (1,1,1); bounds & marker positions match sidecar within tolerance |
| Semantics | Sidecar JSON and named FBX meshes/empties. Box colliders exist only in JSON until scene assembly |
| Colliders | Explicit proxies: primitive approximations preferred; simplified concave mesh only for walkable floors; never render mesh as-is by default |
| Interior | Separate interior shell, normals facing occupied volume, single-sided materials |
| Budgets (prototype) | ≤150k tris total, ≤64 renderers, ≤16 material slots, ≤8 materials [J, under Quest guidance §2] |
| Validation | Both sides emit expected-vs-measured JSON, non-zero exit / red report on failure |

Alternatives rejected: glTF/glb primary (§2, revisit triggers listed); OBJ (no hierarchy/material fidelity); .blend direct import (requires Blender on B's machine, opaque conversion [C]); semantics only in names/extras (fragile, §4); single mega-mesh (§3); mesh-collider-everything (§4).

## 2. Format choice: FBX vs glTF/glb

### Documented facts
- **[D]** Unity natively imports FBX/.dae/.3ds/.dxf/.obj; glTF is **not** in the built-in pipeline. Unity's official glTF route is the glTFast package `com.unity.cloud.gltfast` (editor + runtime import/export, glTF 2.0, built-in pipeline supported; docs at 6.9.1, requires Unity ≥2021.3 in recent versions) — so glTF adds a package dependency to a VRChat/VPM-managed project.
- **[D]** Unity physics expects 1 unit = 1 m; FBX default import scale factor historically 0.01 (cm convention), controlled by ModelImporter Scale Factor / Convert Units / Bake Axis Conversion.
- **[D]** glTF 2.0 is right-handed, +Y up, metres, `doubleSided` material flag (default false = backface culled), and every object may carry `extras`. Blender's glTF exporter: Principled BSDF/unlit materials, punctual lights, custom properties → `extras`, UVs/normals/tangents/vertex colours toggles, +Y-up export. Discontinuous UVs/flat shading split vertices (higher counts).
- **[D]** Blender FBX exporter: axis Forward/Up mapping (Blender Y-forward/Z-up; `-Z Forward, Y Up` for Y-up targets), Apply Unit, Apply Transform (bakes location/rotation/scale into mesh, world-space vertices), smoothing, tangents (`use_tspace`), path mode/embed textures. FBX material support is a fixed pipeline — Blender node shading is approximated, not transferred.
- **[D]** Unity auto-creates LODGroup from FBX meshes named `Name_LOD0/_LOD1/...` in one file. No equivalent documented glTFast LOD-naming behaviour found.
- **[D]** Lightmap UVs must be in Mesh.uv2 (a.k.a. UV1); Unity can generate them on model import (Generate Lightmap UVs → uv2) or accept authored ones in [0,1]². This is a ModelImporter (FBX) feature; glTFast lightmap-UV generation was not verified.

### Pitfalls
- **Axis/scale folklore conflict [C]:** Community Blender→Unity recipes disagree: `Apply Scalings: FBX All` vs `FBX Units Scale`, Apply Transform on vs off, Unity Bake Axis Conversion on vs off, even exporting Z-up and letting Unity convert. Each pairing can work; mixing pairings yields Rotation X=-90, Scale 100/0.01, or mirrored facing. **[J] Therefore the spec pins the *result* (invariant in §1 + golden test §7), and requires A to record exact exporter kwargs in provenance; the first A↔B spike locks one pairing and freezes it in spec v0.2.**
- Materials use linear RGB, an unlit shader and vertex AO. External PNG paths are relative. No embedded textures.
- Import normals and UV0. Disable tangent and lightmap UV generation for this unlit workflow.
- **VRChat constraints:** No documented VRChat restriction on FBX models per se; constraints are scene-level (descriptor, layers, size/perf). **[D/C]** Android/Quest: 100 MB compressed world hard limit; ~250k triangles/world recommended budget (guidance, not upload limit); textures ≲1K advised. **Worlds have no avatar-style Performance Rank** — ranks/thresholds found are avatar metrics; do not apply them to the world. PC: no documented polygon upload limit; budget from profiling [C: ~500k–1M workable, draw calls matter more].
- **glTF in VRChat build:** Editor-imported glTFast assets would presumably bake into the world bundle like any asset, and runtime `GltfAsset` loading must **not** be used (no runtime file loading model for uploaded worlds; also unnecessary). But VPM package compatibility, SDK validator behaviour, and material/shader conversion (built-in pipeline) are **unverified** — an avoidable risk when FBX needs none of it.

### Recommendation and reversal triggers
**[J] FBX primary.** Reasons: native import + ModelImporter/AssetPostprocessor automation, LOD naming, lightmap-UV generation, zero extra packages in a version-pinned VRChat project, every VRChat tutorial/validator assumption. glTF is technically cleaner (metres/Y-up by spec, extras, single-file GLB, open validation tooling) and A **should also emit `colony.glb` as a non-authoritative preview/QA artifact** if cheap — it enables browser viewing and independent geometry checks.
Reverse if: (a) VRChat/Unity ships native glTF import in the pinned SDK line (note: Unity 6 SDK beta reported Nov 2026 [C], production still 2022.3.22f1 — re-evaluate at migration); (b) FBX axis/scale golden test cannot be made stable across Blender versions; (c) B needs web/non-Unity consumers as first-class; (d) extras-based semantics prove necessary because sidecar desync occurs in practice.

## 3. Geometry conventions

- COLONY_ROOT is at the bottom deck centre. Gravity points down the Unity Y axis throughout. The shell extends below the deck by the tube radius.
- One FBX contains modular meshes such as MOD_DECK_00 and INT_HULL_00.
- **Pivots/transforms [J]:** Each module origin at its local floor centre or structural axis point (declared per module in sidecar); object scale must be (1,1,1), no negative scale (breaks normals/collider Read-Write requirements [D]), rotation allowed only where structurally meaningful (torus segments) and mirrored in sidecar. Prefer baked world-space vertices + identity transforms for static shells if pivot meaning is not needed — but choose per object class and validate; do not mix silently.
- **Axes:** Blender Z-up authoring; exported file + Unity Y-up. Facing convention: module "forward" (door/entry direction) = Unity +Z after import; verified by asymmetric golden marker (§7), not by trusting exporter labels.
- **Interior surfaces [J]:** Walking inside a cylinder/torus means the visible surface is the inside of the shell: author interior shell as its own mesh with normals pointing **into the occupied volume** (toward axis/floor), single-sided material. Exterior shell normals outward. Double-sided material only for thin partitions/railings: it doubles fragment cost, back-face lighting normals are wrong-ish, and it masks missing geometry. Backface culling is default in Unity/glTF (`doubleSided:false`) [D], so a wrongly-wound interior is invisible from inside — validator must check normal-vs-centroid sign for shells (§7). Collider faces are one-sided in Unity [D]: floor collider winding must face up into the room or players fall through from above.
- **Budgets [J]:** Prototype ≤150k tris (Quest-safe with avatar headroom), ≤64 renderers, ≤16 material slots, textures ≤1024 (Quest) / ≤2048 (PC). Per-module tri counts in sidecar; B reports totals. Cylinder segment counts are the main lever: declare radial segments per habitat in provenance.
- **LOD [J]:** None in v0.2 for interior (always near); exterior shell may add `_LOD1` later using Unity's FBX naming [D]. Do not emit LODs until profiling shows exterior cost.
- **Static assumption [J]:** All colony geometry static (Static flags: Batching/occlusion/lightmap as B decides); no skinned/animated meshes; rotating-colony fiction is conveyed by design/lighting, not actual rotating colliders (see open questions).

## 4. Semantic data and carriers

IDs are globally unique full names with uppercase letters, digits and underscores. Match imported transforms directly by ID. Use metres and unit quaternions in [x,y,z,w] order. The JSON position and rotation determine the final spawn transform.

The generator supplies two spawns around y=0.1 m. Require at least two within model bounds and 0 ≤ y ≤ 0.5 m. Confirm the actual floor and clearance in Unity. Set and report Sequential in array order. Derive respawnHeightY = bounds.min[1] − 10 m. Require strict clearance below the lowest floor minus 5 m, using deck y=0 during parsing and measured walkable colliders in Unity.

## 5. Sidecar v0.2

Use UTF-8 beside the model. See [standard](../tests/fixtures/valid/valid-01-torus-standard.json) and [golden](../tests/fixtures/valid/golden.colony.json). Fixture hashes are placeholders for parser tests. Verify the actual FBX digest on import.

| Required field | Content |
|---|---|
| schema, schemaVersion | space-colony-boundary, 0.2.0. Warn for later 0.x minors and reject other majors. Ignore unknown top-level keys. |
| modelFile, modelSha256 | colony.fbx or golden.fbx, lowercase SHA-256 |
| root, gravityMode | COLONY_ROOT, unity-down |
| generation | generator, version, blenderVersion, seed, parameters, exporter (FBX options) |
| modules | id (MOD_/EXT_/INT_), position, material referencing a MAT_ id, triangles |
| colliders | COL_ id, type box with center, positive size and rotation, or type mesh with position, walkable and triangles. Static floor proxies only, ≤2000 triangles each and ≤20000 total. |
| zones, markers | ZONE_ or MARK_ id and position |
| spawns | SPAWN_ id, position, rotation |
| materials | MAT_ id, color (RGB 0–1), shader unlit, vertexColor AO, doubleSided boolean |
| textures | External PNG paths, currently empty. No per-material binding specified. |
| expected | objects, triangles, renderers, slots, materials, colliderTriangles, largestProxy |
| bounds | min and max XYZ triples |

Golden files carry at least five markers and may omit all gameplay entries by supplying empty arrays. Schema acceptance is separate from the fixed Unity marker checks. Blender commit 8282f06 emits MARK_FIN at (0,0.5,0.75) and lacks MARK_P. The existing Unity reference requires (0,0.5,1.5) and MARK_P. Record the mismatch during integration and retain the reference until reconciled.

## 6. Unity-side automation (Project B)

Automatable [D mechanisms; J assembly]:
- **AssetPostprocessor** (`OnPreprocessModel` controls ModelImporter settings in code [D]; bump `GetVersion` when logic changes): scope by path (`Assets/Colony/Imported/`), set scale/convert-units/bake-axis per frozen pairing, normals=import, tangents per §2, Generate Lightmap UVs off, material import mode + remapping via `OnAssignMaterialModel`/`OnPostprocessMaterial`, import lights/cameras/animation/blendshapes off, Read/Write off unless collider needs it.
- **Scene builder Editor script** (menu item + `-batchmode` entry): read sidecar, instantiate FBX prefab, create colliders from JSON/`COL_` proxies (strip renderers), create spawn Transforms, find-or-create VRCWorld/`VRC_SceneDescriptor` and set Spawns array, spawn order/orientation, respawn height [descriptor fields documented [D]; setting them via script is ordinary component field assignment — but exact C# field names in SDK 3.10.x are unverified, §9], assign layers (Environment/Default for static geometry; custom layers only 22–30, built-in layer changes are overridden on upload [D/C]), static flags, zone empties.
- **Validation report** (§7) as Editor window + JSON file + console errors.

Manual / hard limits [C/J]: SDK control-panel login, Build & Test/Publish, world name/description/image/capacity, Blueprint ID handling (empty = new world, present = overwrite — dangerous to automate blindly), Community Labs submission, lightmap bake quality judgement, occlusion bake, final in-headset test. B must never script around account/upload steps. Also: descriptor exactly one per scene [D/C]; PipelineManager auto-added with descriptor [C].

## 7. Validation checklists (fail loudly, expected vs measured)

**A (headless Blender, `blender --background --python`, exit non-zero on fail):**
1. Units Metric/1.0; every exported object scale (1,1,1), no negative scale; names match regex & sidecar IDs 1:1 (modules, `COL_`, `SPAWN_`, materials).
2. Bounds vs sidecar (±0.01 m); tri/renderer/material counts vs `expected`; per-module budgets.
3. Manifoldness report per shell (non-manifold edge count; warn vs fail per object class — interior shells may be open at doorways), degenerate faces = 0, normal-sign check: interior shell normals toward zone centre, exterior away, floor colliders up-facing.
4. UV0 present on render meshes; no n-gons >4 after triangulation check; spawn empties above a walkable collider (raycast down in Blender, hit within 0.5 m), headroom ≥2 m.
5. Files present + hashes; sidecar schema-valid (JSON Schema file ships with spec); provenance complete incl. exporter kwargs & seed. Emit `validation-a.json`.
6. **Golden marker:** asymmetric test object (1 m cube + forward fin + red/green/blue axis tips) exported in a separate `golden.fbx`+JSON with known Unity-frame bounds/positions — B's import must reproduce them; this is the axis/scale contract test.

**B (Unity Editor script, report JSON + red console on fail):**
1. Sidecar schema/version/hash match FBX; imported root rotation/scale identity; world bounds vs sidecar (±0.02 m); golden test pass.
2. Counts: tris/renderers/material slots/collider tris vs `expected` (±1% tris — importer welding may shift vertex counts, not tris) and vs budgets (§3).
3. Every sidecar ID resolved exactly once in scene; no orphan `COL_` renderers visible; materials all remapped (no default/missing/pink).
4. Spawn: raycast down hits walkable collider within 0.5 m; capsule clearance (r=0.35 m, h=1.7 m) free; respawn Y < lowest floor −5 m; exactly one SceneDescriptor, spawns assigned.
5. Verify walkable floors at spawn points. Zone pivots carry no area for grid coverage. Audit static concave colliders and reserved layers.
6. Perf snapshot: draw-call estimate (renderer×material slots), texture memory estimate, Android size projection vs 100 MB if Quest targeted.

## 8. Prior art worth borrowing

- **Unreal FBX collision naming** `UCX_/UBX_/USP_/UCP_<MeshName>_##` [D]: prefix-as-semantics, exact-name binding, numeric suffixes — borrowed as `COL_` + IDs, but JSON removes exact-name fragility.
- **Godot import suffixes** `-col/-convcol/-colonly/-navmesh/-occ` [D]: proof name-hints work across formats; also its `.import` sidecar precedent (engine-owned, not author-owned — ours is author-owned JSON, deliberately).
- **Unity `_LOD0` naming** [D]: native, use as-is later.
- **glTF `extras` + Blender custom properties** [D], **KHR_xmp_json_ld** (ratified; provenance/attribution metadata, explicitly not runtime behaviour [D]): model for provenance fields; XMP itself overkill for v0.2, revisit for GLB preview.
- **glTFast add-on API for extras** [D]: if glTF ever primary, semantics could move in-file.
- Community Blender→Unity FBX recipes and VRChat world guides [C]: useful checklists, contradictory on exporter pairing — hence golden test. No directly reusable Blender→VRChat procedural interchange spec found; this spec is mostly assembly of the above.

## 9. Open questions and unverifiable items

Current scope is PC, interior, static geometry, unity-down gravity and unlit vertex AO. Radial gravity, baking and mobile support are outside this revision.

Unverifiable from web alone (flagged, need spike in real installs): exact Blender FBX kwargs + Unity ModelImporter pairing yielding identity root in pinned versions; glTFast + VPM/VRChat validator compatibility and its lightmap-UV/material conversion; `VRC_SceneDescriptor` C# field names/accessibility in SDK 3.10.x and whether scripted setup survives SDK build validation; current SDK patch (3.10.4 worlds reported [C]) and Unity 6 SDK beta timeline; FBX empty/transform fidelity for rotated torus modules. First joint task for A+B: golden-marker spike, freeze pairing + field names into spec v0.2.

## Sources (read 2026-12-10, index unless noted)
- Unity Model tab / scale / Bake Axis: https://docs.unity.com/en-us/engine/6000.0/manual/assets-and-media/asset-types/models/importing/fbximporter-model
- Unity glTFast docs: https://docs.unity3d.com/Packages/com.unity.cloud.gltfast@6.9/manual/index.html ; features/extras: https://docs.unity3d.com/Packages/com.unity.cloud.gltfast@6.4/manual/features.html
- Blender FBX manual: https://docs.blender.org/manual/sr/latest/addons/import_export/scene_fbx.html
- Blender glTF manual (extras/materials): https://docs.blender.org/manual/fi/3.2/addons/import_export/scene_gltf2.html
- VRChat Scene Descriptor (opened): https://creators.vrchat.com/worlds/components/vrc_scenedescriptor
- VRChat Android optimisation (via community citations): https://creators.vrchat.com/platforms/android/quest-content-optimization
- Unity MeshCollider: https://docs.unity.cn/2017.1/Documentation/Manual/class-MeshCollider.html ; collider cost: https://docs.unity.com/en-us/engine/6000.3/manual/physics-section/physics-overview/physics-optimization/cpu/collider-types
- Unity lightmap UVs: https://docs.unity.com/en-us/engine/6000.0/manual/lighting-overview/direct-and-indirect-lighting/lightmapping/lighting-gi-uvs/generating-lightmapping-uvs
- Unity LOD import naming: https://docs.Unity3d.com/2018.4/Documentation/Manual/importing-lod-meshes.html
- Unity AssetPostprocessor: https://docs.unity.com/en-us/engine/6000.0/script-reference/unityeditor/assetpostprocessor/onpreprocessmodel
- Unreal UCX naming: https://docs.unrealengine.com/udk/Three/FBXStaticMeshPipeline.html#Collision
- Godot suffixes: https://docs.godotengine.org/en/4.2/tutorials/assets_pipeline/importing_3d_scenes/node_type_customization.html
- KHR_xmp_json_ld: https://github.com/KhronosGroup/glTF/blob/main/extensions/2.0/Khronos/KHR_xmp_json_ld/README.md
- Community: Blender→Unity FBX recipes https://devforgeunity.com/blender-to-unity-fbx-export-settings/ ; VRChat perf/layers/upload https://vrcreators.net/docs/vrchat/world-optimization-checklist , https://vrcreators.net/docs/vrchat/unity-layers-in-vrchat , https://vrcreators.net/docs/vrchat/how-to-upload-a-world-in-vrchat ; SDK versions https://wiki.vrchat.com/wiki/VRChat_SDK
