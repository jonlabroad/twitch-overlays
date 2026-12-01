using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TheSongery.OverlayKit.Editor
{
    /// <summary>
    /// Idempotent project configuration: layers, render pipeline with alpha-safe settings, clock, serialization.
    /// Tools > Overlay > Project Setup, or OverlayCli.ProjectSetup from the command line.
    /// </summary>
    public static class OverlayProjectSetup
    {
        public static readonly string[] Layers =
        {
            OverlayRig.BaseGuideLayer, OverlayRig.CompositeLayer,
            "FX_Back", "FX_Front", "FX_Debug", "FX_Extra1", "FX_Extra2", "FX_Extra3", "FX_Caps", "FX_Pile",
        };

        public const string SettingsFolder = "Assets/Settings";
        public const string PipelineAssetPath = SettingsFolder + "/OverlayURP.asset";

        [MenuItem("Tools/Overlay/Project Setup", priority = 0)]
        public static void Run()
        {
            // Gamma: Resolve's default timeline and browsers composite in gamma space, so blending in gamma makes
            // the Unity preview identical to the final composite and keeps the alpha export exact.
            if (PlayerSettings.colorSpace != ColorSpace.Gamma) PlayerSettings.colorSpace = ColorSpace.Gamma;
            EditorSettings.serializationMode = SerializationMode.ForceText;
            VersionControlSettings.mode = "Visible Meta Files";
            Time.fixedDeltaTime = 1f / 60f;
            Time.maximumDeltaTime = 1f / 3f;

            EnsureLayers();
            EnsurePipeline();
            TryAddGameViewSize(1280, 456, "Overlay 1280x456");

            AssetDatabase.SaveAssets();
            Debug.Log("[OverlayKit] Project setup complete.");
        }

        static void EnsureLayers()
        {
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tagManager.FindProperty("layers");
            foreach (var name in Layers)
            {
                bool exists = false;
                for (int i = 0; i < layers.arraySize; i++)
                    if (layers.GetArrayElementAtIndex(i).stringValue == name) { exists = true; break; }
                if (exists) continue;

                for (int i = 8; i < layers.arraySize; i++)
                {
                    var p = layers.GetArrayElementAtIndex(i);
                    if (!string.IsNullOrEmpty(p.stringValue)) continue;
                    p.stringValue = name;
                    break;
                }
            }
            tagManager.ApplyModifiedPropertiesWithoutUndo();
        }

        static void EnsurePipeline()
        {
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelineAssetPath);
            if (!asset)
            {
                OverlaySceneBuilder.EnsureFolder(SettingsFolder);
                // Same path URP's own "Create > URP Asset (with Universal Renderer)" menu takes.
                var create = typeof(UniversalRenderPipelineAsset).GetMethod("CreateRendererAsset",
                    BindingFlags.NonPublic | BindingFlags.Static);
                ScriptableRendererData data = create != null
                    ? (ScriptableRendererData)create.Invoke(null, new object[] { PipelineAssetPath, RendererType.UniversalRenderer, true, "Renderer" })
                    : null;
                asset = UniversalRenderPipelineAsset.Create(data);
                AssetDatabase.CreateAsset(asset, PipelineAssetPath);
            }

            // Alpha-safe: 64-bit HDR buffers keep the alpha channel (32-bit R11G11B10 drops it) and keep
            // additive values above 1 until export. No MSAA / scaling so pixels map 1:1.
            asset.supportsHDR = true;
            asset.hdrColorBufferPrecision = HDRColorBufferPrecision._64Bits;
            asset.msaaSampleCount = 1;
            asset.renderScale = 1f;
            asset.supportsCameraDepthTexture = false;
            asset.supportsCameraOpaqueTexture = false;
            var so = new SerializedObject(asset);
            var alpha = so.FindProperty("m_AllowPostProcessAlphaOutput");
            if (alpha != null) alpha.boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);

            GraphicsSettings.defaultRenderPipeline = asset;
            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = asset;
            }
            QualitySettings.SetQualityLevel(current, false);
        }

        /// <summary>Adds a fixed Game view resolution (internal API, best effort).</summary>
        static void TryAddGameViewSize(int width, int height, string label)
        {
            try
            {
                var asm = typeof(UnityEditor.Editor).Assembly;
                var sizesType = asm.GetType("UnityEditor.GameViewSizes");
                var instance = typeof(ScriptableSingleton<>).MakeGenericType(sizesType).GetProperty("instance").GetValue(null);
                var group = sizesType.GetMethod("GetGroup").Invoke(instance, new object[] { (int)GameViewSizeGroupType.Standalone });
                var texts = (string[])group.GetType().GetMethod("GetDisplayTexts").Invoke(group, null);
                if (texts.Any(t => t.StartsWith(label, StringComparison.Ordinal))) return;

                var sizeType = asm.GetType("UnityEditor.GameViewSize");
                var sizeKind = asm.GetType("UnityEditor.GameViewSizeType");
                var ctor = sizeType.GetConstructor(new[] { sizeKind, typeof(int), typeof(int), typeof(string) });
                var size = ctor.Invoke(new[] { Enum.Parse(sizeKind, "FixedResolution"), width, height, label });
                group.GetType().GetMethod("AddCustomSize").Invoke(group, new[] { size });
                sizesType.GetMethod("SaveToHDD")?.Invoke(instance, null);
            }
            catch (Exception e)
            {
                Debug.Log($"[OverlayKit] Couldn't add Game view size automatically ({e.GetType().Name}). Add {width}x{height} by hand.");
            }
        }
    }
}
