using System.IO;
using UnityEditor;
using UnityEngine;

namespace VelocityX.EditorTools
{
    /// <summary>
    /// Imports the Blender-made cars (VX-01 Phantom from vx01_stage4_export.py, Noctis GT from noctis_gt.py)
    /// with proper URP materials, and plugs each into its VehicleData (vx01_phantom, noctis_gt).
    /// Menu: Velocity X > Import Car Models (Blender). Also runs as part of Build Game.
    /// See docs/CAR_IMPORT.md for importing other (licensed) car models the same way.
    /// </summary>
    public static class VXCarImport
    {
        /// <summary>One Blender-made car: where its FBX lives, which VehicleData uses it and its preview colours.</summary>
        sealed class CarSpec
        {
            public string Label, Folder, VehicleId, PaintName, CaliperName, RimName;
            public Color Paint, Caliper, Rim;
            public float PaintMetallic, PaintSmoothness, ClearCoat, RimSmoothness;
            public string Dir => VXAssets.Root + "/Art/Cars/" + Folder;
            public string Fbx => Dir + "/" + Folder + ".fbx";
            public string Prefab => Dir + "/" + Folder + ".prefab";
        }

        static readonly CarSpec VX01 = new CarSpec
        {
            Label = "VX-01", Folder = "VX01_Phantom", VehicleId = "vx01_phantom",
            PaintName = "VX_Paint_RacingYellow", Paint = new Color(1f, 0.74f, 0.02f), PaintMetallic = 0.55f, PaintSmoothness = 0.7f, ClearCoat = 0.8f,
            CaliperName = "VX_Caliper_Yellow", Caliper = new Color(1f, 0.74f, 0.02f),
            RimName = "VX_Rim_Gunmetal", Rim = new Color(0.06f, 0.062f, 0.068f), RimSmoothness = 0.6f,
        };

        // The intro / showroom hero: original satin-black 2+2 coupe (Blender/scripts/noctis_gt.py).
        static readonly CarSpec Noctis = new CarSpec
        {
            Label = "Noctis GT", Folder = "NoctisGT", VehicleId = "noctis_gt",
            PaintName = "VX_Paint_NoctisSatinBlack", Paint = new Color(0.03f, 0.03f, 0.033f), PaintMetallic = 0.35f, PaintSmoothness = 0.45f, ClearCoat = 0.25f,
            CaliperName = "VX_Caliper_Red", Caliper = new Color(0.6f, 0.02f, 0.015f),
            RimName = "VX_Rim_GlossBlack", Rim = new Color(0.02f, 0.021f, 0.024f), RimSmoothness = 0.62f,
        };

        public static string Fbx => VX01.Fbx;
        public static string Prefab => VX01.Prefab;

        [MenuItem("Velocity X/Import Car Models (Blender)")]
        public static void ImportMenu()
        {
            var go = ImportVX01();
            EditorUtility.DisplayDialog("Velocity X", go != null
                ? "Blender car models imported and assigned. Run Velocity X > Build Game to refresh the scenes."
                : "No car FBX found. Run the Blender scripts first (see Blender/README_BLENDER.md).", "OK");
        }

        /// <summary>Imports every Blender-made car (VX-01 Phantom and Noctis GT). Returns the VX-01 prefab.</summary>
        public static GameObject ImportVX01()
        {
            var vx = ImportCar(VX01);
            var noctis = ImportCar(Noctis);
            return vx != null ? vx : noctis;
        }

