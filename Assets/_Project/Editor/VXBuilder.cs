using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace VelocityX.EditorTools
{
    /// <summary>
    /// One-click generator for the whole game: materials, vehicles, menu showroom and the Coastline track.
    /// Menu: Velocity X > Build Game. Batchmode: -executeMethod VelocityX.EditorTools.VXBuilder.BuildAll
    /// </summary>
    public static class VXBuilder
    {
        public const string MenuScenePath = "Assets/_Project/Scenes/MainMenu/MainMenu.unity";
        public const string TrackScenePath = "Assets/_Project/Scenes/Racing/Coastline.unity";
        public const string MountainScenePath = "Assets/_Project/Scenes/Racing/MountainHighway.unity";

        [MenuItem("Velocity X/Build Game", priority = 0)]
        public static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildAll();
            EditorSceneManager.OpenScene(MenuScenePath);
            EditorUtility.DisplayDialog("Velocity X", "Game generated.\nPress Play in the MainMenu scene.", "OK");
        }

        [MenuItem("Velocity X/Rebuild Track Only", priority = 20)]
        public static void BuildTrackOnly()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            VXTrackBuilder.Build(VXTrackBuilder.Coastline);
            VXTrackBuilder.Build(VXTrackBuilder.MountainHighway);
        }

        [MenuItem("Velocity X/Rebuild Menu Showroom Only", priority = 21)]
        public static void BuildMenuOnly()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            VXShowroomBuilder.Build();
        }

        public static void BuildAll()
        {
            try
            {
                Step("Layers", 0.02f); EnsureLayer(8, "Vehicle");
                Step("Imports", 0.05f); VXAssets.ConfigureImports();
                Step("Pipeline", 0.08f); ConfigurePipeline();
                Step("Car materials", 0.12f); VXAssets.CreateCarMaterials();
                Step("Vehicles", 0.18f); VXAssets.CreateVehicles();
                Step("VX-01 Blender model", 0.2f); VXCarImport.ImportVX01();
                AssetDatabase.SaveAssets();
                Step("Showroom", 0.25f); VXShowroomBuilder.Build();
                Step("Mountain Highway", 0.4f); VXTrackBuilder.Build(VXTrackBuilder.MountainHighway);
                Step("Coastline track", 0.7f); VXTrackBuilder.Build(VXTrackBuilder.Coastline);
                Step("Build settings", 0.95f); ConfigureBuild();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log("[VelocityX] Build Game complete.");
            }
            finally { EditorUtility.ClearProgressBar(); }
        }

        static void Step(string label, float p)
        {
            Debug.Log("[VelocityX] " + label);
            if (!Application.isBatchMode) EditorUtility.DisplayProgressBar("Velocity X", label, p);
        }

        public static void EnsureLayer(int index, string name)
        {
            var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tm.FindProperty("layers");
            for (int i = 0; i < layers.arraySize; i++)
                if (layers.GetArrayElementAtIndex(i).stringValue == name) return;
            var el = layers.GetArrayElementAtIndex(index);
            if (!string.IsNullOrEmpty(el.stringValue))
            {
                for (int i = 8; i < layers.arraySize; i++)
                    if (string.IsNullOrEmpty(layers.GetArrayElementAtIndex(i).stringValue)) { el = layers.GetArrayElementAtIndex(i); break; }
            }
            el.stringValue = name;
            tm.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Make sure every URP asset can do HDR, depth/opaque textures and soft shadows.</summary>
        static void ConfigurePipeline()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset", new[] { "Assets" }))
            {
                var a = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(guid));
                if (a == null) continue;
                a.supportsHDR = true;
                a.supportsCameraDepthTexture = true;
                a.supportsCameraOpaqueTexture = true;
                a.shadowDistance = Mathf.Max(a.shadowDistance, 120f);
                EditorUtility.SetDirty(a);
            }
            // Screen-space ambient occlusion: soft contact darkening in creases, under cars, at wall bases.
            var ssaoType = System.Type.GetType("UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion, Unity.RenderPipelines.Universal.Runtime");
            if (ssaoType == null) { Debug.LogWarning("[VelocityX] SSAO renderer feature type not found; skipped."); return; }
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRendererData", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
                if (rd == null) continue;
                ScriptableRendererFeature ssao = null;
                foreach (var f in rd.rendererFeatures) if (f != null && f.GetType() == ssaoType) ssao = f;
                if (ssao == null)
                {
                    ssao = (ScriptableRendererFeature)ScriptableObject.CreateInstance(ssaoType);
                    ssao.name = "SSAO";
                    AssetDatabase.AddObjectToAsset(ssao, rd);
                    rd.rendererFeatures.Add(ssao);
                    // Keep the serialized feature map in step with the list (Unity uses it for the inspector).
                    var so = new SerializedObject(rd);
                    var map = so.FindProperty("m_RendererFeatureMap");
                    if (map != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(ssao, out string _, out long id))
                    {
                        map.arraySize++;
                        map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
                        so.ApplyModifiedPropertiesWithoutUndo();
                    }
                }
                // Moderate settings: visible grounding without the dirty halo look; cheap enough for phones.
                var sso = new SerializedObject(ssao);
                void SetF(string prop, float v) { var sp = sso.FindProperty(prop); if (sp != null) sp.floatValue = v; }
                void SetB(string prop, bool v) { var sp = sso.FindProperty(prop); if (sp != null) sp.boolValue = v; }
                SetF("m_Settings.Intensity", 1.6f);
                SetF("m_Settings.Radius", 0.35f);
                SetF("m_Settings.Falloff", 60f);
                SetB("m_Settings.Downsample", true);
                SetB("m_Settings.AfterOpaque", false);
                sso.ApplyModifiedPropertiesWithoutUndo();
                ssao.SetActive(true);
                rd.SetDirty();
                EditorUtility.SetDirty(rd);
                Debug.Log("[VelocityX] SSAO enabled on " + path);
            }
        }

        static void ConfigureBuild()
        {
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(MenuScenePath, true),
                new EditorBuildSettingsScene(MountainScenePath, true),
                new EditorBuildSettingsScene(TrackScenePath, true),
            };

            PlayerSettings.companyName = "VelocityX Studio";
            PlayerSettings.productName = "Ultimate Supercar";
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.colorSpace = ColorSpace.Linear;

            var android = NamedBuildTarget.Android;
            PlayerSettings.SetApplicationIdentifier(android, "com.velocityx.ultimatesupercar");
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.bundleVersionCode = 1;
            PlayerSettings.SetManagedStrippingLevel(android, ManagedStrippingLevel.Low);
        }

        /// <summary>Batchmode entry: build the game and a macOS app into Builds/macOS for desktop testing.</summary>
        public static void BuildMac()
        {
            BuildAll();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { MenuScenePath, MountainScenePath, TrackScenePath },
                locationPathName = "Builds/macOS/UltimateSupercar.app",
                target = BuildTarget.StandaloneOSX,
                options = BuildOptions.None,
            });
            Debug.Log("[VelocityX] macOS build: " + report.summary.result + " errors " + report.summary.totalErrors);
        }

        /// <summary>Batchmode entry: build the game and an Android APK into Builds/.</summary>
        public static void BuildAndroid()
        {
            BuildAll();
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { MenuScenePath, MountainScenePath, TrackScenePath },
                locationPathName = "Builds/Android/UltimateSupercar.apk",
                target = BuildTarget.Android,
                options = BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(opts);
            Debug.Log("[VelocityX] Android build: " + report.summary.result + " size " + report.summary.totalSize);
        }
    }
}
