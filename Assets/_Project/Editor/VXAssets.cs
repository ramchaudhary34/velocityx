using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace VelocityX.EditorTools
{
    /// <summary>Materials, vehicles, post-processing profiles and imported third-party assets.</summary>
    public static class VXAssets
    {
        public const string Root = "Assets/_Project";
        public const string PH = Root + "/Art/ThirdParty/PolyHaven";
        public const string MatFolder = Root + "/Generated/Materials";
        public const string ResMat = Root + "/Resources/Materials";

        // ------------------------------------------------------------------ import settings

        public static void ConfigureImports()
        {
            foreach (var hdr in Directory.GetFiles(PH + "/HDRI", "*.hdr"))
            {
                var imp = (TextureImporter)AssetImporter.GetAtPath(hdr.Replace('\\', '/'));
                if (imp == null) continue;
                imp.textureShape = TextureImporterShape.TextureCube;
                var st = new TextureImporterSettings();
                imp.ReadTextureSettings(st);
                st.cubemapConvolution = TextureImporterCubemapConvolution.Specular;
                st.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap;
                imp.SetTextureSettings(st);
                imp.mipmapEnabled = true;
                imp.maxTextureSize = 1024;
                imp.textureCompression = TextureImporterCompression.CompressedHQ;
                imp.SaveAndReimport();
            }
            foreach (var tex in Directory.GetFiles(PH + "/Textures", "*.jpg"))
            {
                string p = tex.Replace('\\', '/');
                var imp = (TextureImporter)AssetImporter.GetAtPath(p);
                if (imp == null) continue;
                bool normal = p.EndsWith("_nor.jpg");
                imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                imp.sRGBTexture = !normal && !p.EndsWith("_rough.jpg");
                imp.maxTextureSize = 1024;
                imp.anisoLevel = 4;
                imp.textureCompression = TextureImporterCompression.CompressedHQ;
                imp.SaveAndReimport();
            }
        }

        public static Texture2D Tex(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{PH}/Textures/{name}.jpg");
        public static Cubemap Hdri(string name) => AssetDatabase.LoadAssetAtPath<Cubemap>($"{PH}/HDRI/{name}.hdr");

        // ------------------------------------------------------------------ materials

        static Shader Lit => Shader.Find("Universal Render Pipeline/Lit");

        public static Material SaveMat(Material m, string folder, string name)
        {
            Directory.CreateDirectory(folder);
            string path = $"{folder}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                existing.shader = m.shader;
                existing.CopyPropertiesFromMaterial(m);
                existing.shaderKeywords = m.shaderKeywords;
                existing.renderQueue = m.renderQueue;
                existing.enableInstancing = m.enableInstancing;
                foreach (var tag in new[] { "RenderType" }) existing.SetOverrideTag(tag, m.GetTag(tag, false));
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        public static Material LitMat(Color color, float smooth, float metal, Texture2D albedo = null, Texture2D normal = null, Texture2D metalSmooth = null, float normalScale = 1f)
        {
            var m = new Material(Lit);
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            if (albedo != null) m.SetTexture("_BaseMap", albedo);
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", normalScale); m.EnableKeyword("_NORMALMAP"); }
            if (metalSmooth != null) { m.SetTexture("_MetallicGlossMap", metalSmooth); m.EnableKeyword("_METALLICSPECGLOSSMAP"); }
            m.enableInstancing = true;
            return m;
        }

        /// <summary>Alpha-tested, double-sided (foliage).</summary>
        public static Material Cutout(Material m, float cutoff = 0.45f)
        {
            m.SetFloat("_AlphaClip", 1);
            m.SetFloat("_Cutoff", cutoff);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", 0);
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            m.doubleSidedGI = true;
            return m;
        }

        public static void Emissive(Material m, Color emission, Texture2D map = null)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission);
            if (map != null) m.SetTexture("_EmissionMap", map);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }

        public static void Transparent(Material m, bool additive = false)
        {
            m.SetFloat("_Surface", 1);
            m.SetFloat("_Blend", additive ? 2 : 0);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetShaderPassEnabled("DepthOnly", false);
            m.SetShaderPassEnabled("ShadowCaster", false);
        }

        static Material Particle(Texture2D tex, Color color, bool additive)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", color);
            Transparent(m, additive);
            return m;
        }

        /// <summary>Car material templates loaded at runtime from Resources/Materials.</summary>
        public static void CreateCarMaterials()
        {
            // Clear-coat paint (Complex Lit) and a cheaper Lit fallback.
            var paint = new Material(Shader.Find("Universal Render Pipeline/Complex Lit"));
            paint.SetColor("_BaseColor", Color.red);
            paint.SetFloat("_Smoothness", 0.8f);
            paint.SetFloat("_Metallic", 0.6f);
            paint.EnableKeyword("_CLEARCOAT");
            paint.SetFloat("_ClearCoat", 1);
            paint.SetFloat("_ClearCoatMask", 1);
            paint.SetFloat("_ClearCoatSmoothness", 0.96f);
            SaveMat(paint, ResMat, "VX_CarPaint");
            SaveMat(LitMat(Color.red, 0.85f, 0.5f), ResMat, "VX_CarPaintSimple");

            var glass = LitMat(new Color(0.02f, 0.025f, 0.03f, 0.85f), 0.97f, 0.1f);
            Transparent(glass);
            SaveMat(glass, ResMat, "VX_Glass");
            SaveMat(LitMat(new Color(0.8f, 0.8f, 0.82f), 0.88f, 1f), ResMat, "VX_Chrome");
            SaveMat(LitMat(new Color(0.85f, 0.85f, 0.88f), 0.94f, 1f), ResMat, "VX_ChromeStatic");
            SaveMat(LitMat(new Color(0.9f, 0.1f, 0.05f), 0.7f, 0.2f), ResMat, "VX_Caliper");
            SaveMat(LitMat(new Color(0.035f, 0.035f, 0.04f), 0.42f, 0f), ResMat, "VX_Rubber");
            SaveMat(LitMat(new Color(0.02f, 0.02f, 0.022f), 0.86f, 0.1f), ResMat, "VX_BlackGloss");
            SaveMat(LitMat(new Color(0.025f, 0.025f, 0.028f), 0.25f, 0f), ResMat, "VX_BlackMatte");
            SaveMat(LitMat(new Color(0.07f, 0.065f, 0.06f), 0.3f, 0f), ResMat, "VX_Interior");
            SaveMat(LitMat(new Color(0.45f, 0.45f, 0.46f), 0.6f, 0.85f), ResMat, "VX_BrakeDisc");
            SaveMat(LitMat(new Color(0.05f, 0.055f, 0.06f), 0.95f, 0.3f), ResMat, "VX_LightHousing");
            var head = LitMat(new Color(0.9f, 0.95f, 1f), 0.95f, 0f);
            Emissive(head, new Color(0.85f, 0.92f, 1f) * 2f);
            SaveMat(head, ResMat, "VX_Headlight");
            var tail = LitMat(new Color(0.5f, 0.02f, 0.02f), 0.9f, 0f);
            Emissive(tail, new Color(1f, 0.02f, 0.01f) * 2f);
            SaveMat(tail, ResMat, "VX_Taillight");
            var glow = LitMat(new Color(0.1f, 0.8f, 1f), 0.5f, 0f);
            Emissive(glow, new Color(0.1f, 0.8f, 1f) * 4f);
            Transparent(glow, true);
            glow.SetColor("_BaseColor", new Color(0.1f, 0.8f, 1f, 0.35f));
            SaveMat(glow, ResMat, "VX_Underglow");

            var soft = VXTextures.SoftParticle();
            // Soft dark patch under each car and tyre, so cars sit on the road and snow instead of floating.
            var contact = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            contact.SetTexture("_BaseMap", soft);
            contact.SetColor("_BaseColor", new Color(0f, 0f, 0.01f, 0.8f));
            Transparent(contact);
            contact.renderQueue = (int)RenderQueue.Transparent - 50;   // before particles and glass
            SaveMat(contact, ResMat, "VX_ContactShadow");
            var smokeTex = VXTextures.Smoke();
            SaveMat(Particle(smokeTex, new Color(1, 1, 1, 0.8f), false), ResMat, "VX_Smoke");
            SaveMat(Particle(soft, new Color(1f, 0.85f, 0.7f, 1f), true), ResMat, "VX_Flame");
            SaveMat(Particle(soft, new Color(0.8f, 0.85f, 0.95f, 0.5f), false), ResMat, "VX_Rain");
            SaveMat(Particle(soft, new Color(0.06f, 0.06f, 0.06f, 1f), false), ResMat, "VX_Skid");
            var skid = AssetDatabase.LoadAssetAtPath<Material>(ResMat + "/VX_Skid.mat");
            skid.SetTexture("_BaseMap", Texture2D.whiteTexture);
        }

        // ------------------------------------------------------------------ vehicles

        public static VehicleCatalog CreateVehicles()
        {
            string folder = Root + "/ScriptableObjects/Vehicles";
            Directory.CreateDirectory(folder);
            var list = new System.Collections.Generic.List<VehicleData>();

            VehicleData Make(string id, System.Action<VehicleData> set)
            {
                string path = $"{folder}/{id}.asset";
                var d = AssetDatabase.LoadAssetAtPath<VehicleData>(path);
                if (d == null) { d = ScriptableObject.CreateInstance<VehicleData>(); AssetDatabase.CreateAsset(d, path); }
                d.id = id;
                set(d);
                EditorUtility.SetDirty(d);
                list.Add(d);
                return d;
            }

            Make("aurora_gt", d =>
            {
                d.displayName = "Aurora GT"; d.maker = "Solberg"; d.carClass = CarClass.Sports; d.price = 0;
                d.description = "A rear-engined sports coupe with a howling flat-six. Light, nimble and the perfect car to learn every corner.";
                d.topSpeedKmh = 305; d.zeroTo100 = 3.4f; d.powerKW = 390; d.massKg = 1480; d.grip = 1.85f; d.handling = 1.05f; d.brakeTorque = 3800;
                d.drivetrain = Drivetrain.RWD; d.gears = 7; d.redlineRpm = 9000; d.idleRpm = 950; d.driftiness = 0.55f;
                d.cylinders = 6; d.soundPitch = 1.15f; d.soundRoughness = 0.55f;
                d.length = 4.5f; d.width = 1.9f; d.wheelbase = 2.45f; d.frontOverhangShare = 0.45f; d.wheelRadius = 0.34f; d.tireWidth = 0.29f; d.groundClearance = 0.12f;
                d.noseHeight = 0.64f; d.hoodHeight = 0.88f; d.deckHeight = 0.98f; d.tailHeight = 0.93f; d.roofHeight = 1.28f;
                d.cabinFront = 0.64f; d.cabinRear = 0.3f; d.windscreenShare = 0.42f; d.rearWindowShare = 0.55f; d.roofWidth = 0.72f;
                d.tumblehome = 0.14f; d.squareness = 2.8f; d.fenderBulge = 0.08f; d.noseWidth = 0.84f; d.waist = 0.95f; d.tailWidth = 0.97f;
                d.stockSpoiler = 1; d.headlightStyle = 1; d.taillightStyle = 0; d.sideIntakes = false; d.hoodVents = false; d.exhaustStyle = 2;
                d.defaultColor = new Color(1f, 0.72f, 0.05f); d.defaultRimStyle = 0;
            });
            Make("valkon_gts", d =>
            {
                d.displayName = "Valkon GT-S"; d.maker = "Valkon"; d.carClass = CarClass.Sports; d.price = 45000;
                d.description = "Long bonnet, twin-turbo V8 thunder and a cockpit pushed far back. A grand tourer that loves fast sweeping bends.";
                d.topSpeedKmh = 318; d.zeroTo100 = 3.6f; d.powerKW = 430; d.massKg = 1600; d.grip = 1.8f; d.handling = 0.95f; d.brakeTorque = 4000;
                d.drivetrain = Drivetrain.RWD; d.gears = 7; d.redlineRpm = 7200; d.idleRpm = 850; d.driftiness = 0.75f;
                d.cylinders = 8; d.soundPitch = 0.85f; d.soundRoughness = 0.85f;
                d.length = 4.6f; d.width = 1.96f; d.wheelbase = 2.63f; d.frontOverhangShare = 0.5f; d.wheelRadius = 0.35f; d.tireWidth = 0.3f; d.groundClearance = 0.12f;
                d.noseHeight = 0.66f; d.hoodHeight = 0.93f; d.deckHeight = 0.99f; d.tailHeight = 0.95f; d.roofHeight = 1.27f;
                d.cabinFront = 0.5f; d.cabinRear = 0.2f; d.windscreenShare = 0.42f; d.rearWindowShare = 0.55f; d.roofWidth = 0.7f;
                d.tumblehome = 0.15f; d.squareness = 3.0f; d.fenderBulge = 0.07f; d.noseWidth = 0.82f; d.waist = 0.96f; d.tailWidth = 0.96f;
                d.stockSpoiler = 1; d.headlightStyle = 0; d.taillightStyle = 2; d.sideIntakes = false; d.hoodVents = true; d.exhaustStyle = 1;
                d.defaultColor = new Color(0.05f, 0.28f, 0.16f); d.defaultRimStyle = 3;
            });
            Make("raiden_rx", d =>
            {
                d.displayName = "Raiden RX-R"; d.maker = "Raiden"; d.carClass = CarClass.Sports; d.price = 70000;
                d.description = "Twin-turbo V6, all-wheel drive and a computer for a brain. Brutal launches and grip in every weather.";
                d.topSpeedKmh = 320; d.zeroTo100 = 2.9f; d.powerKW = 450; d.massKg = 1750; d.grip = 2.0f; d.handling = 0.95f; d.brakeTorque = 4300;
                d.drivetrain = Drivetrain.AWD; d.gears = 6; d.redlineRpm = 7100; d.idleRpm = 900; d.driftiness = 0.35f;
                d.cylinders = 6; d.soundPitch = 0.95f; d.soundRoughness = 0.7f;
                d.length = 4.7f; d.width = 1.9f; d.wheelbase = 2.78f; d.frontOverhangShare = 0.5f; d.wheelRadius = 0.35f; d.tireWidth = 0.29f; d.groundClearance = 0.13f;
                d.noseHeight = 0.7f; d.hoodHeight = 0.95f; d.deckHeight = 1.05f; d.tailHeight = 1.02f; d.roofHeight = 1.37f;
                d.cabinFront = 0.62f; d.cabinRear = 0.24f; d.windscreenShare = 0.36f; d.rearWindowShare = 0.38f; d.roofWidth = 0.78f;
                d.tumblehome = 0.1f; d.squareness = 4.2f; d.fenderBulge = 0.05f; d.noseWidth = 0.9f; d.waist = 0.98f; d.tailWidth = 0.98f;
                d.stockSpoiler = 2; d.headlightStyle = 2; d.taillightStyle = 1; d.sideIntakes = false; d.hoodVents = true; d.exhaustStyle = 1;
                d.defaultColor = new Color(0.05f, 0.1f, 0.35f); d.defaultRimStyle = 3;
            });
            Make("corsa_rossa", d =>
            {
                d.displayName = "Corsa Rossa"; d.maker = "Rossetti"; d.carClass = CarClass.Super; d.price = 145000;
                d.description = "A mid-engined V8 with a flat-plane shriek to 8,500 rpm. Sculpted curves and razor-sharp turn-in.";
                d.topSpeedKmh = 340; d.zeroTo100 = 2.9f; d.powerKW = 530; d.massKg = 1480; d.grip = 1.95f; d.handling = 1.1f; d.brakeTorque = 4500;
                d.drivetrain = Drivetrain.RWD; d.gears = 7; d.redlineRpm = 8500; d.idleRpm = 1000; d.driftiness = 0.6f;
                d.cylinders = 8; d.soundPitch = 1.15f; d.soundRoughness = 0.45f;
                d.length = 4.6f; d.width = 1.98f; d.wheelbase = 2.65f; d.frontOverhangShare = 0.45f; d.wheelRadius = 0.35f; d.tireWidth = 0.31f; d.groundClearance = 0.11f;
                d.noseHeight = 0.58f; d.hoodHeight = 0.83f; d.deckHeight = 1.03f; d.tailHeight = 1.0f; d.roofHeight = 1.2f;
                d.cabinFront = 0.66f; d.cabinRear = 0.38f; d.windscreenShare = 0.5f; d.rearWindowShare = 0.42f; d.roofWidth = 0.66f;
                d.tumblehome = 0.18f; d.squareness = 2.6f; d.fenderBulge = 0.1f; d.noseWidth = 0.84f; d.waist = 0.9f; d.tailWidth = 0.96f;
                d.stockSpoiler = 1; d.headlightStyle = 1; d.taillightStyle = 1; d.sideIntakes = true; d.hoodVents = false; d.exhaustStyle = 1;
                d.defaultColor = new Color(0.78f, 0.02f, 0.02f); d.defaultRimStyle = 0;
            });
            Make("toro_furioso", d =>
            {
                d.displayName = "Toro Furioso"; d.maker = "Taurino"; d.carClass = CarClass.Super; d.price = 160000;
                d.description = "A wedge of carbon and fury with a naturally aspirated V12 behind your head. Sharp angles, scissor-door drama.";
                d.topSpeedKmh = 350; d.zeroTo100 = 2.8f; d.powerKW = 580; d.massKg = 1550; d.grip = 1.95f; d.handling = 1.0f; d.brakeTorque = 4600;
                d.drivetrain = Drivetrain.AWD; d.gears = 7; d.redlineRpm = 9200; d.idleRpm = 1000; d.driftiness = 0.45f;
                d.cylinders = 12; d.soundPitch = 1.1f; d.soundRoughness = 0.5f;
                d.length = 4.8f; d.width = 2.05f; d.wheelbase = 2.7f; d.frontOverhangShare = 0.42f; d.wheelRadius = 0.36f; d.tireWidth = 0.33f; d.groundClearance = 0.11f;
                d.noseHeight = 0.55f; d.hoodHeight = 0.82f; d.deckHeight = 1.02f; d.tailHeight = 0.98f; d.roofHeight = 1.15f;
                d.cabinFront = 0.7f; d.cabinRear = 0.42f; d.windscreenShare = 0.55f; d.rearWindowShare = 0.35f; d.roofWidth = 0.62f;
                d.tumblehome = 0.2f; d.squareness = 4.5f; d.fenderBulge = 0.04f; d.noseWidth = 0.84f; d.waist = 0.92f; d.tailWidth = 0.97f;
                d.stockSpoiler = 2; d.headlightStyle = 0; d.taillightStyle = 2; d.sideIntakes = true; d.hoodVents = true; d.exhaustStyle = 2;
                d.defaultColor = new Color(1f, 0.42f, 0.02f); d.defaultRimStyle = 2;
            });
            Make("halcyon_aero", d =>
            {
                d.displayName = "Halcyon Aero"; d.maker = "Halcyon"; d.carClass = CarClass.Super; d.price = 175000;
                d.description = "A teardrop canopy wrapped around a carbon tub. Feather-light, endlessly agile and devastating on the brakes.";
                d.topSpeedKmh = 341; d.zeroTo100 = 2.8f; d.powerKW = 560; d.massKg = 1420; d.grip = 2.0f; d.handling = 1.15f; d.brakeTorque = 4700;
                d.drivetrain = Drivetrain.RWD; d.gears = 7; d.redlineRpm = 8500; d.idleRpm = 1000; d.driftiness = 0.55f;
                d.cylinders = 8; d.soundPitch = 1.05f; d.soundRoughness = 0.55f;
                d.length = 4.55f; d.width = 1.95f; d.wheelbase = 2.67f; d.frontOverhangShare = 0.44f; d.wheelRadius = 0.35f; d.tireWidth = 0.31f; d.groundClearance = 0.11f;
                d.noseHeight = 0.55f; d.hoodHeight = 0.8f; d.deckHeight = 1.0f; d.tailHeight = 0.95f; d.roofHeight = 1.18f;
                d.cabinFront = 0.72f; d.cabinRear = 0.4f; d.windscreenShare = 0.55f; d.rearWindowShare = 0.4f; d.roofWidth = 0.6f;
                d.tumblehome = 0.22f; d.squareness = 2.5f; d.fenderBulge = 0.09f; d.noseWidth = 0.82f; d.waist = 0.88f; d.tailWidth = 0.95f;
                d.stockSpoiler = 2; d.headlightStyle = 2; d.taillightStyle = 0; d.sideIntakes = true; d.hoodVents = false; d.exhaustStyle = 2;
                d.defaultColor = new Color(0.0f, 0.55f, 0.72f); d.defaultRimStyle = 1;
            });
            Make("nordblitz_phantom", d =>
            {
                d.displayName = "Nordblitz Phantom"; d.maker = "Nordblitz"; d.carClass = CarClass.Hyper; d.price = 380000;
                d.description = "Scandinavian engineering taken to extremes: a 1,340 hp twin-turbo V8, a giant rear wing and astonishing downforce.";
                d.topSpeedKmh = 410; d.zeroTo100 = 2.5f; d.powerKW = 1000; d.massKg = 1420; d.grip = 2.1f; d.handling = 1.1f; d.brakeTorque = 5300;
                d.drivetrain = Drivetrain.RWD; d.gears = 7; d.redlineRpm = 8800; d.idleRpm = 1000; d.driftiness = 0.5f;
                d.cylinders = 8; d.soundPitch = 1.0f; d.soundRoughness = 0.6f;
                d.length = 4.4f; d.width = 2.0f; d.wheelbase = 2.66f; d.frontOverhangShare = 0.44f; d.wheelRadius = 0.36f; d.tireWidth = 0.33f; d.groundClearance = 0.1f;
                d.noseHeight = 0.54f; d.hoodHeight = 0.79f; d.deckHeight = 0.99f; d.tailHeight = 0.95f; d.roofHeight = 1.13f;
                d.cabinFront = 0.7f; d.cabinRear = 0.42f; d.windscreenShare = 0.56f; d.rearWindowShare = 0.36f; d.roofWidth = 0.62f;
                d.tumblehome = 0.2f; d.squareness = 3.2f; d.fenderBulge = 0.11f; d.noseWidth = 0.83f; d.waist = 0.88f; d.tailWidth = 0.95f;
                d.stockSpoiler = 3; d.headlightStyle = 0; d.taillightStyle = 1; d.sideIntakes = true; d.hoodVents = true; d.exhaustStyle = 2;
                d.defaultColor = new Color(0.93f, 0.94f, 0.95f); d.defaultRimStyle = 1;
            });
            Make("velocity_apex", d =>
            {
                d.displayName = "Velocity Apex"; d.maker = "Velocity Motors"; d.carClass = CarClass.Hyper; d.price = 420000;
                d.description = "The flagship. Sixteen cylinders, four turbochargers and 420 km/h of effortless, luxurious speed.";
                d.topSpeedKmh = 420; d.zeroTo100 = 2.4f; d.powerKW = 1100; d.massKg = 1950; d.grip = 2.15f; d.handling = 0.95f; d.brakeTorque = 5600;
                d.drivetrain = Drivetrain.AWD; d.gears = 7; d.redlineRpm = 7000; d.idleRpm = 900; d.driftiness = 0.3f;
                d.cylinders = 16; d.soundPitch = 0.8f; d.soundRoughness = 0.35f;
                d.length = 4.55f; d.width = 2.04f; d.wheelbase = 2.71f; d.frontOverhangShare = 0.48f; d.wheelRadius = 0.37f; d.tireWidth = 0.34f; d.groundClearance = 0.11f;
                d.noseHeight = 0.6f; d.hoodHeight = 0.85f; d.deckHeight = 1.03f; d.tailHeight = 0.98f; d.roofHeight = 1.21f;
                d.cabinFront = 0.66f; d.cabinRear = 0.36f; d.windscreenShare = 0.5f; d.rearWindowShare = 0.42f; d.roofWidth = 0.66f;
                d.tumblehome = 0.18f; d.squareness = 2.4f; d.fenderBulge = 0.1f; d.noseWidth = 0.8f; d.waist = 0.9f; d.tailWidth = 0.98f;
                d.stockSpoiler = 1; d.headlightStyle = 2; d.taillightStyle = 0; d.sideIntakes = true; d.hoodVents = true; d.exhaustStyle = 2;
                d.defaultColor = new Color(0.04f, 0.12f, 0.45f); d.defaultRimStyle = 2;
            });

            // CAR_STYLE.md flagship. Generated placeholder until the licensed model is imported
            // (Velocity X > Import Car Model), which keeps these stats and swaps the body.
            Make("vx01_phantom", d =>
            {
                d.displayName = "VX-01 Phantom"; d.maker = "Velocity X"; d.carClass = CarClass.Hyper; d.price = 500000;
                d.description = "The house hypercar. Carbon tub, active aero and a twin-turbo V8 hybrid. Extremely low, extremely wide, extremely fast.";
                d.topSpeedKmh = 410; d.zeroTo100 = 2.3f; d.powerKW = 1050; d.massKg = 1520; d.grip = 2.25f; d.handling = 1.1f; d.brakeTorque = 5800;
                d.drivetrain = Drivetrain.AWD; d.gears = 8; d.redlineRpm = 9200; d.idleRpm = 1000; d.driftiness = 0.35f;
                d.cylinders = 8; d.soundPitch = 1.1f; d.soundRoughness = 0.5f;
                d.length = 4.7f; d.width = 2.06f; d.wheelbase = 2.74f; d.frontOverhangShare = 0.5f; d.wheelRadius = 0.355f; d.tireWidth = 0.33f; d.groundClearance = 0.09f;
                d.noseHeight = 0.5f; d.hoodHeight = 0.76f; d.deckHeight = 0.98f; d.tailHeight = 0.95f; d.roofHeight = 1.14f;
                d.cabinFront = 0.68f; d.cabinRear = 0.4f; d.windscreenShare = 0.55f; d.rearWindowShare = 0.38f; d.roofWidth = 0.6f;
                d.tumblehome = 0.2f; d.squareness = 2.7f; d.fenderBulge = 0.12f; d.noseWidth = 0.76f; d.waist = 0.86f; d.tailWidth = 0.97f;
                d.stockSpoiler = 2; d.headlightStyle = 1; d.taillightStyle = 0; d.sideIntakes = true; d.hoodVents = true; d.exhaustStyle = 1;
                d.defaultColor = new Color(1f, 0.8f, 0.0f); d.defaultRimStyle = 2;
            });
            // Original front-engine 2+2 performance coupe (Blender: Art/Cars/NoctisGT). The intro's hero car.
            // VXCarImport assigns its modelPrefab once the FBX exists; until then the generated body is used.
            Make("noctis_gt", d =>
            {
                d.displayName = "Noctis GT"; d.maker = "Velocity X"; d.carClass = CarClass.Sports; d.price = 180000;
                d.description = "A front-engined 2+2 grand tourer in matte black. Twin-turbo straight-six, rear-wheel drive, long power-dome hood.";
                d.topSpeedKmh = 300; d.zeroTo100 = 3.6f; d.powerKW = 390; d.massKg = 1720; d.grip = 1.75f; d.handling = 1.0f; d.brakeTorque = 4600;
                d.drivetrain = Drivetrain.RWD; d.gears = 8; d.redlineRpm = 7400; d.idleRpm = 850; d.driftiness = 0.55f;
                d.cylinders = 6; d.soundPitch = 0.95f; d.soundRoughness = 0.45f;
                d.length = 4.80f; d.width = 1.92f; d.wheelbase = 2.86f; d.frontOverhangShare = 0.45f; d.wheelRadius = 0.345f; d.tireWidth = 0.29f; d.groundClearance = 0.12f;
                d.noseHeight = 0.62f; d.hoodHeight = 0.86f; d.deckHeight = 1.0f; d.tailHeight = 0.98f; d.roofHeight = 1.38f;
                d.cabinFront = 0.52f; d.cabinRear = 0.3f; d.windscreenShare = 0.5f; d.rearWindowShare = 0.5f; d.roofWidth = 0.72f;
                d.tumblehome = 0.16f; d.squareness = 2.4f; d.fenderBulge = 0.08f; d.noseWidth = 0.84f; d.waist = 0.9f; d.tailWidth = 0.95f;
                d.stockSpoiler = 0; d.headlightStyle = 0; d.taillightStyle = 1; d.sideIntakes = false; d.hoodVents = false; d.exhaustStyle = 0;
                d.defaultColor = new Color(0.035f, 0.035f, 0.038f); d.defaultFinish = 3; d.defaultRimStyle = 3;
                d.defaultCaliperColor = new Color(0.85f, 0.06f, 0.04f); d.defaultRimColor = new Color(0.03f, 0.03f, 0.032f);
            });

            string catPath = Root + "/Resources/VehicleCatalog.asset";
            var cat = AssetDatabase.LoadAssetAtPath<VehicleCatalog>(catPath);
            if (cat == null) { cat = ScriptableObject.CreateInstance<VehicleCatalog>(); AssetDatabase.CreateAsset(cat, catPath); }
            cat.vehicles = list;
            EditorUtility.SetDirty(cat);
            AssetDatabase.SaveAssets();
            return cat;
        }

        // ------------------------------------------------------------------ post-processing

        public static VolumeProfile Profile(string name, bool menu)
        {
            string path = $"{Root}/Settings/{name}.asset";
            AssetDatabase.DeleteAsset(path);
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(p, path);

            T Add<T>() where T : VolumeComponent
            {
                var c = p.Add<T>(true);
                c.name = typeof(T).Name;
                AssetDatabase.AddObjectToAsset(c, p);
                return c;
            }
            var tone = Add<Tonemapping>(); tone.mode.Override(TonemappingMode.ACES);
            var bloom = Add<Bloom>(); bloom.threshold.Override(menu ? 1.15f : 1.3f); bloom.intensity.Override(menu ? 0.5f : 0.28f);   // subtle: no glowing blobs on snow and paint bloom.scatter.Override(0.72f);
            bloom.highQualityFiltering.Override(true);
            var ca = Add<ColorAdjustments>(); ca.postExposure.Override(menu ? 0.2f : 0.1f); ca.contrast.Override(menu ? 16f : 12f); ca.saturation.Override(menu ? 6f : 10f);
            var wb = Add<WhiteBalance>(); wb.temperature.Override(0);
            var vig = Add<Vignette>(); vig.intensity.Override(menu ? 0.38f : 0.24f); vig.smoothness.Override(0.45f);
            var lgg = Add<LiftGammaGain>(); lgg.lift.Override(new Vector4(1f, 1f, 1.02f, 0f)); lgg.gain.Override(new Vector4(1.02f, 1f, 0.98f, 0f));
            var dof = Add<DepthOfField>(); dof.mode.Override(DepthOfFieldMode.Bokeh); dof.focusDistance.Override(5f); dof.aperture.Override(2.8f); dof.focalLength.Override(70f); dof.active = false;
            var chroma = Add<ChromaticAberration>(); chroma.intensity.Override(menu ? 0.08f : 0f);
            if (!menu)
            {
                var mb = Add<MotionBlur>(); mb.intensity.Override(0.12f); mb.quality.Override(MotionBlurQuality.Low); mb.clamp.Override(0.02f);
                var lens = Add<LensDistortion>(); lens.intensity.Override(0f);
            }
            EditorUtility.SetDirty(p);
            AssetDatabase.SaveAssets();
            return p;
        }
    }
}
