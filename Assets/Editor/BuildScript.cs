using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace WarehouseTycoon.EditorTools
{
    /// <summary>
    /// CI entry points invoked by GitHub Actions (game-ci/unity-builder buildMethod):
    ///   WarehouseTycoon.EditorTools.BuildScript.BuildWindows
    ///   WarehouseTycoon.EditorTools.BuildScript.BuildAndroid
    /// Secrets (keystore, version) arrive via environment variables — never from the repo.
    /// </summary>
    public static class BuildScript
    {
        const string ScenePath = "Assets/Scenes/Main.unity";

        static string[] Scenes => EditorBuildSettings.scenes
            .Where(s => s.enabled).Select(s => s.path).DefaultIfEmpty(ScenePath).ToArray();

        static string Env(string key, string fallback = "") =>
            Environment.GetEnvironmentVariable(key) ?? fallback;

        // ------------------------------------------------------------------
        // WINDOWS
        // ------------------------------------------------------------------
        public static void BuildWindows()
        {
            try
            {
                Debug.Log("[Build] Windows x86_64 build started…");
                PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone, ScriptingImplementation.Mono2x);
                PlayerSettings.colorSpace = ColorSpace.Linear;
                ApplyVersion();

                const string outDir = "Builds/Windows";
                Directory.CreateDirectory(outDir);
                var exe = Path.Combine(outDir, "WarehouseTycoon.exe");

                var options = new BuildPlayerOptions
                {
                    scenes = Scenes,
                    locationPathName = exe,
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None
                };

                var report = BuildPipeline.BuildPlayer(options);
                var summary = report.summary;
                Debug.Log($"[Build] Windows result={summary.result} size={summary.totalSize} time={summary.totalTime}");

                if (summary.result == BuildResult.Succeeded)
                {
                    var zipPath = "Builds/WarehouseTycoon-Windows.zip";
                    if (File.Exists(zipPath)) File.Delete(zipPath);
                    ZipFile.CreateFromDirectory(outDir, zipPath, System.IO.Compression.CompressionLevel.Optimal, false);
                    Debug.Log($"[Build] Zipped → {zipPath}");
                    EditorApplication.Exit(0);
                }
                else
                {
                    Debug.LogError($"[Build] Windows FAILED: {summary.totalErrors} error(s)");
                    foreach (var step in report.steps)
                        foreach (var msg in step.messages)
                            if (msg.type == LogType.Error || msg.type == LogType.Exception)
                                Debug.LogError(msg.content);
                    EditorApplication.Exit(1);
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[Build] Windows exception: {e}");
                EditorApplication.Exit(1);
            }
        }

        // ------------------------------------------------------------------
        // ANDROID (APK or AAB — controlled by ANDROID_BUILD_AAB=1)
        // ------------------------------------------------------------------
        public static void BuildAndroid()
        {
            try
            {
                Debug.Log("[Build] Android build started…");
                PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARMv7 | AndroidArchitecture.ARM64;
                PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel23;
                PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
                PlayerSettings.Android.stripEngineCode = true;
                PlayerSettings.colorSpace = ColorSpace.Linear;
                PlayerSettings.Android.applicationIdentifier = "com.warehousetycoon.studio";
                ApplyVersion();

                // ---- Signing (from GitHub Secrets via env) ----
                string keystore = Env("ANDROID_KEYSTORE_PATH");
                if (!string.IsNullOrEmpty(keystore) && File.Exists(keystore))
                {
                    PlayerSettings.Android.useCustomKeystore = true;
                    PlayerSettings.Android.keystoreName = keystore;
                    PlayerSettings.Android.keystorePass = Env("ANDROID_KEYSTORE_PASS");
                    PlayerSettings.Android.keyaliasName = Env("ANDROID_KEY_ALIAS");
                    PlayerSettings.Android.keyaliasPass = Env("ANDROID_KEY_PASS");
                    Debug.Log("[Build] Custom release keystore applied.");
                }
                else
                {
                    PlayerSettings.Android.useCustomKeystore = false;
                    Debug.LogWarning("[Build] ANDROID_KEYSTORE_PATH missing — building with debug signing (test install only).");
                }

                bool aab = Env("ANDROID_BUILD_AAB", "0") == "1";
                const string outDir = "Builds/Android";
                Directory.CreateDirectory(outDir);
                var target = aab ? Path.Combine(outDir, "WarehouseTycoon.aab")
                                 : Path.Combine(outDir, "WarehouseTycoon.apk");

                var options = new BuildPlayerOptions
                {
                    scenes = Scenes,
                    locationPathName = target,
                    target = BuildTarget.Android,
                    options = BuildOptions.None
                };

                var report = BuildPipeline.BuildPlayer(options);
                var summary = report.summary;
                Debug.Log($"[Build] Android ({(aab ? "AAB" : "APK")}) result={summary.result} size={summary.totalSize}");

                if (summary.result == BuildResult.Succeeded)
                {
                    if (!aab)
                    {
                        var zipPath = "Builds/WarehouseTycoon-Android.zip";
                        if (File.Exists(zipPath)) File.Delete(zipPath);
                        ZipFile.CreateFromDirectory(outDir, zipPath, System.IO.Compression.CompressionLevel.Optimal, false);
                        Debug.Log($"[Build] Zipped → {zipPath}");
                    }
                    EditorApplication.Exit(0);
                }
                else
                {
                    Debug.LogError($"[Build] Android FAILED: {summary.totalErrors} error(s)");
                    foreach (var step in report.steps)
                        foreach (var msg in step.messages)
                            if (msg.type == LogType.Error || msg.type == LogType.Exception)
                                Debug.LogError(msg.content);
                    EditorApplication.Exit(1);
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[Build] Android exception: {e}");
                EditorApplication.Exit(1);
            }
        }

        static void ApplyVersion()
        {
            // GIT_TAG (v1.2.3 → 1.2.3) or BUILD_NUMBER drive versioning
            string tag = Env("GIT_TAG");
            string version = string.IsNullOrEmpty(tag) ? Env("BUILD_VERSION", "0.1.0") : tag.TrimStart('v');
            PlayerSettings.bundleVersion = version;

            string run = Env("GITHUB_RUN_NUMBER", "1");
            int buildNumber = int.TryParse(run, out int n) ? n : 1;
            PlayerSettings.Android.bundleVersionCode = buildNumber;
            PlayerSettings.iOS.buildNumber = run;
            Debug.Log($"[Build] version={version} buildNumber={buildNumber}");
        }
    }
}
