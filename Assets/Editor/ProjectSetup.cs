using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WarehouseTycoon.EditorTools
{
    /// <summary>
    /// One-time project configuration that must exist for the game to run correctly:
    ///  - Linear colour space (URP requirement)
    ///  - Universal Render Pipeline asset + renderer assigned to Graphics settings
    ///  - Main scene registered in Build Settings
    /// Runs automatically when the project is opened (and after git clone).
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

            EnsureSceneInBuild();
            EnsureUrp();

            if (dirty)
            {
                AssetDatabase.SaveAssets();
                Debug.Log("[WarehouseTycoon] Project setup applied.");
            }
        }

        static void EnsureSceneInBuild()
        {
            var scenes = EditorBuildSettings.scenes;
            foreach (var s in scenes)
                if (s.path == ScenePath) return;
            var list = new System.Collections.Generic.List<EditorBuildSettingsScene>(scenes) { new EditorBuildSettingsScene(ScenePath, true) };
            EditorBuildSettings.scenes = list.ToArray();
        }

        static void EnsureUrp()
        {
            if (GraphicsSettings.defaultRenderPipeline != null) return;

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
                AssetDatabase.CreateAsset(pipeline, PipelinePath);
            }

            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = null; // fall back to the default pipeline asset
            EditorUtility.SetDirty(pipeline);
            AssetDatabase.SaveAssets();
            Debug.Log("[WarehouseTycoon] URP pipeline asset created and assigned.");
        }

        /// <summary>Optional helper if the default URP creation path ever fails.</summary>
        [MenuItem("Warehouse Tycoon/Open Settings Folder")]
        public static void OpenSettings() => EditorUtility.RevealInFinder(SettingsFolder);
    }
}
