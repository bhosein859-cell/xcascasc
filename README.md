# WAREHOUSE TYCOON 🏭

<div dir="rtl">

** BUILD IT. ORGANIZE IT. MASTER IT. **

بازی سه‌بعدی مدیریت انبار و کسب‌وکار (Tycoon) با رویکرد آموزش دانشگاهی — ساخته‌شده با **Unity 6 LTS + URP** برای ویندوز و اندروید.

</div>

---

## English

**Warehouse Tycoon** is a premium isometric 3D warehouse-management simulation with an
educational layer: five guided missions teach Receiving, ABC Layout, Inventory (ROP/EOQ),
Picking (FIFO/FEFO) and Packing & Dispatch — each decision followed by bilingual
scientific feedback (English term + Persian equivalent + reason + management tip).

| | |
|---|---|
| Engine | Unity 6 LTS (`6000.0.32f1` or newer) + Universal Render Pipeline |
| Language | C# (`.NET` standard 2.1), modular architecture |
| Platforms | Windows 10/11 (x86_64) · Android (ARM64 + ARMv7, IL2CPP) |
| Input | Unity **Input System** — mouse/keyboard + full touch (pinch, pan, drag) |
| UI | Persian RTL (real shaping via presentation forms) + English terms, runtime-built UGUI |
| Save | Local JSON (`Application.persistentDataPath`) — no server needed |
| CI | GitHub Actions ×3 (Windows / Android / Build All) via game-ci |

## 🇮🇷 فارسی

این پروژه یک **پروژه Unity واقعی** است — نه وب‌اپ، نه HTML:

- محیط سه‌بعدی ایزومتریک کامل با قفسه، سردخانه، بارانداز، لیفتراک متحرک، کامیون، نوار نقاله و کارگران
- ۵ مأموریت آموزشی تعاملی با سیستم امتیازدهی و گزارش تحلیلی پایانی
- رابط کاربری فارسی RTL با شکل‌دهی واقعی حروف (Freetype shaping + فونت Vazirmatn مجوز OFL)
- کنترل ماوس/کیبورد ویندوز و لمس اندروید (Pinch-Zoom، Drag & Drop با انگشت)
- سه Workflow آمادهٔ GitHub Actions برای ساخت خودکار Windows و Android

---

## 📁 Repository structure

```
warehouse-tycoon/
├── Assets/
│   ├── Editor/               # Project setup (URP) + CI build entry points
│   ├── Resources/Fonts/      # Vazirmatn (OFL) + license
│   ├── Scenes/               # Main.unity (empty — world is built procedurally)
│   └── Scripts/
│       ├── Audio/            # procedural SFX
│       ├── Core/             # Bootstrap, GameManager, events, config
│       ├── Economy/          # KPIs, costs, revenue, grading
│       ├── Education/        # formulas, feedback, Persian RTL engine
│       ├── Input/            # PlatformInputManager (Input System)
│       ├── Inventory/        # items, lots, ROP/EOQ, storage metrics
│       ├── Logistics/        # orders, FIFO/FEFO picking
│       ├── Missions/         # 5 missions + scoring
│       ├── SaveSystem/       # JSON save/load
│       ├── UI/               # theme, factory, HUD, modals, reports
│       └── Warehouse/        # builder, router, forklift, trucks, actors
├── .github/workflows/        # build-windows.yml · build-android.yml · build-all.yml
├── Documentation/            # design · architecture · build guide · licenses
├── Packages/manifest.json    # URP + Input System + uGUI
└── ProjectSettings/
```

## 🚀 Quick start (local)

1. Install **Unity Hub** → Unity **6000.0.32f1** (or any 6000.0 LTS) with *Windows Build Support* and *Android Build Support (+SDK/NDK/JDK)* modules.
2. `git clone <your-repo-url> warehouse-tycoon` (run `git lfs install` first if you use LFS).
3. Open the folder in Unity Hub. On first open the editor auto-configures **URP + Linear color space + Build Settings** (menu: `Warehouse Tycoon → Setup Project`).
4. Press **Play** — the whole warehouse, UI and missions are generated at runtime.
5. Builds: menu `Warehouse Tycoon` docs → see [`Documentation/BUILD_GUIDE.md`](Documentation/BUILD_GUIDE.md), or push to GitHub and run the Actions workflows.

## 🎮 Controls

| Windows | Android |
|---|---|
| Wheel = zoom · Right-drag = pan | Pinch = zoom · Two-finger drag = pan |
| Click = select · Click destination = move | Tap = select · Tap destination = move |
| **Drag** a pallet to another slot | **Drag** with finger (true drag & drop) |
| Q/E rotate camera · F follow forklift | On-screen action buttons |
| I stock panel · F5 save · Esc pause · 1/2/4 speed | HUD speed & pause buttons |

## 📜 Missions

1. **M01 Receiving & Inspection** — unload truck, QC inspection, register GRN
2. **M02 Layout & ABC** — drag & drop pallets, ABC quiz, golden-zone evaluation
3. **M03 Inventory Management** — compute ROP, place PO (EOQ), avoid stockout
4. **M04 Picking FEFO/FIFO** — pick the *correct batch*, forklift delivery
5. **M05 Packing & Dispatch** — final QC, right-size box, load & ship → final report

## 🔐 CI secrets

| Secret | Purpose |
|---|---|
| `UNITY_LICENSE` | Unity activation `.ulf` contents (game-ci activation guide) |
| `UNITY_EMAIL` / `UNITY_PASSWORD` / `UNITY_SERIAL` | optional Pro/Plus license route |
| `ANDROID_KEYSTORE_BASE64` | `base64 -i release.keystore` — **never commit the keystore** |
| `ANDROID_KEYSTORE_PASS`, `ANDROID_KEY_ALIAS`, `ANDROID_KEY_PASS` | signing credentials |

See [`Documentation/BUILD_GUIDE.md`](Documentation/BUILD_GUIDE.md) for step-by-step CI setup.

## 📖 Documentation

- [Game Design (missions, formulas, KPIs)](Documentation/GAME_DESIGN.md)
- [Technical Architecture](Documentation/TECHNICAL_ARCHITECTURE.md)
- [Build Guide (local + CI)](Documentation/BUILD_GUIDE.md)
- [Asset licenses](Documentation/ASSET_LICENSES.md)
- [Contributing](Documentation/CONTRIBUTING.md)

## ⚠️ Honest status of assets

All 3D geometry (warehouse shell, racks, forklift, trucks, conveyor, props) is
**generated procedurally from primitives with URP PBR materials at runtime** — there are
no binary art files in this repository. These are **prototype-quality placeholders** by
design; replacing them with licensed DCC models (FBX) is the documented next step in
[`Documentation/ASSET_LICENSES.md`](Documentation/ASSET_LICENSES.md). No asset of unknown
license is included.

## License

Code: MIT · Font: SIL OFL 1.1 (Vazirmatn).
