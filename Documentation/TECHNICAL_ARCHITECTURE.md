# TECHNICAL ARCHITECTURE — WAREHOUSE TYCOON

## 1. High-level overview

```
                    ┌─────────────────────────────────────────────┐
                    │                Bootstrap                    │
                    │  (RuntimeInitializeOnLoad — builds all)     │
                    └───────┬───────────────────────┬─────────────┘
                            │                       │
        ┌───────────────────▼──────────┐   ┌────────▼──────────────────┐
        │      Simulation systems      │   │        Presentation       │
        │  GameManager (clock, days)   │   │  WarehouseBuilder (3D)    │
        │  EconomyManager  (KPIs,$)    │   │  UIManager (UGUI from code)│
        │  InventoryManager(lots,ROP)  │   │  CameraController (iso)   │
        │  StorageManager  (slots)     │   │  AudioManager (procedural)│
        │  OrderManager    (FIFO/FEFO) │   │  Toast/Modal/Report layer │
        │  MissionManager  (5 missions)│   └────────┬──────────────────┘
        │  SaveSystem      (JSON)      │            │
        └──────────────┬───────────────┘            │
                       │        GameEvents (static event bus)
                       │◄───────────────────────────┘
        ┌──────────────▼───────────────────────────────────────────┐
        │  World layer                                             │
        │  WarehouseManager (locations + corridor lane graph + BFS)│
        │  ForkliftController (path following + transfers)         │
        │  TruckActor / ConveyorActor / WorkerActor                │
        │  WorldInteractionSystem (click / drag & drop, mission #1)│
        │  PlatformInputManager (Input System → abstract events)   │
        └──────────────────────────────────────────────────────────┘
```

**Key rule:** simulation systems never touch transforms or UGUI directly — they raise
events; presentation subscribes. The world layer is the only bridge.

## 2. Scene strategy

`Assets/Scenes/Main.unity` is intentionally **empty**. `Bootstrap.Init()`
(`[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]`) constructs every object:

1. managers (one GameObject per system, `Instance` in `Awake`, explicit `Initialize()` order)
2. `WarehouseBuilder.Build()` — geometry, lights, actors, `StorageLocation`s, lane graph
3. camera rig + `EventSystem` with `InputSystemUIInputModule`
4. `UIManager.Initialize()` — canvas, HUD, panels, toasts
5. `GameManager.Initialize()` → seed stock → `MissionManager.BeginAt(0)` → intro modal

Benefits: zero fragile scene/prefab GUID references, merge-friendly repo, deterministic
world that matches `Layout.cs` exactly.

## 3. World & navigation

- `Layout.cs` is the single source of truth for the floor plan (bay/aisle/door coordinates).
- `WarehouseManager.BuildLaneGraph()` builds horizontal/vertical **lanes** and their
  junctions; adjacency = geometric intersection. Routes = BFS over lanes, expanded to
  world waypoints (`Route(from, fromLane, to, toLane)`).
- Every `StorageLocation` stores `Access` (open-floor point where a forklift stops) and
  `LaneId` (nearest lane at build time).
- `ForkliftController.Transfer(src, dst)` = drive → raise mast → (validate) → carry
  visual → drive → lower → **commit data** (`InventoryManager.MoveLocation`) → refresh visuals.
- Data/visual sync rule: **lots live only in `InventoryManager`**; `StorageLocation.RefreshVisual()`
  re-renders from lots after every mutation.

## 4. Input architecture

`PlatformInputManager` polls `Mouse / Keyboard / Touchscreen` (Input System) and raises:

```
PointerPressed/Released/Moved/Dragged · ScrollDelta · PanDelta · PinchDelta · KeyPressed
```

- `UIBlocker` (IPointerEnter/Exit) sets `OverUI`; world interactions bail out.
- Touch presses are **deferred one frame** so UGUI has processed the pointer (no click-through).
- Camera: scroll/pinch zoom, right-drag/two-finger pan, Q/E yaw, F follow.
- Adding a new platform = extend this one class.

## 5. Persian RTL pipeline

1. `PersianText.Shape()` — contextual forms (isolated/final/initial/medial) via Unicode
   Presentation Forms-B tables, combining marks glued to base letters.
2. `PersianText.Reorder()` — run-based visual reordering (RTL runs reversed, LTR runs
   and digits preserved) so Unity's LTR layout engine draws correctly.
3. `PersianText.DetectMode(font)` — probes the font for `U+FE8D`-class glyphs; degrades
   to reorder-only or plain text if the active font lacks them.
4. UI always renders through `UIFactory.Wrap()`; digits converted on demand.

Font: **Vazirmatn** (SIL OFL) shipped in `Assets/Resources/Fonts/`.

## 6. Save format

`Application.persistentDataPath/warehouse_tycoon_save.json` via `JsonUtility`:

```
day, dayTime, money, missionIndex, objectives, lots[], pendingPOs[],
orders[], accuracy counters, travel stats, quality/language/sound prefs
```

`SaveSystem.LoadGame()` rehydrates systems then calls `MissionManager.BeginAt(savedIndex)`
which rebuilds objectives from live state (resume-safe guards for trucks/cargo/orders).

## 7. Quality & performance

`UIManager.ApplyQuality(level)`:

| | renderScale | shadowDistance | MSAA | interior lights | target FPS |
|---|---|---|---|---|---|
| Low | 0.70 | 22 | off | off | 30 |
| Medium | 0.85 | 50 | 2× | on | 60 |
| High | 1.00 | 85 | 4× | on | 60 |

Plus: shared cached materials (`WorldMaterials`), static batching-friendly geometry,
SRP Batcher-compatible URP shaders, procedural 512² textures (no texture streaming cost),
choice of ARMv7+ARM64 IL2CPP for Android.

## 8. Editor & CI

- `Assets/Editor/ProjectSetup.cs` — `[InitializeOnLoad]`: Linear color space, URP asset
  creation (`UniversalRenderPipelineAsset.Create`), scene registration. Menu:
  `Warehouse Tycoon → Setup Project`.
- `Assets/Editor/BuildScript.cs` — `BuildWindows()` / `BuildAndroid()` entry points for
  game-ci; reads `GIT_TAG`, `GITHUB_RUN_NUMBER`, `ANDROID_KEYSTORE_*` from env only.
  Zips the Windows build; Android builds APK by default and AAB when `ANDROID_BUILD_AAB=1`.

## 9. Extension points

| To add… | Do this |
|---|---|
| New SKU | one line in `ItemCatalog.Build()` |
| New mission | `MissionManager` switch + objectives + actions |
| New KPI | compute in `EconomyManager.Publish()` → HUD chip |
| New building zone | `Layout.cs` + `WarehouseBuilder` + lane entry |
| New platform | `PlatformInputManager` only |
| Real art | export FBX → replace primitive spawns in `WarehouseBuilder` (see ASSET_LICENSES.md) |