        static GameObject ImportCar(CarSpec spec)
        {
            if (!File.Exists(spec.Fbx)) { Debug.LogWarning("[VX] " + spec.Fbx + " not found; " + spec.Label + " keeps the generated body."); return null; }
            AssetDatabase.ImportAsset(spec.Dir, ImportAssetOptions.ImportRecursive);
            Texture2D carbon = Tex(spec.Dir, "vx_carbon.png"), honey = Tex(spec.Dir, "vx_honeycomb.png");
            string matDir = spec.Dir + "/Materials";
            Directory.CreateDirectory(matDir);

            var importer = (ModelImporter)AssetImporter.GetAtPath(spec.Fbx);
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importBlendShapes = false;
            importer.isReadable = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.addCollider = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;

            void Map(string name, Material m)
            {
                var saved = VXAssets.SaveMat(m, matDir, name);
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), saved);
            }
            // Paint, glass, headlights, taillights, calipers and rims are swapped at runtime for the
            // customisable instances (CarBuilder.BuildImported); these are their editor previews.
            var paint = new Material(Shader.Find("Universal Render Pipeline/Complex Lit"));
            paint.SetColor("_BaseColor", spec.Paint);
            paint.SetFloat("_Metallic", spec.PaintMetallic); paint.SetFloat("_Smoothness", spec.PaintSmoothness);
            paint.EnableKeyword("_CLEARCOAT"); paint.SetFloat("_ClearCoatMask", spec.ClearCoat); paint.SetFloat("_ClearCoatSmoothness", 0.85f);
            Map(spec.PaintName, paint);
            var glass = VXAssets.LitMat(new Color(0.03f, 0.035f, 0.04f, 0.75f), 0.97f, 0.1f); VXAssets.Transparent(glass);
            Map("VX_Glass", glass);
            var head = VXAssets.LitMat(new Color(0.9f, 0.95f, 1f), 0.95f, 0f); VXAssets.Emissive(head, new Color(0.85f, 0.92f, 1f) * 3f);
            Map("VX_Headlight", head);
            var tail = VXAssets.LitMat(new Color(0.6f, 0.02f, 0.02f), 0.9f, 0f); VXAssets.Emissive(tail, new Color(1f, 0.02f, 0.01f) * 3f);
            Map("VX_Taillight", tail);
            Map(spec.CaliperName, VXAssets.LitMat(spec.Caliper, 0.75f, 0f));
            Map(spec.RimName, VXAssets.LitMat(spec.Rim, spec.RimSmoothness, 1f));

