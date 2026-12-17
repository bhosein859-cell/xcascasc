# ASSET LICENSES — WAREHOUSE TYCOON

Every asset in this repository is accounted for below. **No asset of unknown or
commercially-restricted license is included.**

## 1. Code-generated content (MIT — this repository)

The following are produced at runtime by the project's own source code and are covered by
the MIT license of the repo:

| Asset | Source |
|---|---|
| Warehouse shell, walls, docks, trusses, floor markings | `WarehouseBuilder.cs` |
| Racks, pallets, box stacks, cold room, shelves, tables | `WarehouseBuilder.cs`, `StorageLocation.cs` |
| Forklift, trucks, trailers, containers, conveyor, workers, props | `WarehouseBuilder.cs`, `Actors.cs` |
| Procedural textures (concrete, asphalt, belt) | `WorldMaterials.cs` |
| UI sprites (rounded rect, circle) | `Theme.cs` |
| All sound effects (tones, sweeps, arpeggios) | `AudioManager.cs` |
| Materials (URP Lit instances) | `WorldMaterials.cs` |

**Honest status:** these are *prototype-quality procedural placeholders*. They read as a
real industrial DC (isometric depth, PBR materials, dynamic shadows, animated actors) but
they are **not** sculpted artist models. Replacing them with licensed DCC assets is the
planned production step (see §4).

## 2. Fonts

| Asset | License | File |
|---|---|---|
| Vazirmatn (Regular, Bold) | SIL Open Font License 1.1 | `Assets/Resources/Fonts/Vazirmatn-*.ttf` + `OFL-Vazirmatn.txt` |
| Source | https://github.com/rastikerdar/vazirmatn | © 2015 The Vazirmatn Project Authors |

OFL allows commercial use, embedding and redistribution with the license text — which ships
next to the font files.

## 3. Engine & packages

| Dependency | License |
|---|---|
| Unity Editor 6 LTS | Unity Editor License (free Personal tier sufficient) |
| Universal Render Pipeline, Input System, uGUI (com.unity.*) | Unity Companion License |
| game-ci/unity-builder (CI) | MIT |

## 4. Adding real 3D models later (checklist)

Preferred sources, in order:

1. **Commissioned / in-house models** — cleanest.
2. **Marketplace assets with clear runtime licenses** (Unity Asset Store standard EULA,
   Synty, Kay Lousberg, Kenney — CC0/CC-BY).
3. **CC0 / CC-BY libraries**: Kenney.nl, Quaternius, Poly Haven (CC0), OpenGameArt.
4. Anything else → record here *before* committing:

```
| model | author | source URL | license | file path |
```

Workflow: export FBX → `Assets/Art/Models/` → enable Git LFS for `*.fbx` (already
configured in `.gitattributes`) → swap primitive spawns in `WarehouseBuilder` for
`Instantiate(prefab)`.

## 5. Trademarks

"WAREHOUSE TYCOON" is the project title of this repository; no third-party trademarks are
used. The game is not affiliated with any real logistics company.
