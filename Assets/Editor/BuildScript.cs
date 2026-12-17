using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace WarehouseTycoon.EditorTools
{
    /// <summary>
    /// CI and local-menu entry points:
    ///   WarehouseTycoon.EditorTools.BuildScript.BuildWindows
    ///   WarehouseTycoon.EditorTools.BuildScript.BuildAndroid
    /// Supports CLI customParameters (-wtBuildVersion, -wtBuildNumber, -androidBuildAab,
    /// -androidKeystorePath) because GameCI drops arbitrary workflow env vars across
    /// the Docker boundary, while keeping signing secrets in env vars (never CLI args).
    /// Throws BuildFailedException on failure instead of calling EditorApplication.Exit
    /// so Unity's -quit and GameCI license cleanup finish cleanly.
    /// </summary>
    public static class BuildScript
    {
        const string ScenePath = "Assets/Scenes/Main.unity";

        static string[] Scenes => EditorBuildSettings.scenes
            .Where(s => s.enabled && !string.IsNullOrEmpty(s.path))
            .Select(s => s.path)
            .DefaultIfEmpty(ScenePath)
            .ToArray();

        static string Env(string key, string fallback = "") =>
            Environment.GetEnvironmentVariable(key) ?? fallback;

        static string FirstNonEmpty(params string[] values)
        {
            foreach (var v in values)
                if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
            return "";
        }

        static string Arg(string flag)
        {
            var args = Environment.GetCommandLineArgs();
            // Scan from the end so explicit customParameters override earlier flags (e.g. GameCI's -buildVersion none).
            for (int i = args.Length - 1; i >= 0; i--)
            {
                if (args[i].StartsWith(flag + "=", StringComparison.OrdinalIgnoreCase))
                    return args[i].Substring(flag.Length + 1);
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    var next = args[i + 1];
                    if (!next.StartsWith("-")) return next;
                    return "";
                }
            }
            return "";
        }

        static bool HasFlag(string flag)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        // ------------------------------------------------------------------
        // WINDOWS
        // ------------------------------------------------------------------
        [MenuItem("Warehouse Tycoon/Build/Windows x86_64")]
        public static void BuildWindows()
        {
            Debug.Log("[Build] Windows x86_64 build started...");
            ProjectSetup.Ensure();

            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.colorSpace = ColorSpace.Linear;
            ApplyVersion();

            const string outDir = "Builds/Windows";
            if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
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

            if (summary.result != BuildResult.Succeeded)
            {
                LogErrors("Windows", report);
                throw new BuildFailedException($"Windows build failed with {summary.totalErrors} error(s).");
            }

            var zipPath = "Builds/WarehouseTycoon-Windows.zip";
            if (File.Exists(zipPath)) File.Delete(zipPath);
            ZipFile.CreateFromDirectory(outDir, zipPath, System.IO.Compression.CompressionLevel.Optimal, false);
            Debug.Log($"[Build] Zipped -> {zipPath}");
        }

        // ------------------------------------------------------------------
        // ANDROID (APK or AAB — via -androidBuildAab / ANDROID_BUILD_AAB=1 / ANDROID_EXPORT_TYPE)
        // ------------------------------------------------------------------
        [MenuItem("Warehouse Tycoon/Build/Android APK")]
        public static void BuildAndroidApkMenu() => BuildAndroidInternal(forceAab: false);

        [MenuItem("Warehouse Tycoon/Build/Android AAB")]
        public static void BuildAndroidAabMenu() => BuildAndroidInternal(forceAab: true);

        public static void BuildAndroid()
        {
            bool aab = HasFlag("-androidBuildAab") ||
                       Env("ANDROID_BUILD_AAB", "0") == "1" ||
                       string.Equals(Env("ANDROID_EXPORT_TYPE"), "androidAppBundle", StringComparison.OrdinalIgnoreCase);
            BuildAndroidInternal(aab);
        }

        static void BuildAndroidInternal(bool aab)
        {
            Debug.Log($"[Build] Android ({(aab ? "AAB" : "APK")}) build started...");
            ProjectSetup.Ensure();

            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARMv7 | AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel23;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.stripEngineCode = true;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.warehousetycoon.studio");
            EditorUserBuildSettings.buildAppBundle = aab;
            ApplyVersion();

            // ---- Signing (from GitHub Secrets via env; path from CLI arg or env inside workspace) ----
            string keystore = FirstNonEmpty(
                Arg("-androidKeystorePath"),
                Env("ANDROID_KEYSTORE_PATH"),
                Env("ANDROID_KEYSTORE_NAME"));

            if (!string.IsNullOrEmpty(keystore) && File.Exists(keystore))
            {
                PlayerSettings.Android.useCustomKeystore = true;
                PlayerSettings.Android.keystoreName = Path.GetFullPath(keystore);
                PlayerSettings.Android.keystorePass = Env("ANDROID_KEYSTORE_PASS");
                PlayerSettings.Android.keyaliasName = FirstNonEmpty(
                    Env("ANDROID_KEYALIAS_NAME"),
                    Env("ANDROID_KEY_ALIAS"));
                PlayerSettings.Android.keyaliasPass = FirstNonEmpty(
                    Env("ANDROID_KEYALIAS_PASS"),
                    Env("ANDROID_KEY_PASS"));
                Debug.Log("[Build] Custom release keystore applied.");
            }
            else
            {
                PlayerSettings.Android.useCustomKeystore = false;
                Debug.LogWarning("[Build] Release keystore not found — building with debug signing (test install only).");
            }

            const string outDir = "Builds/Android";
            Directory.CreateDirectory(outDir);
            var target = aab
                ? Path.Combine(outDir, "WarehouseTycoon.aab")
                : Path.Combine(outDir, "WarehouseTycoon.apk");
            if (File.Exists(target)) File.Delete(target);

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

            if (summary.result != BuildResult.Succeeded)
            {
                LogErrors("Android", report);
                throw new BuildFailedException($"Android {(aab ? "AAB" : "APK")} build failed with {summary.totalErrors} error(s).");
            }

            if (!aab)
            {
                var zipPath = "Builds/WarehouseTycoon-Android.zip";
                if (File.Exists(zipPath)) File.Delete(zipPath);
                using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                {
                    archive.CreateEntryFromFile(target, Path.GetFileName(target),
                        System.IO.Compression.CompressionLevel.Optimal);
                }
                Debug.Log($"[Build] Zipped -> {zipPath}");
            }
        }

        static void ApplyVersion()
        {
            string rawVer = FirstNonEmpty(
                Arg("-wtBuildVersion"),
                Arg("-buildVersion"),
                Env("GIT_TAG"),
                Env("BUILD_VERSION"),
                "0.1.0");
            if (string.Equals(rawVer, "none", StringComparison.OrdinalIgnoreCase))
                rawVer = "0.1.0";
            string version = rawVer.TrimStart('v', 'V');
            if (string.IsNullOrWhiteSpace(version)) version = "0.1.0";
            PlayerSettings.bundleVersion = version;

            string run = FirstNonEmpty(
                Arg("-wtBuildNumber"),
                Arg("-buildNumber"),
                Arg("-androidVersionCode"),
                Env("GITHUB_RUN_NUMBER"),
                "1");
            int buildNumber = int.TryParse(run, out int n) && n > 0 ? n : 1;
            PlayerSettings.Android.bundleVersionCode = buildNumber;
            PlayerSettings.iOS.buildNumber = buildNumber.ToString();
            Debug.Log($"[Build] version={version} buildNumber={buildNumber}");
        }

        static void LogErrors(string platform, BuildReport report)
        {
            Debug.LogError($"[Build] {platform} FAILED: {report.summary.totalErrors} error(s)");
            foreach (var step in report.steps)
                foreach (var msg in step.messages)
                    if (msg.type == LogType.Error || msg.type == LogType.Exception)
                        Debug.LogError(msg.content);
        }
    }
}