            // Static materials (smoothness kept moderate so the car does not look plastic-shiny)
            var cf = VXAssets.LitMat(new Color(0.55f, 0.55f, 0.6f), 0.62f, 0.15f, carbon);
            cf.SetTextureScale("_BaseMap", new Vector2(2, 2));
            Map("VX_Carbon", cf);
            var gr = VXAssets.LitMat(Color.white, 0.35f, 0.4f, honey);
            gr.SetTextureScale("_BaseMap", new Vector2(2, 2));
            Map("VX_Grille", gr);
            // The Blender export merges look-alike materials (fewer draw calls):
            // light housings -> gloss black, interior + wheel wells -> matte black, titanium -> chrome.
            Map("VX_GlossBlack", VXAssets.LitMat(new Color(0.015f, 0.015f, 0.018f), 0.68f, 0.1f));
            Map("VX_MatteBlack", VXAssets.LitMat(new Color(0.022f, 0.022f, 0.024f), 0.2f, 0f));
            Map("VX_TailLens", VXAssets.LitMat(new Color(0.22f, 0.0f, 0.0f), 0.8f, 0.05f));
            Map("VX_Tyre", VXAssets.LitMat(new Color(0.03f, 0.03f, 0.032f), 0.22f, 0f));
            Map("VX_Chrome", VXAssets.LitMat(new Color(0.75f, 0.75f, 0.77f), 0.78f, 1f));   // brushed, not mirror
            Map("VX_BrakeDisc", VXAssets.LitMat(new Color(0.3f, 0.3f, 0.31f), 0.4f, 0.7f));
            importer.SaveAndReimport();

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(spec.Fbx);
            var prefab = model != null ? BuildLodPrefab(model, spec.Folder, spec.Prefab) : null;
            var d = AssetDatabase.LoadAssetAtPath<VehicleData>(VXAssets.Root + "/ScriptableObjects/Vehicles/" + spec.VehicleId + ".asset");
            if (d != null && prefab != null)
            {
                d.modelPrefab = prefab;
                d.modelYaw = 0;
                d.modelOffset = Vector3.zero;
                EditorUtility.SetDirty(d);
                AssetDatabase.SaveAssets();
            }
            else if (d == null) Debug.LogWarning("[VX] VehicleData " + spec.VehicleId + " not found; " + spec.Label + " prefab not assigned.");
            // Report what Unity sees so the axis conventions can be checked in the log.
            if (prefab != null)
                foreach (var t in prefab.GetComponentsInChildren<Transform>())
                    if (t.name.StartsWith("Wheel_")) Debug.Log($"[VX] {spec.Label} {t.name} at {t.position}");
            var lod = prefab != null ? prefab.GetComponent<LODGroup>() : null;
            int wheelLods = prefab != null ? prefab.GetComponentsInChildren<LODGroup>().Length - 1 : 0;
            Debug.Log($"[VX] {spec.Label} imported: {(prefab != null)}  assigned: {(d != null && prefab != null)}  body LODs: {(lod != null ? lod.lodCount : 0)}  wheel/caliper LOD groups: {wheelLods}");
            return prefab;
        }

        /// <summary>
        /// Makes the car prefab from the FBX with tuned level-of-detail switching:
        /// body LOD0/1/2, each wheel with its low version (WheelLow_XX) and calipers culled when tiny.
        /// Distant cars then cost about a sixth of a close-up car.
        /// </summary>
        static GameObject BuildLodPrefab(GameObject model, string name, string prefabPath)
        {
            var go = Object.Instantiate(model);
            go.name = name;
            try
            {
                // Body: replace the importer's default LOD distances
                var oldLod = go.GetComponent<LODGroup>();
                if (oldLod != null) Object.DestroyImmediate(oldLod);
                var body = new Renderer[3];
                for (int i = 0; i < 3; i++) { var t = go.transform.Find("Body_LOD" + i); if (t != null) body[i] = t.GetComponent<Renderer>(); }
                var bodyGroup = go.AddComponent<LODGroup>();
                bodyGroup.fadeMode = LODFadeMode.CrossFade;
                bodyGroup.animateCrossFading = true;
                bodyGroup.SetLODs(new[]
                {
                    new LOD(0.30f, Valid(body[0])),
                    new LOD(0.10f, Valid(body[1])),
                    new LOD(0.012f, Valid(body[2])),
                });
                bodyGroup.RecalculateBounds();

                foreach (var tag in new[] { "FL", "FR", "RL", "RR" })
                {
                    var wheel = go.transform.Find("Wheel_" + tag);
                    var low = go.transform.Find("WheelLow_" + tag);
                    if (wheel != null && low != null)
                    {
                        low.SetParent(wheel, true);   // spins with the wheel
                        var g = wheel.gameObject.AddComponent<LODGroup>();
                        g.SetLODs(new[]
                        {
                            new LOD(0.035f, Valid(wheel.GetComponent<Renderer>())),
                            new LOD(0.004f, Valid(low.GetComponent<Renderer>())),
                        });
                        g.RecalculateBounds();
                    }
                    var cal = go.transform.Find("Caliper_" + tag);
                    if (cal != null)
                    {
                        var g = cal.gameObject.AddComponent<LODGroup>();
                        g.SetLODs(new[] { new LOD(0.02f, Valid(cal.GetComponent<Renderer>())) });   // hidden when tiny
                        g.RecalculateBounds();
                    }
                }
                // Only the body casts shadows from the full mesh; small parts use cheaper settings.
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                {
                    r.motionVectorGenerationMode = MotionVectorGenerationMode.Object;
                    if (r.name.StartsWith("Caliper_") || r.name.StartsWith("WheelLow_"))
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                return PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        static Renderer[] Valid(Renderer r) => r != null ? new[] { r } : new Renderer[0];

        static Texture2D Tex(string dir, string file)
        {
            string p = dir + "/" + file;
            if (AssetImporter.GetAtPath(p) is TextureImporter ti)
            {
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.anisoLevel = 8;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }
    }
}
