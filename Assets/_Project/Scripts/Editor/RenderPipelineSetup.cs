using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
#if VB_URP
using UnityEngine.Rendering.Universal;
#endif

namespace Vaultbreakers.EditorTools
{
    /// <summary>
    /// Makes sure the project renders with URP (docs/01: engine = Unity 6 + URP). Newer Unity 6 releases deprecate the
    /// Built-in pipeline, and a fresh clone has no pipeline asset, so this creates and assigns one:
    ///   Assets/_Project/Settings/Rendering/VB_URP.asset (+ VB_URP_Renderer.asset)
    /// Idempotent: an already-assigned URP asset (yours or ours) is left alone. Runs from Build Prototype Scenes
    /// before any material is created, so generated materials pick URP shaders.
    /// </summary>
    public static class RenderPipelineSetup
    {
        private const string Folder = "Assets/_Project/Settings/Rendering";

        [MenuItem("Vaultbreakers/Set Up URP")]
        public static void SetUpFromMenu() => EnsureUrp();

        /// <summary>Returns true when URP is the active pipeline afterwards.</summary>
        public static bool EnsureUrp()
        {
#if VB_URP
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset) return true;

            string assetPath = $"{Folder}/VB_URP.asset", rendererPath = $"{Folder}/VB_URP_Renderer.asset";
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(assetPath);
            if (asset == null)
            {
                ContentAssetGenerator.EnsureFolder(Folder);
                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, rendererPath);
                asset = UniversalRenderPipelineAsset.Create(renderer);
                asset.shadowDistance = 30f;   // whole board fits; keeps the Switch shadow budget small
                asset.msaaSampleCount = 2;
                AssetDatabase.CreateAsset(asset, assetPath);
                AssetDatabase.SaveAssets();
            }

            GraphicsSettings.defaultRenderPipeline = asset;
            // Per-quality-level overrides win over the default: point every level at the same asset.
            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = asset;
            }
            QualitySettings.SetQualityLevel(current, false);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Vaultbreakers] URP assigned ({assetPath}) for the default and all {QualitySettings.names.Length} quality levels.");
            return GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset;
#else
            Debug.LogWarning("[Vaultbreakers] URP package (com.unity.render-pipelines.universal) not installed: using the Built-in pipeline.");
            return false;
#endif
        }
    }
}
