using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WarehouseTycoon.EditorTools
{
    /// <summary>
    /// One-time project configuration required for the game to render and build cleanly:
    ///  - Linear colour space
    ///  - Universal Render Pipeline asset + renderer assigned to Graphics settings
    ///  - Main scene registered in Build Settings
    /// Runs automatically on Editor open and is invoked directly by BuildScript before CI builds.
    /// </summary>
    [InitializeOnLoad]
    public static class ProjectSetup
    {
        const string SettingsFolder = "Assets/Settings";
        const string RendererPath = SettingsFolder + "/URP_Renderer.asset";
        const string PipelinePath = SettingsFolder + "/URP_Pipeline.asset";
        const string ScenePath = "Assets/Scenes/Main.unity";

        static ProjectSetup()
        {
            EditorApplication.delayCall += Ensure;
        }

        [MenuItem("Warehouse Tycoon/Setup Project (URP + Scenes)")]
        public static void Ensure()
        {
            bool dirty = false;

            if (PlayerSettings.colorSpace != ColorSpace.Linear)
            {
                PlayerSettings.colorSpace = ColorSpace.Linear;
                dirty = true;
            }

            if (EnsureSceneInBuild()) dirty = true;
            if (EnsureUrp()) dirty = true;

            if (dirty)
            {
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log("[WarehouseTycoon] Project setup applied.");
            }
        }

        static bool EnsureSceneInBuild()
        {
            var scenes = EditorBuildSettings.scenes;
            foreach (var s in scenes)
                if (s.path == ScenePath && s.enabled) return false;

            var list = new List<EditorBuildSettingsScene>();
            bool updated = false;
            foreach (var s in scenes)
            {
                if (s.path == ScenePath)
                {
                    list.Add(new EditorBuildSettingsScene(ScenePath, true));
                    updated = true;
                }
                else
                {
                    list.Add(s);
                }
            }
            if (!updated) list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
            return true;
        }

        static bool EnsureUrp()
        {
            if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset)
                return false;

            if (!AssetDatabase.IsValidFolder(SettingsFolder))
                AssetDatabase.CreateFolder("Assets", "Settings");

            var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (rendererData == null)
            {
                rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rendererData, RendererPath);
            }

            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline == null)
            {
                pipeline = UniversalRenderPipelineAsset.Create(rendererData);
                pipeline.shadowDistance = 55f;
                pipeline.msaaSampleCount = 2;
                pipeline.supportsHDR = false;
                AssetDatabase.CreateAsset(pipeline, PipelinePath);
            }

            GraphicsSettings.defaultRenderPipeline = pipeline;
            // Clear any per-quality-level override so all tiers inherit the URP pipeline asset.
            int prevLevel = QualitySettings.GetQualityLevel();
            int count = QualitySettings.names != null ? QualitySettings.names.Length : 0;
            for (int i = 0; i < count; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = null;
            }
            if (count > 0) QualitySettings.SetQualityLevel(prevLevel, false);

            EditorUtility.SetDirty(pipeline);
            EditorUtility.SetDirty(rendererData);
            AssetDatabase.SaveAssets();
            Debug.Log("[WarehouseTycoon] URP pipeline asset created and assigned.");
            return true;
        }

        [MenuItem("Warehouse Tycoon/Open Settings Folder")]
        public static void OpenSettings()
        {
            Ensure();
            EditorUtility.RevealInFinder(SettingsFolder);
        }
    }
}
