# BUILD GUIDE — WAREHOUSE TYCOON

How to build the game locally (Windows / Android) and how the GitHub Actions pipelines work.

---

## 1. Prerequisites

| Tool | Version / notes |
|---|---|
| Unity Hub | latest |
| Unity Editor | **6000.0.32f1** (any 6000.0 LTS works — project upgrades automatically) |
| Windows module | *Windows Build Support (Mono2x + IL2CPP)* |
| Android module | *Android Build Support + OpenJDK + Android SDK & NDK* |
| Git + Git LFS | `git lfs install` before cloning |
| (CI) GitHub repo | public repo → free Unity Personal license via game-ci |

---

## 2. Local builds

### 2.1 Open the project
1. `git clone <repo-url> warehouse-tycoon && cd warehouse-tycoon`
2. Unity Hub → **Add** → select the `warehouse-tycoon` folder → open with 6000.0.x.
3. First open runs `ProjectSetup` automatically (URP asset + Linear + Build Settings).
   Verify via menu **Warehouse Tycoon → Setup Project (URP + Scenes)** (safe to re-run).
4. Press **Play** in `Assets/Scenes/Main.unity`.

### 2.2 Windows (Editor menu)
- **File → Build Settings → Platform: Windows → Switch Platform → Build**
- Output: `Builds/Windows/WarehouseTycoon.exe` (+ `_Data` folder — ship the whole folder).
- Command line (batchmode):

```bash
Unity -batchmode -quit -projectPath . \
  -executeMethod WarehouseTycoon.EditorTools.BuildScript.BuildWindows \
  -logFile build-windows.log
```

### 2.3 Android (Editor menu)
1. **Edit → Project Settings → Player → Android** — already set:
   IL2CPP, ARMv7+ARM64, min SDK 23, package `com.warehousetycoon.studio`.
2. **File → Build Settings → Android → Build** (APK) or **Build App Bundle (AAB)**.
3. Signing for release: **Player → Publishing Settings → keystore** — *or* use env vars
   (same as CI): `ANDROID_KEYSTORE_PATH/PASS/ALIAS/ALIAS_PASS`.
4. Test install: `adb install Builds/Android/WarehouseTycoon.apk`

```bash
# APK
Unity -batchmode -quit -projectPath . \
  -executeMethod WarehouseTycoon.EditorTools.BuildScript.BuildAndroid \
  -logFile build-android.log
# AAB
ANDROID_BUILD_AAB=1 Unity -batchmode -quit -projectPath . \
  -executeMethod WarehouseTycoon.EditorTools.BuildScript.BuildAndroid \
  -logFile build-aab.log
```

---

## 3. GitHub Actions CI/CD

Three workflows live in `.github/workflows/`:

| Workflow | Trigger | Output |
|---|---|---|
| `build-windows.yml` | push to `main`, manual, reusable | `WarehouseTycoon-Windows-*.zip` artifact |
| `build-android.yml` | push to `main`, manual (+`aab` input), reusable | APK always; AAB on tags/manual |
| `build-all.yml` | manual, tags, **release published** | both platforms in one run |

All use [game-ci/unity-builder@v4](https://game.ci/docs/github/builder) with **custom
build methods** (`BuildScript.BuildWindows/BuildAndroid`), Ubuntu docker images, and a
cached `Library/` folder for speed.

### 3.1 Activate Unity for CI (once)

**Personal (free) license — recommended:**
1. Follow game-ci's activation guide: https://game.ci/docs/github/activation
   (activate a free personal license locally via **Unity Hub → Preferences → Licenses → Add** to generate a `.ulf` file).
2. Repo → **Settings → Secrets and variables → Actions → New repository secret**:
   - `UNITY_LICENSE` = *entire contents* of the `.ulf` file.
   - `UNITY_EMAIL` = your Unity account email.
   - `UNITY_PASSWORD` = your Unity account password.

**Plus/Pro:** add `UNITY_EMAIL`, `UNITY_PASSWORD`, `UNITY_SERIAL` instead.

> Never commit `.ulf` files or passwords — `.gitignore` already blocks `*.ulf`.

### 3.2 Android signing secrets

```bash
base64 -i release.keystore | pbcopy   # macOS
base64 -w0 release.keystore           # Linux
```
Add secrets:
- `ANDROID_KEYSTORE_BASE64`
- `ANDROID_KEYSTORE_PASS`
- `ANDROID_KEY_ALIAS`
- `ANDROID_KEY_PASS`

The workflow decodes the keystore temporarily into `.ci-release.keystore` inside the
workspace (so the GameCI Docker container can access it; `*.keystore` is gitignored) and
removes it in an `if: always()` cleanup step. **The keystore itself never enters the repo.**
If the secret is missing, the build still succeeds with debug signing (warning emitted).

### 3.3 Versioning

- `GIT_TAG` env ← git tag name (`v1.2.3` → bundle version `1.2.3`)
- `GITHUB_RUN_NUMBER` → Android `versionCode`
- Untagged runs → version `0.1.0`

### 3.4 Running

Actions tab → choose workflow → **Run workflow** (manual), or just push to `main`.
Artifacts appear under the run summary (retention 30 days).

---

## 4. Troubleshooting

| Symptom | Fix |
|---|---|
| `Shader error: Universal Render Pipeline/Lit not found` | Run **Warehouse Tycoon → Setup Project**; ensure `com.unity.render-pipelines.universal` resolved in Packages. |
| CI: *license not valid* | Re-activate; machine binding changes when game-ci image version changes — regenerate `.ulf`. |
| CI: *project not activated / serial* | Personal licenses use `UNITY_LICENSE` only — do not mix with serial secrets. |
| Android build: *SDK/NDK missing* | Locally install Android modules via Unity Hub; CI images already include them. |
| APK installs but black screen | Check device supports GLES3/Vulkan; switch quality to Low in Settings. |
| Persian text shows boxes | Font lacks presentation forms → keep `Assets/Resources/Fonts/Vazirmatn-*.ttf`. |
| Scene empty on open | Expected — press Play; world is generated by `Bootstrap`. |

## 5. Release checklist

1. All 5 missions playable end-to-end (Windows + one Android device).
2. Settings quality tiers verified on a low-end phone.
3. Tag `vX.Y.Z` → **Build All** workflow produces ZIP + APK + AAB artifacts.
4. Attach artifacts to the GitHub Release (AAB → Google Play upload).
5. Update `README.md` version and changelog.
