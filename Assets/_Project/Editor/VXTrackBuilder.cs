using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace VelocityX.EditorTools
{
    /// <summary>
    /// Generates the "Coastline" open-world scene: terrain with sea, beach, forest and
    /// mountains, a 4 km circuit (road, kerbs, guard rails), a small city, the start
    /// area with grandstand and gantry, trees, rocks, lighting and the race systems.
    /// </summary>
    public static class VXTrackBuilder
    {
        const float HW = 7f;                     // road half width
        const float TerrainSize = 2000f;
        const float TerrainBase = -30f, TerrainHeight = 340f;
        const int HeightRes = 1025;
        const string Gen = VXAssets.Root + "/Generated";

        static readonly Vector3[] CoastControl =
        {
            new Vector3(-300, 0, -330), new Vector3(-100, 0, -336), new Vector3(120, 0, -331), new Vector3(330, 0, -312),
            new Vector3(468, 0, -236), new Vector3(512, 0, -100), new Vector3(512, 0, 80), new Vector3(500, 0, 240),
            new Vector3(430, 0, 362), new Vector3(280, 0, 420), new Vector3(120, 0, 382), new Vector3(10, 0, 300),
            new Vector3(-110, 0, 362), new Vector3(-250, 0, 425), new Vector3(-392, 0, 345), new Vector3(-432, 0, 200),
            new Vector3(-382, 0, 90), new Vector3(-440, 0, -40), new Vector3(-472, 0, -180), new Vector3(-420, 0, -292),
        };

        /// <summary>Everything that differs between tracks. The rest of the builder is shared.</summary>
        public class TrackDef
        {
            public string id, displayName, region;
            public Vector3[] control;
            public Vector2 startNear;
            public System.Func<float, float, float> natural;      // final terrain height
            public System.Func<float, float, float> roadBase;     // height the road follows (null = natural)
            public System.Func<float, float, float> city;         // 0..1 city mask
            public float waterLevel;
            public Rect waterRect;                                 // xz extents of the water plane
            public bool roadLamps;                                 // lamps along the whole road
            public bool coastTrees;                                // no trees south of the coastline
            public string sun = "50,130";
            // Snowy alpine look: snow/rock terrain, snow-capped far mountains, a hero peak, snow sky
            public bool alpine;
            public string skyHdri = "qwantani_noon_puresky";
            public float dayFog = 0.0011f;
        }

        static TrackDef def;
        public static TrackDef Coastline => new TrackDef
        {
            id = "Coastline", displayName = "Coastline Circuit", region = "Coast, city and forest",
            control = CoastControl, startNear = new Vector2(-60, -333),
            natural = CoastNatural, city = CoastCity,
            waterLevel = 0f, waterRect = new Rect(-3500, -4200, 7000, 3900), coastTrees = true,
        };

        static TrackDef current => def;
        static TrackPath path;
        static float[,] roadDist, roadY;      // per heightmap sample
        static int[,] roadIdx;                // nearest path sample per heightmap sample
        static readonly List<Vector2Int> tunnels = new List<Vector2Int>(), bridges = new List<Vector2Int>();
        static float[] structure;             // 1 inside a tunnel or bridge span, eased at the ends
        static VXMeshStore store;
        static System.Random rng;

        // ================================================================ natural terrain

        static float S(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }

        static float Fbm(float x, float z, int oct, float freq, float seed)
        {
            float s = 0, a = 0.5f, n = 0;
            for (int i = 0; i < oct; i++)
            {
                s += Mathf.PerlinNoise(x * freq + seed, z * freq + seed * 1.37f) * a;
                n += a; a *= 0.5f; freq *= 2.03f;
            }
            return s / n;
        }

        static float Ridge(float x, float z, int oct, float freq, float seed)
        {
            float s = 0, a = 0.5f, n = 0;
            for (int i = 0; i < oct; i++)
            {
                float v = 1f - Mathf.Abs(Mathf.PerlinNoise(x * freq + seed, z * freq - seed) * 2f - 1f);
                s += v * v * a;
                n += a; a *= 0.5f; freq *= 2.1f;
            }
            return s / n;
        }

        public static float CityMask(float x, float z) => def.city != null ? def.city(x, z) : 0f;
        public static float Natural(float x, float z) => def.natural(x, z);
        static float RoadBase(float x, float z) => def.roadBase != null ? def.roadBase(x, z) : def.natural(x, z);

        static float CoastCity(float x, float z)
        {
            float mx = S(400, 450, x) * (1 - S(640, 700, x));
            float mz = S(-210, -160, z) * (1 - S(290, 340, z));
            return mx * mz;
        }

        static float CoastNatural(float x, float z)
        {
            float h = 8f + (Fbm(x, z, 4, 0.0022f, 11.3f) - 0.5f) * 26f;
            float north = S(380, 950, z), west = S(-520, -980, x), east = S(680, 980, x);
            float m = Mathf.Max(north, Mathf.Max(west, east));
            h += m * (40f + 270f * Ridge(x, z, 5, 0.0016f, 37.1f));
            float hills = S(-150, 250, z) * (1 - S(150, 450, x));
            h += hills * Fbm(x, z, 3, 0.004f, 71.7f) * 48f;
            float coast = S(-360, -480, z);
            h = Mathf.Lerp(h, -18f, coast);
            h = Mathf.Lerp(h, 7f, CoastCity(x, z));
            return h;
        }

        // ================================================================ entry

        public static void Build() => Build(Coastline);

        public static void Build(TrackDef d)
        {
            def = d;
            rng = new System.Random(1234);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            store = new VXMeshStore($"{Gen}/Meshes/{d.id}.asset");

            BuildPath();
            FindStructures();
            var terrain = BuildTerrain(out var tdata);
            var mats = MakeMaterials();
            var env = new GameObject("Environment").transform;

            BuildRoad(env, mats);
            BuildRails(env, mats);
            var nightLights = new List<Light>();
            BuildCity(env, mats, nightLights);
            var startLights = BuildStartArea(env, mats, out var gantry);
            BuildTunnels(env, mats, nightLights);
            BuildBridges(env, mats);
            BuildSigns(env, mats);
            BuildTrees(terrain, tdata);
            BuildRocks(env, mats);
            BuildSea(env, mats);
            BuildFarMountains(env, mats);
            store.Save();

            // ---- lighting, camera, post
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.85f;
            sun.intensity = 2f;
            var sunAng = d.sun.Split(',');
            sunGo.transform.rotation = Quaternion.Euler(float.Parse(sunAng[0]), float.Parse(sunAng[1]), 0);

            var volGo = new GameObject("PostProcessing");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = VXAssets.Profile("RaceVolume", false);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.2f; cam.farClipPlane = 6500f; cam.fieldOfView = 60;
            camGo.AddComponent<AudioListener>();
            var camData = cam.GetUniversalAdditionalCameraData();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var carCam = camGo.AddComponent<CarCamera>();
            carCam.volume = vol;
            camGo.transform.position = path.points[0] + new Vector3(0, 30, -40);

            // ---- environment controller
            var envCtl = new GameObject("EnvironmentController").AddComponent<EnvironmentController>();
            envCtl.sun = sun;
            envCtl.skyDay = SkyMat("Sky_Day_" + d.id, d.skyHdri, 1f);
            envCtl.skySunset = SkyMat("Sky_Sunset", "qwantani_sunset_puresky", 1f);
            envCtl.skyNight = SkyMat("Sky_Night", "qwantani_night_puresky", 1f);
            envCtl.skyOvercast = SkyMat("Sky_Overcast", "kloofendal_overcast_puresky", 1f);
            envCtl.reflDay = VXAssets.Hdri(d.skyHdri);
            envCtl.daySunEuler = new Vector3(float.Parse(sunAng[0]), float.Parse(sunAng[1]), 0);
            envCtl.dayFogDensity = d.dayFog;
            if (d.alpine)
            {
                envCtl.dayFogColor = new Color(0.62f, 0.72f, 0.86f);
                envCtl.dayAmbientGround = new Color(0.55f, 0.57f, 0.6f);   // light bouncing off the snow
                envCtl.dayAmbientSky = new Color(0.42f, 0.55f, 0.78f);
            }
            envCtl.reflSunset = VXAssets.Hdri("qwantani_sunset_puresky");
            envCtl.reflNight = VXAssets.Hdri("qwantani_night_puresky");
            envCtl.reflOvercast = VXAssets.Hdri("kloofendal_overcast_puresky");
            envCtl.terrain = terrain;
            envCtl.roadMaterials = new[] { mats["road"], mats["lines"], mats["kerb"] };
            envCtl.nightEmissives = new[] { mats["lampGlow"], mats["facade0"], mats["facade1"], mats["facade2"], mats["led"] };
            envCtl.water = mats["water"];
            envCtl.frozenWater = d.alpine;
            if (d.alpine) envCtl.dayPostExposure = -0.25f;   // snow is bright: expose for it
            envCtl.volume = vol;
            envCtl.nightLights = nightLights.ToArray();
            RenderSettings.skybox = d.alpine ? envCtl.skyDay : envCtl.skySunset;
            RenderSettings.sun = sun;

            // ---- race systems
            var trackGo = new GameObject("RaceTrack");
            var track = trackGo.AddComponent<RaceTrack>();
            track.path = path;
            track.startGantry = gantry;
            track.startLights = startLights;
            track.trackId = d.id;
            track.displayName = d.displayName;
            track.trackName = d.displayName.ToUpperInvariant();
            // Checkpoints split the lap into eight sectors; a lap only counts when all are passed.
            track.checkpoints = new float[8];
            for (int k = 0; k < 8; k++) track.checkpoints[k] = path.length * (k + 0.5f) / 8f;
            var rmGo = new GameObject("RaceManager");
            var rm = rmGo.AddComponent<RaceManager>();
            rm.track = track; rm.carCamera = carCam; rm.environment = envCtl; rm.volume = vol;

            Directory.CreateDirectory(VXAssets.Root + "/Scenes/Racing");
            EditorSceneManager.SaveScene(scene, $"{VXAssets.Root}/Scenes/Racing/{d.id}.unity");
            Debug.Log($"[VX] {d.id} built. Track length {path.length:0} m, {path.points.Length} samples, tunnels {tunnels.Count}, bridges {bridges.Count}.");
        }

        static Material SkyMat(string name, string hdri, float exposure)
        {
            var m = new Material(Shader.Find("Skybox/Cubemap"));
            m.SetTexture("_Tex", VXAssets.Hdri(hdri));
            m.SetFloat("_Exposure", exposure);
            return VXAssets.SaveMat(m, Gen + "/Materials", name);
        }

        // ================================================================ path

        static void BuildPath()
        {
            path = TrackPath.FromControlPoints(def.control, 2f, HW);
            // Start line half-way along the coastal straight.
            int start = 0; float best = float.MaxValue;
            for (int i = 0; i < path.points.Length; i++)
            {
                float d = (new Vector2(path.points[i].x, path.points[i].z) - def.startNear).sqrMagnitude;
                if (d < best) { best = d; start = i; }
            }
            var rot = new Vector3[path.points.Length];
            for (int i = 0; i < rot.Length; i++) rot[i] = path.points[(i + start) % rot.Length];
            // Heights follow the land, heavily smoothed for gentle gradients.
            float minY = def.waterLevel + 3f;
            for (int i = 0; i < rot.Length; i++) rot[i].y = Mathf.Max(minY, RoadBase(rot[i].x, rot[i].z));
            int n = rot.Length;
            for (int pass = 0; pass < 6; pass++)
            {
                var h = new float[n];
                for (int i = 0; i < n; i++)
                {
                    float sum = 0; int c = 0;
                    for (int k = -45; k <= 45; k++) { sum += rot[(i + k + n) % n].y; c++; }
                    h[i] = sum / c;
                }
                for (int i = 0; i < n; i++) rot[i].y = Mathf.Max(minY, h[i]);
            }
            path.points = rot;
            path.Recalculate();
        }

        static float Radius(int i)
        {
            int n = path.points.Length;
            Vector3 a = path.points[(i - 10 + n) % n], b = path.points[i], c = path.points[(i + 10) % n];
            a.y = b.y = c.y = 0;
            float ab = Vector3.Distance(a, b), bc = Vector3.Distance(b, c), ca = Vector3.Distance(c, a);
            float area2 = Vector3.Cross(b - a, c - a).magnitude;
            return area2 < 1e-3f ? 10000f : ab * bc * ca / (2f * area2);
        }

        static float TurnSign(int i)
        {
            int n = path.points.Length;
            Vector3 t0 = path.points[(i + 1) % n] - path.points[(i - 1 + n) % n];
            Vector3 t1 = path.points[(i + 9) % n] - path.points[(i + 7) % n];
            return Mathf.Sign(Vector3.Cross(t0, t1).y);    // +1 turning right
        }

        static Vector3 Right(int i)
        {
            int n = path.points.Length;
            Vector3 t = path.points[(i + 1) % n] - path.points[(i - 1 + n) % n]; t.y = 0;
            return Vector3.Cross(Vector3.up, t.normalized).normalized;
        }

        static Vector3 Tangent(int i)
        {
            int n = path.points.Length;
            return (path.points[(i + 1) % n] - path.points[(i - 1 + n) % n]).normalized;
        }

        // ================================================================ terrain

        static Terrain BuildTerrain(out TerrainData td)
        {
            int R = HeightRes;
            float cell = TerrainSize / (R - 1);
            var h = new float[R, R];
            roadDist = new float[R, R];
            roadY = new float[R, R];
            for (int j = 0; j < R; j++)
                for (int i = 0; i < R; i++)
                {
                    roadDist[j, i] = 1e6f;
                    h[j, i] = Natural(-1000 + i * cell, -1000 + j * cell);
                }
            // Rasterise the road's influence around every path sample.
            float reach = HW + 50f;
            int rs = Mathf.CeilToInt(reach / cell);
            roadIdx = new int[R, R];
            int pi = 0;
            foreach (var p in path.points)
            {
                int ci = Mathf.RoundToInt((p.x + 1000) / cell), cj = Mathf.RoundToInt((p.z + 1000) / cell);
                for (int j = Mathf.Max(0, cj - rs); j <= Mathf.Min(R - 1, cj + rs); j++)
                    for (int i = Mathf.Max(0, ci - rs); i <= Mathf.Min(R - 1, ci + rs); i++)
                    {
                        float dx = -1000 + i * cell - p.x, dz = -1000 + j * cell - p.z;
                        float d = Mathf.Sqrt(dx * dx + dz * dz);
                        if (d < roadDist[j, i]) { roadDist[j, i] = d; roadY[j, i] = p.y; roadIdx[j, i] = pi; }
                    }
                pi++;
            }
            for (int j = 0; j < R; j++)
                for (int i = 0; i < R; i++)
                {
                    float d = roadDist[j, i];
                    if (d > reach) continue;
                    float w = 1f - S(HW + 1.5f, HW + 42f, d);
                    // Under bridges and over tunnels the land keeps its natural shape.
                    float keep = StructureWeight(roadIdx[j, i]);
                    w *= 1f - keep;
                    float target = roadY[j, i] - (d < HW + 1.6f ? 0.16f : 0.25f);
                    h[j, i] = Mathf.Lerp(h[j, i], target, w);
                }

            var norm = new float[R, R];
            for (int j = 0; j < R; j++) for (int i = 0; i < R; i++) norm[j, i] = Mathf.Clamp01((h[j, i] - TerrainBase) / TerrainHeight);

            td = new TerrainData();
            td.heightmapResolution = R;
            td.size = new Vector3(TerrainSize, TerrainHeight, TerrainSize);
            td.SetHeights(0, 0, norm);
            // Open the tunnel mouths: holes where the hillside would block the portal.
            if (tunnels.Count > 0)
            {
                var holes = new bool[R - 1, R - 1];
                for (int j = 0; j < R - 1; j++) for (int i = 0; i < R - 1; i++) holes[j, i] = true;
                int holeCount = 0;
                for (int j = 0; j < R - 1; j++)
                    for (int i = 0; i < R - 1; i++)
                    {
                        if (roadDist[j, i] > HW + 4f) continue;
                        int idx = roadIdx[j, i];
                        foreach (var tun in tunnels)
                            if (InSpan(idx, tun.x, tun.y) && h[j, i] > roadY[j, i] + 0.5f) { holes[j, i] = false; holeCount++; break; }
                    }
                td.SetHoles(0, 0, holes);
                Debug.Log($"[VX] Terrain holes for tunnels: {holeCount}");
            }
            td.alphamapResolution = 1024;
            td.baseMapResolution = 1024;

            // Layers
            Directory.CreateDirectory(Gen + "/Terrain");
            TerrainLayer Layer(string name, string tex, float tile, float smooth, float bright = 1f)
            {
                string lp = $"{Gen}/Terrain/{name}.terrainlayer";
                AssetDatabase.DeleteAsset(lp);
                var l = new TerrainLayer
                {
                    diffuseTexture = VXAssets.Tex(tex + "_diff"),
                    normalMapTexture = VXAssets.Tex(tex + "_nor"),
                    tileSize = new Vector2(tile, tile),
                    smoothness = smooth,
                    normalScale = 1f,
                    diffuseRemapMax = new Vector4(bright, bright, bright * 1.03f, 1f),
                    // Without a mask map URP reads smoothness from the colour texture's alpha (1 for JPGs),
                    // which made snow and rock glint like glass. A flat mask gives: no metal, full AO, mid height, low smoothness.
                    maskMapTexture = FlatMask(name, smooth),
                };
                AssetDatabase.CreateAsset(l, lp);
                return l;
            }
            td.terrainLayers = def.alpine ? new[]
            {
                Layer("Snow", "snow", 9, 0.05f, 0.82f),
                Layer("AlpineRock", "alprockg", 16, 0.12f),
                Layer("SnowRock", "snowrock", 14, 0.08f),
                // Same snow photo at a much larger scale; blending it with the small one hides the repeat.
                Layer("SnowLarge", "snow", 37, 0.05f, 0.78f),
            } : new[]
            {
                Layer("Grass", "grass", 16, 0.05f),
                Layer("Rock", "rock", 24, 0.15f),
                Layer("Sand", "sand", 10, 0.1f),
                Layer("Concrete", "concrete", 8, 0.2f),
            };

            int A = td.alphamapResolution;
            var alpha = new float[A, A, 4];
            float acell = TerrainSize / A;
            for (int j = 0; j < A; j++)
                for (int i = 0; i < A; i++)
                {
                    float x = -1000 + (i + 0.5f) * acell, z = -1000 + (j + 0.5f) * acell;
                    int hi = Mathf.Clamp(Mathf.RoundToInt((x + 1000) / cell), 1, R - 2), hj = Mathf.Clamp(Mathf.RoundToInt((z + 1000) / cell), 1, R - 2);
                    float y = h[hj, hi];
                    float dx = (h[hj, hi + 1] - h[hj, hi - 1]) / (2 * cell), dz = (h[hj + 1, hi] - h[hj - 1, hi]) / (2 * cell);
                    float slope = Mathf.Atan(Mathf.Sqrt(dx * dx + dz * dz)) * Mathf.Rad2Deg;
                    float rd = roadDist[hj, hi];
                    float noise = Mathf.PerlinNoise(x * 0.02f + 5, z * 0.02f + 9);

                    if (def.alpine)
                    {
                        // Snow on everything that is not steep; bare rock on cliffs; dirty snow on mid slopes
                        // and along the road shoulder (ploughed edge).
                        float n2 = Mathf.PerlinNoise(x * 0.045f + 1.3f, z * 0.045f + 2.1f);
                        float cliff = S(31, 43, slope + (noise - 0.5f) * 12f);
                        float mix = Mathf.Clamp01(S(17, 29, slope) * 0.9f + S(0.62f, 0.82f, n2) * 0.45f);
                        float shoulder = 1 - S(HW + 0.8f, HW + 3.2f, rd);
                        mix = Mathf.Max(mix, shoulder * 0.9f);
                        float snowW = (1 - cliff) * (1 - mix);
                        mix *= 1 - cliff;
                        // Split the snow between the two scales with soft, large noise patches.
                        float big = S(0.3f, 0.7f, Mathf.PerlinNoise(x * 0.011f + 17f, z * 0.011f + 4f)) * 0.75f;
                        float snowSmall = snowW * (1 - big), snowLarge = snowW * big;
                        float sumA = snowW + cliff + mix + 1e-5f;
                        alpha[j, i, 0] = snowSmall / sumA; alpha[j, i, 1] = cliff / sumA; alpha[j, i, 2] = mix / sumA; alpha[j, i, 3] = snowLarge / sumA;
                        continue;
                    }
                    float rock = S(26, 38, slope) + S(150, 230, y) * 0.7f + S(0.62f, 0.75f, noise) * S(40, 90, y) * 0.5f;
                    float sand = S(10, 2.5f, y) * S(-250, -340, z) + (1 - S(HW + 1, HW + 4.5f, rd)) * 0.9f;
                    float concrete = CityMask(x, z) * (rd > HW + 4 ? 1f : 0.2f);
                    float grass = 0.6f + noise * 0.4f;
                    rock = Mathf.Clamp01(rock); sand = Mathf.Clamp01(sand); concrete = Mathf.Clamp01(concrete);
                    grass *= (1 - rock) * (1 - sand) * (1 - concrete);
                    float sum = grass + rock + sand + concrete + 1e-5f;
                    alpha[j, i, 0] = grass / sum; alpha[j, i, 1] = rock / sum; alpha[j, i, 2] = sand / sum; alpha[j, i, 3] = concrete / sum;
                }
            td.SetAlphamaps(0, 0, alpha);

            // Grass tufts on the grass layer, thicker near the road where the camera sees them.
            var grassTex = VXTextures.GrassBlades();
            td.detailPrototypes = new[]
            {
                new DetailPrototype
                {
                    renderMode = DetailRenderMode.Grass,
                    prototypeTexture = grassTex,
                    usePrototypeMesh = false,
                    minWidth = 0.6f, maxWidth = 1.2f, minHeight = 0.35f, maxHeight = 0.8f,
                    healthyColor = new Color(0.72f, 0.82f, 0.5f), dryColor = new Color(0.78f, 0.7f, 0.42f),
                    noiseSpread = 0.3f,
                },
            };
            const int DR = 1024;
            td.SetDetailResolution(DR, 32);
            var dens = new int[DR, DR];
            float dcell = TerrainSize / DR;
            for (int j = 0; j < DR; j++)
                for (int i = 0; i < DR; i++)
                {
                    int ai = Mathf.Clamp(i * A / DR, 0, A - 1), aj = Mathf.Clamp(j * A / DR, 0, A - 1);
                    float g = alpha[aj, ai, 0];
                    float x = -1000 + (i + 0.5f) * dcell, z = -1000 + (j + 0.5f) * dcell;
                    int hi = Mathf.Clamp(Mathf.RoundToInt((x + 1000) / cell), 0, R - 1), hj = Mathf.Clamp(Mathf.RoundToInt((z + 1000) / cell), 0, R - 1);
                    float rd = roadDist[hj, hi];
                    if (def.alpine || rd < HW + 2.5f || g < 0.35f) continue;
                    float n = Mathf.PerlinNoise(x * 0.08f + 3, z * 0.08f + 7);
                    dens[j, i] = Mathf.RoundToInt(g * (2f + n * 6f));
                }
            td.SetDetailLayer(0, 0, 0, dens);
            td.wavingGrassAmount = 0.25f; td.wavingGrassSpeed = 0.4f; td.wavingGrassStrength = 0.3f;
            td.wavingGrassTint = new Color(0.8f, 0.85f, 0.7f);

            string tdPath = $"{Gen}/Terrain/{def.id}Terrain.asset";
            AssetDatabase.DeleteAsset(tdPath);
            AssetDatabase.CreateAsset(td, tdPath);

            var go = Terrain.CreateTerrainGameObject(td);
            go.name = "Terrain";
            go.transform.position = new Vector3(-1000, TerrainBase, -1000);
            var t = go.GetComponent<Terrain>();
            var tmat = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));
            t.materialTemplate = VXAssets.SaveMat(tmat, Gen + "/Materials", "TerrainLit");
            t.drawInstanced = true;
            t.heightmapPixelError = 5;
            t.basemapDistance = 400;
            t.treeDistance = 600;
            t.treeBillboardDistance = 2000;
            t.treeMaximumFullLODCount = 300;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            return t;
        }

        static Texture2D FlatMask(string name, float smooth)
        {
            string path = $"{Gen}/Terrain/{name}_Mask.png";
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, false, true);
            var px = new Color[16];
            for (int i = 0; i < 16; i++) px[i] = new Color(0f, 1f, 0.5f, smooth);
            t.SetPixels(px); t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            AssetDatabase.ImportAsset(path);
            if (AssetImporter.GetAtPath(path) is TextureImporter ti) { ti.sRGBTexture = false; ti.mipmapEnabled = false; ti.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static float TerrainHeightAt(float x, float z)
        {
            // Matches the blended terrain closely enough for placing props.
            int R = HeightRes; float cell = TerrainSize / (R - 1);
            int i = Mathf.Clamp(Mathf.RoundToInt((x + 1000) / cell), 0, R - 1), j = Mathf.Clamp(Mathf.RoundToInt((z + 1000) / cell), 0, R - 1);
            float n = Natural(x, z);
            float d = roadDist[j, i];
            if (d > HW + 50f) return n;
            float w = (1f - S(HW + 1.5f, HW + 42f, d)) * (1f - StructureWeight(roadIdx[j, i]));
            return Mathf.Lerp(n, roadY[j, i] - 0.2f, w);
        }

        static float RoadDistAt(float x, float z)
        {
            int R = HeightRes; float cell = TerrainSize / (R - 1);
            int i = Mathf.Clamp(Mathf.RoundToInt((x + 1000) / cell), 0, R - 1), j = Mathf.Clamp(Mathf.RoundToInt((z + 1000) / cell), 0, R - 1);
            return roadDist[j, i];
        }

        // ================================================================ materials

        static Dictionary<string, Material> MakeMaterials()
        {
            string f = Gen + "/Materials";
            var m = new Dictionary<string, Material>();
            var asphaltMS = VXTextures.MetalSmoothFromRough(VXAssets.PH + "/Textures/asphalt_rough.jpg", "Asphalt_MS", 0f, 0.85f);
            // Winter roads are lighter (dry, salted); the summer coast road stays darker.
            var roadTint = def.alpine ? new Color(1.12f, 1.12f, 1.16f) : new Color(0.78f, 0.78f, 0.8f);
            var road = VXAssets.LitMat(roadTint, 0.45f, 0f, VXAssets.Tex("asphalt_diff"), VXAssets.Tex("asphalt_nor"), asphaltMS, 0.8f);
            m["road"] = VXAssets.SaveMat(road, f, "Road");
            m["lines"] = VXAssets.SaveMat(VXAssets.LitMat(new Color(0.92f, 0.92f, 0.9f), 0.35f, 0f), f, "RoadLines");
            var kerb = VXAssets.LitMat(Color.white, 0.4f, 0f, VXTextures.Stripes("Kerb", new Color(0.85f, 0.08f, 0.06f), new Color(0.95f, 0.95f, 0.95f), 2));
            m["kerb"] = VXAssets.SaveMat(kerb, f, "Kerb");
            var concMS = VXTextures.MetalSmoothFromRough(VXAssets.PH + "/Textures/concrete_rough.jpg", "Concrete_MS", 0f, 0.6f);
            var tunnelMat = VXAssets.LitMat(new Color(0.62f, 0.6f, 0.57f), 0.25f, 0f, VXAssets.Tex("concrete_diff"), VXAssets.Tex("concrete_nor"));
            m["tunnel"] = VXAssets.SaveMat(tunnelMat, f, "TunnelWall");
            var tl = VXAssets.LitMat(new Color(1f, 0.85f, 0.6f), 0.5f, 0f);
            VXAssets.Emissive(tl, new Color(1f, 0.75f, 0.45f) * 6f);
            m["tunnelLamp"] = VXAssets.SaveMat(tl, f, "TunnelLamp");
            m["chevron"] = VXAssets.SaveMat(VXAssets.LitMat(Color.white, 0.45f, 0f, VXTextures.Chevron()), f, "Chevron");
            m["concrete"] = VXAssets.SaveMat(VXAssets.LitMat(new Color(0.85f, 0.85f, 0.85f), 0.3f, 0f, VXAssets.Tex("concrete_diff"), VXAssets.Tex("concrete_nor"), concMS), f, "Concrete");
            m["rail"] = VXAssets.SaveMat(VXAssets.LitMat(new Color(0.72f, 0.74f, 0.76f), 0.6f, 0.85f), f, "GuardRail");
            m["metalDark"] = VXAssets.SaveMat(VXAssets.LitMat(new Color(0.08f, 0.085f, 0.09f), 0.55f, 0.7f), f, "MetalDark");
            var glow = VXAssets.LitMat(new Color(1f, 0.95f, 0.85f), 0.5f, 0f);
            VXAssets.Emissive(glow, new Color(1f, 0.82f, 0.55f) * 6f);
            m["lampGlow"] = VXAssets.SaveMat(glow, f, "LampGlow");
            for (int v = 0; v < 3; v++)
            {
                VXTextures.Facade(v, out var alb, out var ms, out var em);
                var fm = VXAssets.LitMat(Color.white, 0.8f, 0.5f, alb, null, ms);
                VXAssets.Emissive(fm, new Color(1f, 0.9f, 0.75f) * 2.2f, em);
                m["facade" + v] = VXAssets.SaveMat(fm, f, "Facade" + v);
            }
            m["roof"] = VXAssets.SaveMat(VXAssets.LitMat(new Color(0.25f, 0.25f, 0.26f), 0.2f, 0f, VXAssets.Tex("concrete_diff")), f, "Roof");
            var water = def.alpine
                ? VXAssets.LitMat(new Color(0.55f, 0.64f, 0.72f), 0.3f, 0f, VXAssets.Tex("snow_diff"), VXTextures.WaterNormal(), null, 0.15f)   // frozen lake
                : VXAssets.LitMat(new Color(0.03f, 0.13f, 0.18f), 0.93f, 0f, null, VXTextures.WaterNormal(), null, 0.6f);
            if (def.alpine) water.SetTextureScale("_BaseMap", new Vector2(40, 40));
            m["water"] = VXAssets.SaveMat(water, f, "Water");
            var rockMS = VXTextures.MetalSmoothFromRough(VXAssets.PH + "/Textures/rock_rough.jpg", "Rock_MS", 0f, 0.7f);
            m["rock"] = def.alpine
                // Grey granite with a dusting of snow tone, matching the mountain cliffs
                ? VXAssets.SaveMat(VXAssets.LitMat(new Color(0.78f, 0.8f, 0.84f), 0.12f, 0f, VXAssets.Tex("alprockg_diff"), VXAssets.Tex("alprockg_nor")), f, "RockAlpine")
                : VXAssets.SaveMat(VXAssets.LitMat(new Color(0.8f, 0.78f, 0.75f), 0.2f, 0f, VXAssets.Tex("rock_diff"), VXAssets.Tex("rock_nor"), rockMS), f, "Rock");
            m["farMountain"] = VXAssets.SaveMat(VXAssets.LitMat(new Color(0.42f, 0.47f, 0.45f), 0.0f, 0f, VXAssets.Tex("grass_diff")), f, "FarMountain");
            m["crowd"] = VXAssets.SaveMat(VXAssets.LitMat(Color.white, 0.1f, 0f, VXTextures.Crowd()), f, "Crowd");
            m["checker"] = VXAssets.SaveMat(VXAssets.LitMat(Color.white, 0.35f, 0f, VXTextures.Checker()), f, "Checker");
            var startLight = VXAssets.LitMat(new Color(0.08f, 0.08f, 0.08f), 0.9f, 0f);
            VXAssets.Emissive(startLight, Color.black);
            m["startLight"] = VXAssets.SaveMat(startLight, f, "StartLight");
            var led = VXAssets.LitMat(new Color(0.02f, 0.02f, 0.03f), 0.8f, 0f);
            VXAssets.Emissive(led, new Color(1f, 0.3f, 0.12f) * 3f);
            m["led"] = VXAssets.SaveMat(led, f, "LedPanel");
            m["bark"] = VXAssets.SaveMat(VXAssets.LitMat(new Color(0.22f, 0.15f, 0.1f), 0.1f, 0f), f, "Bark");
            m["pine"] = VXAssets.SaveMat(VXAssets.Cutout(VXAssets.LitMat(new Color(0.95f, 1f, 0.95f), 0.12f, 0f, VXTextures.FoliageCard(true, 1))), f, "PineNeedles");
            m["pine2"] = VXAssets.SaveMat(VXAssets.Cutout(VXAssets.LitMat(new Color(0.85f, 0.95f, 0.8f), 0.12f, 0f, VXTextures.FoliageCard(true, 2))), f, "PineNeedles2");
            m["leaf"] = VXAssets.SaveMat(VXAssets.Cutout(VXAssets.LitMat(Color.white, 0.18f, 0f, VXTextures.FoliageCard(false, 3))), f, "Leaves");
            m["leaf2"] = VXAssets.SaveMat(VXAssets.Cutout(VXAssets.LitMat(new Color(1f, 0.95f, 0.8f), 0.18f, 0f, VXTextures.FoliageCard(false, 4))), f, "Leaves2");
            return m;
        }

        // ================================================================ helpers

        static GameObject MeshObject(Transform parent, string name, Mesh mesh, Material mat, bool collider, bool shadows = true, bool isStatic = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = store.Add(mesh);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            if (isStatic) GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            return go;
        }

        /// <summary>Strip along the path between two lateral offsets with a cross-section profile.</summary>
        static Mesh Strip(int from, int to, float[] offsets, float[] heights, float[] us, float vScale, string name, float lift = 0f)
        {
            var mb = new MeshBuilder();
            int n = path.points.Length;
            int cols = offsets.Length;
            int count = to - from + 1;
            for (int k = 0; k < count; k++)
            {
                int i = (from + k) % n;
                Vector3 p = path.points[i], r = Right(i);
                float v = (path.distances[i] + (from + k >= n ? path.length : 0)) / vScale;
                for (int c = 0; c < cols; c++)
                {
                    mb.v.Add(p + r * offsets[c] + Vector3.up * (heights[c] + lift));
                    mb.n.Add(Vector3.up);
                    mb.uv.Add(new Vector2(us[c], v));
                }
            }
            for (int k = 0; k < count - 1; k++)
                for (int c = 0; c < cols - 1; c++)
                {
                    int a = k * cols + c, b = a + 1, d = a + cols, e = d + 1;
                    // Facing up: a(k,c) b(k,c+1) d(k+1,c) e(k+1,c+1)
                    mb.tris.Add(a); mb.tris.Add(d); mb.tris.Add(b);
                    mb.tris.Add(b); mb.tris.Add(d); mb.tris.Add(e);
                }
            var m = mb.ToMesh(name);
            m.RecalculateNormals();
            // Make sure the strip faces up (winding depends on the right vector)
            var nn = m.normals;
            if (nn.Length > 0 && nn[cols / 2].y < 0)
            {
                var t = m.triangles;
                for (int q = 0; q < t.Length; q += 3) { int tmp = t[q + 1]; t[q + 1] = t[q + 2]; t[q + 2] = tmp; }
                m.triangles = t;
                m.RecalculateNormals();
            }
            m.RecalculateTangents();
            return m;
        }

        // ================================================================ road

        static void BuildRoad(Transform env, Dictionary<string, Material> mats)
        {
            var root = new GameObject("Road").transform;
            root.SetParent(env);
            int n = path.points.Length;
            const int chunk = 100;
            float[] off = { -HW - 1.6f, -HW, -HW * 0.5f, 0, HW * 0.5f, HW, HW + 1.6f };
            float[] hgt = { -0.2f, 0, 0.02f, 0.03f, 0.02f, 0, -0.2f };
            float[] us = { -0.23f, 0, 0.5f, 1f, 1.5f, 2f, 2.23f };
            for (int s = 0; s < n; s += chunk)
            {
                int e = Mathf.Min(s + chunk, n);       // includes the wrap point at the end
                var m = Strip(s, e, off, hgt, us, 7f, "Road" + s);
                MeshObject(root, "Road_" + s, m, mats["road"], true);
                var lines = new MeshBuilder();
                float[] lo = { -HW + 0.35f, -HW + 0.55f };
                float[] ro = { HW - 0.55f, HW - 0.35f };
                var l1 = Strip(s, e, lo, new[] { 0.035f, 0.035f }, new[] { 0f, 1f }, 4f, "LineL");
                var l2 = Strip(s, e, ro, new[] { 0.035f, 0.035f }, new[] { 0f, 1f }, 4f, "LineR");
                lines.AddMesh(l1, Matrix4x4.identity);
                lines.AddMesh(l2, Matrix4x4.identity);
                MeshObject(root, "Lines_" + s, lines.ToMesh("Lines" + s), mats["lines"], false, false);
            }

            // Kerbs on every tight corner
            var kerbs = new MeshBuilder();
            int run = -1;
            for (int i = 0; i <= n; i++)
            {
                bool tight = i < n && Radius(i) < 160f;
                if (tight && run < 0) run = i;
                if ((!tight || i == n) && run >= 0)
                {
                    int a = Mathf.Max(0, run - 6), b = Mathf.Min(n - 1, i + 6);
                    if (b - a > 8)
                    {
                        float[] ko = { HW - 0.45f, HW + 0.2f, HW + 1.3f };
                        float[] kh = { 0.04f, 0.09f, -0.05f };
                        kerbs.AddMesh(Strip(a, b, ko, kh, new[] { 0f, 0.5f, 1f }, 4f, "KerbR"), Matrix4x4.identity);
                        float[] ko2 = { -HW - 1.3f, -HW - 0.2f, -HW + 0.45f };
                        float[] kh2 = { -0.05f, 0.09f, 0.04f };
                        kerbs.AddMesh(Strip(a, b, ko2, kh2, new[] { 0f, 0.5f, 1f }, 4f, "KerbL"), Matrix4x4.identity);
                    }
                    run = -1;
                }
            }
            MeshObject(root, "Kerbs", kerbs.ToMesh("Kerbs"), mats["kerb"], false, false);
        }

        // ================================================================ guard rails

        static void BuildRails(Transform env, Dictionary<string, Material> mats)
        {
            var root = new GameObject("GuardRails").transform;
            root.SetParent(env);
            int n = path.points.Length;
            foreach (int side in new[] { -1, 1 })
            {
                var need = new bool[n];
                for (int i = 0; i < n; i++)
                {
                    Vector3 p = path.points[i];
                    bool city = CityMask(p.x, p.z) > 0.2f;
                    bool startZone = (path.distances[i] < 170f || path.distances[i] > path.length - 170f) && side < 0;
                    if (city || startZone || structure[i] > 0.01f) continue;
                    bool outside = Radius(i) < 260f && TurnSign(i) == -side;
                    Vector3 o = p + Right(i) * side * (HW + 7f);
                    bool drop = Natural(o.x, o.z) < p.y - 2.5f;
                    need[i] = outside || drop;
                }
                // Dilate so rails start before a bend and end after it.
                var dil = new bool[n];
                for (int i = 0; i < n; i++) if (need[i]) for (int k = -25; k <= 25; k++) dil[(i + k + n) % n] = true;
                for (int i = 0; i < n; i++)
                {
                    Vector3 p = path.points[i];
                    bool city = CityMask(p.x, p.z) > 0.2f;
                    bool startZone = (path.distances[i] < 170f || path.distances[i] > path.length - 170f) && side < 0;
                    if (city || startZone || structure[i] > 0.01f) dil[i] = false;
                }

                int runStart = -1;
                for (int i = 0; i <= n; i++)
                {
                    bool on = i < n && dil[i];
                    if (on && runStart < 0) runStart = i;
                    if ((!on || i == n) && runStart >= 0)
                    {
                        if (i - runStart > 6) RailRun(root, mats, runStart, i - 1, side);
                        runStart = -1;
                    }
                }
            }
        }

        static void RailRun(Transform root, Dictionary<string, Material> mats, int a, int b, int side)
        {
            float off = side * (HW + 3.2f);
            // W-beam profile: heights and inward bulges
            float[] hy = { 0.42f, 0.5f, 0.58f, 0.66f, 0.74f, 0.8f };
            float[] hb = { 0f, 0.07f, 0.02f, 0.02f, 0.07f, 0f };
            var beam = new MeshBuilder();
            var posts = new MeshBuilder();
            var col = new MeshBuilder();
            for (int pass = 0; pass < 2; pass++)
            {
                int start = beam.v.Count;
                for (int i = a; i <= b; i++)
                {
                    Vector3 p = path.points[i], r = Right(i);
                    for (int c = 0; c < hy.Length; c++)
                    {
                        beam.v.Add(p + r * (off - side * hb[c]) + Vector3.up * hy[c]);
                        beam.n.Add(-r * side * (pass == 0 ? 1 : -1));
                        beam.uv.Add(new Vector2(c / 5f, i * 0.5f));
                    }
                }
                int cols = hy.Length;
                for (int k = 0; k < b - a; k++)
                    for (int c = 0; c < cols - 1; c++)
                    {
                        int q = start + k * cols + c, w = q + 1, d = q + cols, e = d + 1;
                        bool flip = (pass == 0) == (side > 0);
                        if (flip) { beam.tris.Add(q); beam.tris.Add(d); beam.tris.Add(w); beam.tris.Add(w); beam.tris.Add(d); beam.tris.Add(e); }
                        else { beam.tris.Add(q); beam.tris.Add(w); beam.tris.Add(d); beam.tris.Add(w); beam.tris.Add(e); beam.tris.Add(d); }
                    }
            }
            for (int i = a; i <= b; i += 2)
            {
                Vector3 p = path.points[i], r = Right(i);
                posts.AddBox(p + r * (off + side * 0.12f) + Vector3.up * 0.25f, new Vector3(0.12f, 1.25f, 0.16f), Quaternion.LookRotation(Tangent(i)));
            }
            // Invisible double-sided wall for collisions
            for (int pass = 0; pass < 2; pass++)
            {
                int start = col.v.Count;
                for (int i = a; i <= b; i++)
                {
                    Vector3 p = path.points[i] + Right(i) * off;
                    col.v.Add(p + Vector3.down * 0.6f); col.n.Add(Vector3.up); col.uv.Add(Vector2.zero);
                    col.v.Add(p + Vector3.up * 1.3f); col.n.Add(Vector3.up); col.uv.Add(Vector2.zero);
                }
                for (int k = 0; k < b - a; k++)
                {
                    int q = start + k * 2;
                    if (pass == 0) { col.tris.Add(q); col.tris.Add(q + 1); col.tris.Add(q + 2); col.tris.Add(q + 1); col.tris.Add(q + 3); col.tris.Add(q + 2); }
                    else { col.tris.Add(q); col.tris.Add(q + 2); col.tris.Add(q + 1); col.tris.Add(q + 1); col.tris.Add(q + 2); col.tris.Add(q + 3); }
                }
            }
            var go = MeshObject(root, $"Rail_{side}_{a}", beam.ToMesh($"Rail{side}_{a}"), mats["rail"], false);
            MeshObject(go.transform, "Posts", posts.ToMesh($"Posts{side}_{a}"), mats["metalDark"], false);
            var cgo = new GameObject("Collider");
            cgo.transform.SetParent(go.transform, false);
            var cm = col.ToMesh($"RailCol{side}_{a}");
            store.Add(cm);
            cgo.AddComponent<MeshCollider>().sharedMesh = cm;
        }

        // ================================================================ city

        static Mesh BuildingMesh(float w, float h, float d)
        {
            var m = new Mesh { name = "Building" };
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>();
            var walls = new List<int>(); var roof = new List<int>();
            void Face(Vector3 o, Vector3 u, Vector3 up, float uw, float uh, Vector3 nor, List<int> tris, float tile)
            {
                int s = v.Count;
                v.Add(o); v.Add(o + u * uw); v.Add(o + u * uw + up * uh); v.Add(o + up * uh);
                for (int k = 0; k < 4; k++) n.Add(nor);
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(uw / tile, 0)); uv.Add(new Vector2(uw / tile, uh / tile)); uv.Add(new Vector2(0, uh / tile));
                tris.Add(s); tris.Add(s + 2); tris.Add(s + 1); tris.Add(s); tris.Add(s + 3); tris.Add(s + 2);
            }
            float hw = w / 2, hd = d / 2;
            const float t = 12f;
            Face(new Vector3(-hw, 0, -hd), Vector3.right, Vector3.up, w, h, Vector3.back, walls, t);
            Face(new Vector3(hw, 0, hd), Vector3.left, Vector3.up, w, h, Vector3.forward, walls, t);
            Face(new Vector3(hw, 0, -hd), Vector3.forward, Vector3.up, d, h, Vector3.right, walls, t);
            Face(new Vector3(-hw, 0, hd), Vector3.back, Vector3.up, d, h, Vector3.left, walls, t);
            Face(new Vector3(-hw, h, -hd), Vector3.right, Vector3.forward, w, d, Vector3.up, roof, 8f);
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv);
            m.subMeshCount = 2;
            m.SetTriangles(walls, 0); m.SetTriangles(roof, 1);
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }

        static void BuildCity(Transform env, Dictionary<string, Material> mats, List<Light> nightLights)
        {
            var root = new GameObject("City").transform;
            root.SetParent(env);
            int n = path.points.Length;
            var inCity = new bool[n];
            for (int i = 0; i < n; i++) inCity[i] = CityMask(path.points[i].x, path.points[i].z) > 0.6f;

            // Sidewalks
            int s0 = -1;
            var walk = new MeshBuilder();
            for (int i = 0; i <= n; i++)
            {
                bool on = i < n && inCity[i];
                if (on && s0 < 0) s0 = i;
                if ((!on || i == n) && s0 >= 0)
                {
                    walk.AddMesh(Strip(s0, i - 1, new[] { HW + 0.4f, HW + 0.45f, HW + 6f }, new[] { 0f, 0.16f, 0.16f }, new[] { 0f, 0.05f, 0.7f }, 8f, "WalkR"), Matrix4x4.identity);
                    walk.AddMesh(Strip(s0, i - 1, new[] { -HW - 6f, -HW - 0.45f, -HW - 0.4f }, new[] { 0.16f, 0.16f, 0f }, new[] { 0f, 0.65f, 0.7f }, 8f, "WalkL"), Matrix4x4.identity);
                    s0 = -1;
                }
            }
            MeshObject(root, "Sidewalks", walk.ToMesh("Sidewalks"), mats["concrete"], true);

            // Buildings along both sides of the city straight
            Mesh[] cache = new Mesh[0];
            foreach (int side in new[] { -1, 1 })
            {
                float d = 0;
                while (d < path.length)
                {
                    int i = path.IndexAt(d);
                    if (!inCity[i]) { d += 6; continue; }
                    float w = 18 + (float)rng.NextDouble() * 22f;
                    int iEnd = path.IndexAt(d + w);
                    if (!inCity[iEnd]) { d += 6; continue; }
                    float depth = 18 + (float)rng.NextDouble() * 18f;
                    float centreBias = 1f - Mathf.Abs(path.points[i].z - 70f) / 260f;
                    float h = 14 + (float)rng.NextDouble() * 40f + centreBias * 70f * (float)rng.NextDouble();
                    float mid = d + w / 2;
                    Vector3 p = path.PointAt(mid), r = path.RightAt(mid), t = path.TangentAt(mid); t.y = 0;
                    Vector3 pos = p + r * side * (HW + 7f + depth / 2f);
                    pos.y = TerrainHeightAt(pos.x, pos.z) - 0.5f;
                    var go = new GameObject("Building");
                    go.transform.SetParent(root, false);
                    go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(t.normalized));
                    var mesh = BuildingMesh(w, h, depth);
                    go.AddComponent<MeshFilter>().sharedMesh = store.Add(mesh);
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = new[] { mats["facade" + rng.Next(3)], mats["roof"] };
                    var bc = go.AddComponent<BoxCollider>();
                    bc.center = new Vector3(0, h / 2, 0); bc.size = new Vector3(w, h, depth);
                    GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                    // Rooftop units
                    if (rng.NextDouble() < 0.7)
                    {
                        var unit = new MeshBuilder();
                        unit.AddBox(new Vector3(((float)rng.NextDouble() - 0.5f) * w * 0.4f, h + 1.2f, ((float)rng.NextDouble() - 0.5f) * depth * 0.4f), new Vector3(w * 0.3f, 2.4f, depth * 0.3f), Quaternion.identity);
                        if (h > 60) unit.AddBox(new Vector3(0, h + 8f, 0), new Vector3(0.4f, 16f, 0.4f), Quaternion.identity);
                        MeshObject(go.transform, "Roof", unit.ToMesh("RoofUnit"), mats["roof"], false).transform.localPosition = Vector3.zero;
                    }
                    d += w + 4 + (float)rng.NextDouble() * 6f;
                }
            }

            // Street lamps along the city and the start straight
            var poles = new MeshBuilder();
            var heads = new MeshBuilder();
            var lampRoot = new GameObject("StreetLamps").transform;
            lampRoot.SetParent(root);
            int lightCount = 0;
            for (float d = 0; d < path.length; d += 32f)
            {
                int i = path.IndexAt(d);
                bool startStraight = d < 220f || d > path.length - 220f;
                bool roadLamp = def.roadLamps && Mathf.RoundToInt(d / 32f) % 3 == 0 && structure[i] < 0.01f;
                if (!inCity[i] && !startStraight && !roadLamp) continue;
                foreach (int side in new[] { -1, 1 })
                {
                    if (startStraight && side < 0) continue;  // grandstand side
                    if (roadLamp && !startStraight && !inCity[i] && side != (TurnSign(i) > 0 ? -1 : 1)) continue; // outside of the bend
                    Vector3 p = path.PointAt(d), r = path.RightAt(d);
                    Vector3 basePos = p + r * side * (HW + (inCity[i] ? 4.5f : 4.2f));
                    basePos.y = p.y;
                    var prof = new List<Vector2> { new Vector2(0, 0.14f), new Vector2(8.6f, 0.08f), new Vector2(9f, 0.0f) };
                    poles.AddLathe(prof, 8, Matrix4x4.TRS(basePos, Quaternion.Euler(0, 0, 90), Vector3.one));
                    Vector3 armEnd = basePos + Vector3.up * 8.8f - r * side * 2.4f;
                    poles.AddBox((basePos + Vector3.up * 8.8f + armEnd) / 2, new Vector3(0.1f, 0.1f, 2.5f), Quaternion.LookRotation(-r * side));
                    heads.AddBox(armEnd + Vector3.down * 0.08f, new Vector3(0.5f, 0.1f, 1.1f), Quaternion.LookRotation(-r * side));
                    var cap = new GameObject("LampPole");
                    cap.transform.SetParent(lampRoot, false);
                    cap.transform.position = basePos + Vector3.up * 4f;
                    var cc = cap.AddComponent<CapsuleCollider>(); cc.radius = 0.15f; cc.height = 8f;
                    if ((inCity[i] || roadLamp) && lightCount < 24 && side > 0)
                    {
                        lightCount++;
                        var l = new GameObject("LampLight").AddComponent<Light>();
                        l.transform.SetParent(lampRoot, false);
                        l.transform.position = armEnd + Vector3.down * 0.4f - r * side * 2f;
                        l.type = LightType.Point; l.range = 28f; l.intensity = 22f; l.color = new Color(1f, 0.8f, 0.55f);
                        l.shadows = LightShadows.None;
                        l.enabled = false;
                        nightLights.Add(l);
                    }
                }
            }
            MeshObject(root, "LampPoles", poles.ToMesh("LampPoles"), mats["metalDark"], false);
            MeshObject(root, "LampHeads", heads.ToMesh("LampHeads"), mats["lampGlow"], false, false);
        }

        // ================================================================ start area

        static Renderer[] BuildStartArea(Transform env, Dictionary<string, Material> mats, out Transform gantry)
        {
            var root = new GameObject("StartArea").transform;
            root.SetParent(env);
            int n = path.points.Length;

            // Start/finish line and grid boxes
            var line = Strip(n - 1, n, new[] { -HW, HW }, new[] { 0.04f, 0.04f }, new[] { 0f, 7f }, 1.2f, "StartLine");
            MeshObject(root, "StartLine", line, mats["checker"], false, false);
            var grid = new MeshBuilder();
            for (int slot = 0; slot < 8; slot++)
            {
                float d = -12f - slot * 7.5f + 2.6f;
                float side = (slot % 2 == 0 ? -1f : 1f) * 3.2f;
                Vector3 p = path.PointAt(d) + path.RightAt(d) * side + Vector3.up * 0.045f;
                var rot = Quaternion.LookRotation(path.TangentAt(d));
                grid.AddBox(p, new Vector3(2.6f, 0.01f, 0.22f), rot);
                grid.AddBox(p + rot * new Vector3(-1.2f, 0, -0.6f), new Vector3(0.2f, 0.01f, 1.2f), rot);
                grid.AddBox(p + rot * new Vector3(1.2f, 0, -0.6f), new Vector3(0.2f, 0.01f, 1.2f), rot);
            }
            MeshObject(root, "GridBoxes", grid.ToMesh("GridBoxes"), mats["lines"], false, false);

            // Gantry
            Vector3 g0 = path.PointAt(0), gr = path.RightAt(0), gt = path.TangentAt(0); gt.y = 0; gt.Normalize();
            gantry = new GameObject("StartGantry").transform;
            gantry.SetParent(root);
            gantry.SetPositionAndRotation(g0, Quaternion.LookRotation(gt));
            var gm = new MeshBuilder();
            float span = HW + 2f;
            gm.AddBox(new Vector3(-span, 3.8f, 0), new Vector3(0.9f, 7.6f, 0.9f), Quaternion.identity);
            gm.AddBox(new Vector3(span, 3.8f, 0), new Vector3(0.9f, 7.6f, 0.9f), Quaternion.identity);
            gm.AddBox(new Vector3(0, 7.4f, 0), new Vector3(span * 2 + 0.9f, 1.4f, 1.1f), Quaternion.identity);
            var gGo = MeshObject(gantry, "Frame", gm.ToMesh("Gantry"), mats["metalDark"], false);
            gGo.transform.localPosition = Vector3.zero;
            foreach (float sx in new[] { -1f, 1f })
            {
                var c = gGo.AddComponent<BoxCollider>();
                c.center = new Vector3(sx * span, 3.8f, 0); c.size = new Vector3(0.9f, 7.6f, 0.9f);
            }
            var led = new MeshBuilder();
            led.AddBox(new Vector3(0, 7.4f, -0.56f), new Vector3(span * 1.4f, 1.0f, 0.02f), Quaternion.identity);
            MeshObject(gantry, "LedPanel", led.ToMesh("Led"), mats["led"], false, false).transform.localPosition = Vector3.zero;
            var textGo = new GameObject("GantryText");
            textGo.transform.SetParent(gantry, false);
            textGo.transform.localPosition = new Vector3(0, 7.4f, -0.6f);
            textGo.transform.localRotation = Quaternion.identity;
            var tm = textGo.AddComponent<TextMesh>();
            var font = AssetDatabase.LoadAssetAtPath<Font>(VXAssets.Root + "/Resources/Fonts/Audiowide-Regular.ttf");
            tm.font = font; tm.text = "VELOCITY X"; tm.fontSize = 90; tm.characterSize = 0.045f;
            tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = Color.white;
            // The built-in text shader ignores depth, so the far-side text would show through the gantry.
            var textMat = new Material(font.material);
            textMat.SetFloat("unity_GUIZTestMode", (float)CompareFunction.LessEqual);
            textGo.GetComponent<MeshRenderer>().sharedMaterial = VXAssets.SaveMat(textMat, Gen + "/Materials", "GantryText");
            // Second panel and text on the far side so the gantry reads correctly from both directions.
            var led2 = new MeshBuilder();
            led2.AddBox(new Vector3(0, 7.4f, 0.56f), new Vector3(span * 1.4f, 1.0f, 0.02f), Quaternion.identity);
            MeshObject(gantry, "LedPanelBack", led2.ToMesh("Led2"), mats["led"], false, false);
            textGo.AddComponent<FrontFaceOnly>();
            var text2 = Object.Instantiate(textGo, gantry);
            text2.name = "GantryTextBack";
            text2.transform.localPosition = new Vector3(0, 7.4f, 0.6f);
            text2.transform.localRotation = Quaternion.Euler(0, 180, 0);

            var lights = new List<Renderer>();
            for (int k = 0; k < 5; k++)
            {
                var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.DestroyImmediate(s.GetComponent<Collider>());
                s.name = "StartLight" + k;
                s.transform.SetParent(gantry, false);
                s.transform.localPosition = new Vector3((k - 2) * 1.2f, 6.35f, -0.4f);
                s.transform.localScale = Vector3.one * 0.55f;
                var r = s.GetComponent<Renderer>();
                r.sharedMaterial = mats["startLight"];
                r.shadowCastingMode = ShadowCastingMode.Off;
                lights.Add(r);
            }

            if (def.alpine) return lights.ToArray();   // mountain road: no grandstand
            // Pit wall and grandstand on the inland (left) side
            var wall = Strip(path.IndexAt(-160f), path.IndexAt(-160f) + 160, new[] { -HW - 2.6f, -HW - 2.6f, -HW - 2.0f, -HW - 2.0f }, new[] { -0.3f, 1.15f, 1.15f, -0.3f }, new[] { 0f, 0.4f, 0.5f, 0.9f }, 6f, "PitWall");
            MeshObject(root, "PitWall", wall, mats["concrete"], true);

            float standLen = 150f;
            Vector3 c0 = path.PointAt(-15f), cr = path.RightAt(-15f), ct = path.TangentAt(-15f); ct.y = 0; ct.Normalize();
            var stand = new GameObject("Grandstand").transform;
            stand.SetParent(root);
            stand.SetPositionAndRotation(c0 - cr * (HW + 9f), Quaternion.LookRotation(ct));
            var steps = new MeshBuilder();
            var seats = new MeshBuilder();
            int rows = 11;
            for (int k = 0; k < rows; k++)
            {
                float y = 0.6f + k * 0.75f, x = -k * 1.15f;
                steps.AddBox(new Vector3(x - 0.55f, y / 2, 0), new Vector3(1.15f, y, standLen), Quaternion.identity);
                // Crowd on each step: a vertical card facing the track
                int s = seats.v.Count;
                Vector3 a = new Vector3(x - 0.1f, y, -standLen / 2), b = new Vector3(x - 0.1f, y, standLen / 2);
                seats.v.Add(a); seats.v.Add(b); seats.v.Add(b + Vector3.up * 0.95f); seats.v.Add(a + Vector3.up * 0.95f);
                for (int q = 0; q < 4; q++) seats.n.Add(Vector3.right);
                seats.uv.Add(new Vector2(0, 0)); seats.uv.Add(new Vector2(standLen / 22f, 0)); seats.uv.Add(new Vector2(standLen / 22f, 1)); seats.uv.Add(new Vector2(0, 1));
                seats.tris.Add(s); seats.tris.Add(s + 2); seats.tris.Add(s + 1); seats.tris.Add(s); seats.tris.Add(s + 3); seats.tris.Add(s + 2);
            }
            float topY = 0.6f + rows * 0.75f;
            steps.AddBox(new Vector3(-rows * 1.15f - 0.4f, topY / 2 + 2f, 0), new Vector3(0.8f, topY + 4f, standLen), Quaternion.identity);
            for (int k = 0; k <= 6; k++) steps.AddBox(new Vector3(-rows * 1.15f + 1f, topY + 2.4f, -standLen / 2 + k * standLen / 6), new Vector3(0.4f, 4.8f, 0.4f), Quaternion.identity);
            var roofMb = new MeshBuilder();
            roofMb.AddBox(new Vector3(-rows * 0.55f, topY + 5f, 0), new Vector3(rows * 1.15f + 6f, 0.35f, standLen + 4f), Quaternion.Euler(0, 0, -6));
            var stepsGo = MeshObject(stand, "Steps", steps.ToMesh("Stand"), mats["concrete"], true);
            stepsGo.transform.localPosition = Vector3.zero;
            MeshObject(stand, "Crowd", seats.ToMesh("Crowd"), mats["crowd"], false, false).transform.localPosition = Vector3.zero;
            MeshObject(stand, "Roof", roofMb.ToMesh("StandRoof"), mats["metalDark"], false).transform.localPosition = Vector3.zero;
            stand.position = new Vector3(stand.position.x, path.PointAt(-15f).y - 0.3f, stand.position.z);
            return lights.ToArray();
        }

        // ================================================================ vegetation

        static GameObject TreePrefab(string name, bool pine, Material leafMat, Material bark)
        {
            string folder = VXAssets.Root + "/Prefabs/Environment";
            Directory.CreateDirectory(folder);
            var treeStore = new VXMeshStore($"{Gen}/Meshes/Tree_{name}.asset");
            var root = new GameObject(name);
            var lod = root.AddComponent<LODGroup>();
            var r = new System.Random(name.GetHashCode());

            Mesh Trunk(int seg, float height)
            {
                var mb = new MeshBuilder();
                var prof = new List<Vector2> { new Vector2(-0.2f, 0.42f), new Vector2(height * 0.5f, 0.26f), new Vector2(height, 0.06f) };
                mb.AddLathe(prof, seg, Matrix4x4.Rotate(Quaternion.Euler(0, 0, 90)));
                return mb.ToMesh(name + "_trunk" + seg);
            }

            // Foliage is built from alpha-cutout cards. Normals point away from the crown
            // centre so the canopy shades like a volume instead of flat planes.
            Mesh Foliage(bool high)
            {
                var mb = new MeshBuilder();
                void Card(Vector3 origin, Vector3 along, Vector3 across, Vector3 crown, float bendDown)
                {
                    int st = mb.v.Count;
                    Vector3 mid = origin + along * 0.5f - Vector3.up * bendDown * 0.35f;
                    Vector3 tip = origin + along - Vector3.up * bendDown;
                    Vector3[] rows = { origin, mid, tip };
                    for (int k = 0; k < 3; k++)
                        for (int sd = -1; sd <= 1; sd += 2)
                        {
                            float wScale = k == 0 ? 0.25f : 1f;
                            Vector3 p = rows[k] + across * 0.5f * sd * wScale;
                            mb.v.Add(p);
                            Vector3 nrm = (p - crown).normalized + Vector3.up * 0.45f;
                            mb.n.Add(nrm.normalized);
                            mb.uv.Add(new Vector2(sd < 0 ? 0f : 1f, k * 0.5f));
                        }
                    for (int k = 0; k < 2; k++)
                    {
                        int q = st + k * 2;
                        mb.tris.Add(q); mb.tris.Add(q + 2); mb.tris.Add(q + 1);
                        mb.tris.Add(q + 1); mb.tris.Add(q + 2); mb.tris.Add(q + 3);
                    }
                }
                if (pine)
                {
                    int tiers = high ? 10 : 5, perTier = high ? 7 : 4;
                    for (int t = 0; t < tiers; t++)
                    {
                        float f = t / (float)(tiers - 1);
                        float y = 2.8f + f * 12.2f;
                        float len = Mathf.Lerp(4.4f, 1.0f, f) * (0.9f + (float)r.NextDouble() * 0.2f);
                        float off = (float)r.NextDouble() * 6.28f;
                        for (int k = 0; k < perTier; k++)
                        {
                            float ang = off + k * 6.283f / perTier + ((float)r.NextDouble() - 0.5f) * 0.4f;
                            Vector3 dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
                            Vector3 side = Vector3.Cross(Vector3.up, dir);
                            Vector3 tilt = (dir + Vector3.up * 0.18f).normalized;
                            Card(new Vector3(0, y, 0), tilt * len, side * len * 0.95f, new Vector3(0, y + 0.8f, 0), len * 0.32f);
                        }
                    }
                    // Silhouette: crossed upright cone-shaped cards, so the tree reads as a full conifer
                    // from road height (the branch cards alone are seen edge-on and look like a bare pole).
                    int planes = high ? 4 : 3;
                    float[] ys = { 1.6f, 5.5f, 10f, 16.2f };
                    float[] ws = { 4.6f, 3.6f, 2.1f, 0.15f };
                    for (int k = 0; k < planes; k++)
                    {
                        float ang = k * Mathf.PI / planes + 0.3f;
                        Vector3 side = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
                        Vector3 facing = Vector3.Cross(side, Vector3.up);
                        int st = mb.v.Count;
                        for (int row = 0; row < ys.Length; row++)
                            for (int sd = -1; sd <= 1; sd += 2)
                            {
                                float jitter = 0.85f + (float)r.NextDouble() * 0.3f;
                                Vector3 p = new Vector3(0, ys[row], 0) + side * ws[row] * sd * jitter;
                                mb.v.Add(p);
                                Vector3 nrm = (side * sd * 0.8f + facing * 0.3f + Vector3.up * 0.5f).normalized;
                                mb.n.Add(nrm);
                                mb.uv.Add(new Vector2(sd < 0 ? 0f : 1f, row / 3f));
                            }
                        for (int row = 0; row < ys.Length - 1; row++)
                        {
                            int q = st + row * 2;
                            mb.tris.Add(q); mb.tris.Add(q + 2); mb.tris.Add(q + 1);
                            mb.tris.Add(q + 1); mb.tris.Add(q + 2); mb.tris.Add(q + 3);
                        }
                    }
                    // Spire: two crossed upright cards
                    for (int k = 0; k < 2; k++)
                    {
                        Vector3 side = k == 0 ? Vector3.right : Vector3.forward;
                        Card(new Vector3(0, 13.2f, 0), Vector3.up * 3.4f, side * 1.6f, new Vector3(0, 14f, 0), 0);
                    }
                }
                else
                {
                    Vector3 crown = new Vector3(0, 6.9f, 0);
                    int cards = high ? 44 : 14;
                    for (int k = 0; k < cards; k++)
                    {
                        Vector3 dirc = new Vector3((float)r.NextDouble() * 2 - 1, (float)r.NextDouble() * 2 - 1, (float)r.NextDouble() * 2 - 1);
                        dirc.y = Mathf.Abs(dirc.y) * 0.8f - 0.15f;
                        dirc.Normalize();
                        float rr = 0.45f + (float)r.NextDouble() * 0.55f;
                        Vector3 c = crown + Vector3.Scale(dirc * rr, new Vector3(3.3f, 2.6f, 3.3f));
                        float size = (high ? 2.8f : 4.2f) * (0.85f + (float)r.NextDouble() * 0.35f);
                        // Card roughly tangent to the crown, with random spin
                        Vector3 tan1 = Vector3.Cross(dirc, Vector3.up); if (tan1.sqrMagnitude < 0.01f) tan1 = Vector3.right; tan1.Normalize();
                        Vector3 tan2 = Vector3.Cross(dirc, tan1).normalized;
                        float spin = (float)r.NextDouble() * 6.28f;
                        Vector3 along = (tan1 * Mathf.Cos(spin) + tan2 * Mathf.Sin(spin)) * size;
                        Vector3 across = (tan2 * Mathf.Cos(spin) - tan1 * Mathf.Sin(spin)) * size;
                        Card(c - along * 0.5f, along, across, crown - Vector3.up * 1.2f, 0.15f * size);
                    }
                    // A few branch cards hanging from the trunk top
                    for (int k = 0; k < (high ? 6 : 0); k++)
                    {
                        float ang = k * 1.047f;
                        Vector3 dir = new Vector3(Mathf.Cos(ang), 0.35f, Mathf.Sin(ang)).normalized;
                        Card(new Vector3(0, 5.2f, 0), dir * 3.2f, Vector3.Cross(Vector3.up, dir).normalized * 2.6f, crown, 0.6f);
                    }
                }
                var m = mb.ToMesh(name + (high ? "_leaf0" : "_leaf1"));
                m.RecalculateBounds();
                return m;
            }

            float height = pine ? 16f : 9f;
            var lods = new LOD[2];
            for (int l = 0; l < 2; l++)
            {
                var trunk = new GameObject("Trunk" + l);
                trunk.transform.SetParent(root.transform, false);
                trunk.AddComponent<MeshFilter>().sharedMesh = treeStore.Add(Trunk(l == 0 ? 8 : 5, height * 0.75f));
                var tr = trunk.AddComponent<MeshRenderer>(); tr.sharedMaterial = bark;
                var leaf = new GameObject("Leaves" + l);
                leaf.transform.SetParent(root.transform, false);
                leaf.AddComponent<MeshFilter>().sharedMesh = treeStore.Add(Foliage(l == 0));
                var lr = leaf.AddComponent<MeshRenderer>(); lr.sharedMaterial = leafMat;
                if (l == 1) { tr.shadowCastingMode = ShadowCastingMode.Off; }
                lods[l] = new LOD(l == 0 ? 0.12f : 0.012f, new Renderer[] { tr, lr });
            }
            lod.SetLODs(lods);
            lod.RecalculateBounds();
            var col = root.AddComponent<CapsuleCollider>();
            col.radius = 0.45f; col.height = 6f; col.center = new Vector3(0, 3f, 0);
            treeStore.Save();
            string pp = $"{folder}/{name}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, pp);
            Object.DestroyImmediate(root);
            return prefab;
        }

        static void BuildTrees(Terrain terrain, TerrainData td)
        {
            var mats = new Dictionary<string, Material>
            {
                ["bark"] = AssetDatabase.LoadAssetAtPath<Material>(Gen + "/Materials/Bark.mat"),
                ["pine"] = AssetDatabase.LoadAssetAtPath<Material>(Gen + "/Materials/PineNeedles.mat"),
                ["pine2"] = AssetDatabase.LoadAssetAtPath<Material>(Gen + "/Materials/PineNeedles2.mat"),
                ["leaf"] = AssetDatabase.LoadAssetAtPath<Material>(Gen + "/Materials/Leaves.mat"),
                ["leaf2"] = AssetDatabase.LoadAssetAtPath<Material>(Gen + "/Materials/Leaves2.mat"),
            };
            var protos = new[]
            {
                TreePrefab("Pine_A", true, mats["pine"], mats["bark"]),
                TreePrefab("Pine_B", true, mats["pine2"], mats["bark"]),
                TreePrefab("Broadleaf_A", false, mats["leaf"], mats["bark"]),
                TreePrefab("Broadleaf_B", false, mats["leaf2"], mats["bark"]),
            };
            var tps = new TreePrototype[protos.Length];
            for (int i = 0; i < protos.Length; i++) tps[i] = new TreePrototype { prefab = protos[i] };
            td.treePrototypes = tps;

            var list = new List<TreeInstance>();
            int maxTrees = def.alpine ? 3200 : 6500;
            for (int tries = 0; tries < 60000 && list.Count < maxTrees; tries++)
            {
                float x = -980 + (float)rng.NextDouble() * 1960, z = -980 + (float)rng.NextDouble() * 1960;
                float h = TerrainHeightAt(x, z);
                if (h < 5f || h > 230f) continue;
                if (CityMask(x, z) > 0.05f) continue;
                if (def.coastTrees && z < -350) continue;
                if (h < def.waterLevel + 2.5f) continue;
                float rd = RoadDistAt(x, z);
                if (rd < HW + 9f) continue;
                if (rd < HW + 30f && StructureWeight(NearestIndex(x, z)) > 0.1f) continue;
                float hx = TerrainHeightAt(x + 3, z) - TerrainHeightAt(x - 3, z), hz = TerrainHeightAt(x, z + 3) - TerrainHeightAt(x, z - 3);
                float slope = Mathf.Atan(Mathf.Sqrt(hx * hx + hz * hz) / 6f) * Mathf.Rad2Deg;
                if (slope > 32f) continue;
                float forest = Mathf.PerlinNoise(x * 0.006f + 20, z * 0.006f + 40);
                float density = forest + S(-100, 300, z) * 0.35f - (rd < 40 ? 0.15f : 0f);
                if (density < 0.55f) continue;
                bool pine = def.alpine || h > 30f || rng.NextDouble() < 0.35;
                int proto = pine ? rng.Next(2) : 2 + rng.Next(2);
                float sc = (def.alpine ? 1.05f : 0.75f) + (float)rng.NextDouble() * 0.6f;
                list.Add(new TreeInstance
                {
                    prototypeIndex = proto,
                    position = new Vector3((x + 1000) / TerrainSize, (h - TerrainBase) / TerrainHeight, (z + 1000) / TerrainSize),
                    widthScale = sc * (0.9f + (float)rng.NextDouble() * 0.2f),
                    heightScale = sc,
                    rotation = (float)rng.NextDouble() * Mathf.PI * 2,
                    color = Color.white,
                    lightmapColor = Color.white,
                });
            }
            td.SetTreeInstances(list.ToArray(), true);
            EditorUtility.SetDirty(td);
            Debug.Log($"[VX] Placed {list.Count} trees");
        }

        static void BuildRocks(Transform env, Dictionary<string, Material> mats)
        {
            var root = new GameObject("Rocks").transform;
            root.SetParent(env);
            var meshes = new Mesh[3];
            for (int k = 0; k < 3; k++)
            {
                var mb = new MeshBuilder();
                var prof = new List<Vector2>();
                for (int q = 0; q <= 7; q++) { float a = Mathf.PI * q / 7; prof.Add(new Vector2(-Mathf.Cos(a), Mathf.Sin(a))); }
                mb.AddLathe(prof, 10, Matrix4x4.identity);
                for (int q = 0; q < mb.v.Count; q++)
                {
                    Vector3 p = mb.v[q];
                    float nz = Mathf.PerlinNoise(p.x * 1.3f + k * 7, p.y * 1.3f + p.z * 1.1f) * 0.6f + 0.6f;
                    mb.v[q] = Vector3.Scale(p * nz, new Vector3(1.4f, 0.8f, 1.1f));
                }
                var m = mb.ToMesh("Rock" + k);
                m.RecalculateNormals();
                meshes[k] = store.Add(m);
            }
            int placed = 0;
            for (int tries = 0; tries < 4000 && placed < 160; tries++)
            {
                float x = -950 + (float)rng.NextDouble() * 1900, z = -950 + (float)rng.NextDouble() * 1900;
                float rd = RoadDistAt(x, z);
                float h = TerrainHeightAt(x, z);
                bool beach = h < 4 && h > -1 && z < -340;
                bool hill = h > 25 && rd > HW + 10 && rd < 120;
                if (!(beach || hill) || CityMask(x, z) > 0.05f) continue;
                if (!beach && rng.NextDouble() < 0.5) continue;
                var go = new GameObject("Rock");
                go.transform.SetParent(root, false);
                float s = beach ? 1f + (float)rng.NextDouble() * 2f : 1.5f + (float)rng.NextDouble() * 4f;
                go.transform.position = new Vector3(x, h - s * 0.25f, z);
                go.transform.rotation = Quaternion.Euler(rng.Next(-10, 10), rng.Next(360), rng.Next(-10, 10));
                go.transform.localScale = Vector3.one * s;
                var mesh = meshes[rng.Next(3)];
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = mats["rock"];
                var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = mesh; mc.convex = true;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
                placed++;
            }
        }

        // ================================================================ sea & horizon

        static void BuildSea(Transform env, Dictionary<string, Material> mats)
        {
            var mb = new MeshBuilder();
            int nx = 24, nz = 12;
            float x0 = def.waterRect.xMin, x1 = def.waterRect.xMax, z0 = def.waterRect.yMin, z1 = def.waterRect.yMax;
            for (int j = 0; j <= nz; j++)
                for (int i = 0; i <= nx; i++)
                {
                    float x = Mathf.Lerp(x0, x1, i / (float)nx), z = Mathf.Lerp(z0, z1, j / (float)nz);
                    mb.v.Add(new Vector3(x, def.waterLevel, z)); mb.n.Add(Vector3.up); mb.uv.Add(new Vector2(x / 30f, z / 30f));
                }
            for (int j = 0; j < nz; j++)
                for (int i = 0; i < nx; i++)
                {
                    int a = j * (nx + 1) + i, b = a + 1, c = a + nx + 1, d = c + 1;
                    mb.tris.Add(a); mb.tris.Add(c); mb.tris.Add(b); mb.tris.Add(b); mb.tris.Add(c); mb.tris.Add(d);
                }
            var m = mb.ToMesh("Sea"); m.RecalculateTangents();
            var go = MeshObject(env, "Sea", m, mats["water"], false, false);
            go.GetComponent<MeshRenderer>().receiveShadows = true;
        }

        static void BuildFarMountains(Transform env, Dictionary<string, Material> mats)
        {
            int na = def.alpine ? 900 : 420, nr = def.alpine ? 44 : 26;
            Vector3 Far(float u, float v)
            {
                float ang = u * Mathf.PI * 2f;
                float rad = Mathf.Lerp(1150f, 3200f, v);
                float x = Mathf.Cos(ang) * rad, z = Mathf.Sin(ang) * rad;
                float southFade = def.coastTrees ? S(-300, 300, z) : 1f;
                float wx = x, wz = z;
                if (def.alpine)
                {
                    wx += (Fbm(x, z, 3, 0.0009f, 21.1f) - 0.5f) * 900f;
                    wz += (Fbm(x, z, 3, 0.0009f, 61.4f) - 0.5f) * 900f;
                }
                float ridge = Ridge(wx, wz, def.alpine ? 6 : 4, 0.0011f, 5.5f);
                if (def.alpine) ridge = Mathf.Pow(ridge, 1.35f) * 1.2f;   // sharper, rockier crests
                float profile = Mathf.Sin(v * Mathf.PI);
                float amp = def.alpine ? 780f : 430f;
                return new Vector3(x, (50 + ridge * amp) * profile * southFade - 40f, z);
            }
            var mb = new MeshBuilder();
            for (int r = 0; r <= nr; r++)
                for (int a = 0; a <= na; a++)
                {
                    var p = Far(a / (float)na, r / (float)nr);
                    mb.v.Add(p); mb.n.Add(Vector3.up);
                    mb.uv.Add(def.alpine ? new Vector2(a / (float)na, r / (float)nr) : new Vector2(p.x / 260f, p.z / 260f));
                }
            for (int r = 0; r < nr; r++)
                for (int a = 0; a < na; a++)
                {
                    int i0 = r * (na + 1) + a, i1 = i0 + 1, i2 = i0 + na + 1, i3 = i2 + 1;
                    mb.tris.Add(i0); mb.tris.Add(i2); mb.tris.Add(i1); mb.tris.Add(i1); mb.tris.Add(i2); mb.tris.Add(i3);
                }
            var m = UpFacing(mb.ToMesh("FarMountains"));
            var mat = def.alpine ? AlpineMaterial("FarMountainsAlpine", 2048, 512, Far, false) : mats["farMountain"];
            MeshObject(env, "FarMountains", m, mat, false, false);
            if (def.alpine) BuildHeroPeak(env);
        }

        static Mesh UpFacing(Mesh m)
        {
            m.RecalculateNormals();
            var nn = m.normals;
            if (nn[nn.Length / 2].y < 0)
            {
                var t = m.triangles;
                for (int q = 0; q < t.Length; q += 3) { int tmp = t[q + 1]; t[q + 1] = t[q + 2]; t[q + 2] = tmp; }
                m.triangles = t; m.RecalculateNormals();
            }
            m.RecalculateTangents();
            return m;
        }

        /// <summary>
        /// A dramatic pyramid-shaped rock peak (four ridges, concave faces, leaning tip) far ahead of
        /// the start line, so it fills the view on the grid and down the main straight.
        /// </summary>
        static void BuildHeroPeak(Transform env)
        {
            Vector3 start = path.points[0];
            Vector3 fwd = path.points[Mathf.Min(20, path.points.Length - 1)] - start; fwd.y = 0; fwd.Normalize();
            Vector3 c = start + fwd * 3300f;
            const float R = 1750f, H = 1500f;
            Vector3 Peak(float u, float v)
            {
                float th = u * Mathf.PI * 2f, r = v * R;
                float sq = 1f + 0.28f * Mathf.Pow(Mathf.Abs(Mathf.Cos(2f * th + 0.4f)), 3f);   // four ridges
                float t = Mathf.Clamp01(r / (R * sq));
                float x = c.x + Mathf.Cos(th) * r, z = c.z + Mathf.Sin(th) * r;
                float body = Mathf.Pow(1f - t, 1.75f);
                float detail = (Ridge(x, z, 5, 0.0035f, 2.2f) - 0.45f) * 220f * Mathf.Sin(Mathf.Min(1f, t * 1.3f) * Mathf.PI);
                float lean = Mathf.Pow(1f - t, 3f) * 180f;   // the summit hooks over to one side
                return new Vector3(x + lean * 0.6f, -40f + H * body + detail, z + lean * 0.3f);
            }
            int na = 256, nr = 90;
            var mb = new MeshBuilder();
            for (int r = 0; r <= nr; r++)
                for (int a = 0; a <= na; a++)
                {
                    float v = Mathf.Pow(r / (float)nr, 1.4f);   // more rings near the summit
                    mb.v.Add(Peak(a / (float)na, v)); mb.n.Add(Vector3.up); mb.uv.Add(new Vector2(a / (float)na, r / (float)nr));
                }
            for (int r = 0; r < nr; r++)
                for (int a = 0; a < na; a++)
                {
                    int i0 = r * (na + 1) + a, i1 = i0 + 1, i2 = i0 + na + 1, i3 = i2 + 1;
                    mb.tris.Add(i0); mb.tris.Add(i2); mb.tris.Add(i1); mb.tris.Add(i1); mb.tris.Add(i2); mb.tris.Add(i3);
                }
            var m = UpFacing(mb.ToMesh("HeroPeak"));
            var mat = AlpineMaterial("HeroPeak", 2048, 1024, (u, v) => Peak(u, Mathf.Pow(v, 1.4f)), true);
            MeshObject(env, "HeroPeak", m, mat, false, false);
            Debug.Log($"[VX] Hero peak at {c} (summit {H - 40:0} m)");
        }

        static Texture2D Readable(string name)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGB24, false);
            t.LoadImage(File.ReadAllBytes($"{VXAssets.PH}/Textures/{name}.jpg"));
            return t;
        }

        /// <summary>
        /// Bakes a colour texture for a far-away mountain surface: photo-scanned rock on steep faces,
        /// photo-scanned snow on ledges and gentler slopes, more snow higher up. surf(u,v) gives the
        /// world position of each texel so slope and height are exact.
        /// </summary>
        static Material AlpineMaterial(string name, int w, int h, System.Func<float, float, Vector3> surf, bool steep)
        {
            var rock = Readable("alprockg_diff");
            var snow = Readable("snow_diff");
            var px = new Color32[w * h];
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    float u = (i + 0.5f) / w, v = (j + 0.5f) / h;
                    Vector3 p = surf(u, v), pu = surf(u + 1f / w, v), pv = surf(u, Mathf.Min(1f, v + 1f / h));
                    if ((pv - p).sqrMagnitude < 1e-6f) pv = surf(u, Mathf.Max(0f, v - 1f / h));
                    Vector3 n = Vector3.Cross(pv - p, pu - p);
                    if (n.sqrMagnitude < 1e-8f) n = Vector3.up;
                    n.Normalize(); if (n.y < 0) n = -n;
                    float slope = Mathf.Acos(Mathf.Clamp(n.y, -1f, 1f)) * Mathf.Rad2Deg;
                    float noise = Mathf.PerlinNoise(p.x * 0.012f + 3f, p.z * 0.012f + 7f);
                    float fine = Mathf.PerlinNoise(p.x * 0.06f + 11f, p.z * 0.06f + 5f + p.y * 0.05f);
                    float limit = steep ? 44f : 33f;
                    float snowAmt = S(limit + 6f, limit - 10f, slope + (noise - 0.5f) * 22f + (fine - 0.5f) * 10f)
                                  * S(-10f, 160f, p.y + (noise - 0.5f) * 140f);
                    Color rc = rock.GetPixelBilinear((p.x + p.z) / 140f, p.y / 140f) * 0.82f;
                    Color sc = snow.GetPixelBilinear(p.x / 60f, p.z / 60f) * 1.02f;
                    var col = Color.Lerp(rc, sc, snowAmt);
                    px[j * w + i] = col;
                }
            var tex = new Texture2D(w, h, TextureFormat.RGB24, true);
            tex.SetPixels32(px);
            tex.Apply();
            string path = $"{Gen}/Textures/{name}.png";
            Directory.CreateDirectory(Gen + "/Textures");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            AssetDatabase.ImportAsset(path);
            if (AssetImporter.GetAtPath(path) is TextureImporter ti)
            {
                ti.wrapModeU = TextureWrapMode.Repeat; ti.wrapModeV = TextureWrapMode.Clamp;
                ti.anisoLevel = 4; ti.maxTextureSize = 4096; ti.SaveAndReimport();
            }
            var baked = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            return VXAssets.SaveMat(VXAssets.LitMat(new Color(0.9f, 0.9f, 0.93f), 0.05f, 0f, baked), Gen + "/Materials", name);
        }

        // ================================================================ tunnels and bridges

        static bool InSpan(int i, int a, int b) => a <= b ? i >= a && i <= b : i >= a || i <= b;

        static float StructureWeight(int i) => structure == null || i < 0 || i >= structure.Length ? 0f : structure[i];

        static int NearestIndex(float x, float z)
        {
            int R = HeightRes; float cell = TerrainSize / (R - 1);
            int i = Mathf.Clamp(Mathf.RoundToInt((x + 1000) / cell), 0, R - 1), j = Mathf.Clamp(Mathf.RoundToInt((z + 1000) / cell), 0, R - 1);
            return roadDist[j, i] < HW + 60f ? roadIdx[j, i] : -1;
        }

        /// <summary>
        /// Finds where the road runs deep under the natural ground (tunnel) or high above it
        /// (bridge), using spans of at least 30 m so small bumps are ignored.
        /// </summary>
        static void FindStructures()
        {
            tunnels.Clear(); bridges.Clear();
            int n = path.points.Length;
            structure = new float[n];
            var kind = new int[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 p = path.points[i];
                float g = Natural(p.x, p.z);
                // sample across the road too, so a ridge must cover the full width
                Vector3 r = Right(i);
                float gl = Natural(p.x + r.x * HW, p.z + r.z * HW), gr = Natural(p.x - r.x * HW, p.z - r.z * HW);
                float gmin = Mathf.Min(g, Mathf.Min(gl, gr)), gmax = Mathf.Max(g, Mathf.Max(gl, gr));
                if (gmin > p.y + 9.5f) kind[i] = 1;
                else if (gmax < p.y - 6f && Mathf.Max(def.waterLevel, gmax) < p.y - 4f) kind[i] = 2;
            }
            // Bridges also span water.
            for (int i = 0; i < n; i++)
            {
                Vector3 p = path.points[i];
                if (kind[i] == 0 && Natural(p.x, p.z) < def.waterLevel + 0.5f) kind[i] = 2;
            }
            // Collect runs (no wrap-around at the start line by construction).
            for (int k = 1; k <= 2; k++)
            {
                int run = -1;
                for (int i = 0; i <= n; i++)
                {
                    bool on = i < n && kind[i] == k;
                    if (on && run < 0) run = i;
                    if ((!on || i == n) && run >= 0)
                    {
                        int a = run, b = i - 1;
                        if ((b - a) * 2f >= 30f)
                        {
                            // Extend so portals and abutments sit on solid ground.
                            a = Mathf.Max(0, a - (k == 1 ? 6 : 8)); b = Mathf.Min(n - 1, b + (k == 1 ? 6 : 8));
                            (k == 1 ? tunnels : bridges).Add(new Vector2Int(a, b));
                            for (int q = a; q <= b; q++)
                            {
                                float edge = Mathf.Min(q - a, b - q) / 6f;
                                structure[q] = Mathf.Max(structure[q], Mathf.Clamp01(edge + 0.35f));
                            }
                        }
                        run = -1;
                    }
                }
            }
        }

        static void BuildTunnels(Transform env, Dictionary<string, Material> mats, List<Light> nightLights)
        {
            if (tunnels.Count == 0) return;
            var root = new GameObject("Tunnels").transform;
            root.SetParent(env);
            foreach (var t in tunnels)
            {
                var shell = new MeshBuilder();
                var lamps = new MeshBuilder();
                var portal = new MeshBuilder();
                var col = new MeshBuilder();
                // Arched cross-section, normals facing inward.
                int arc = 14; float wallX = HW + 1.8f, springY = 4.2f, crownY = 8.2f;
                var prof = new List<Vector2>();
                prof.Add(new Vector2(-wallX, -0.3f));
                for (int k = 0; k <= arc; k++)
                {
                    float a = Mathf.PI * k / arc;
                    prof.Add(new Vector2(-Mathf.Cos(a) * wallX, springY + Mathf.Sin(a) * (crownY - springY)));
                }
                prof.Add(new Vector2(wallX, -0.3f));
                int cols = prof.Count;
                int start = shell.v.Count;
                for (int i = t.x; i <= t.y; i++)
                {
                    Vector3 p = path.points[i], r = Right(i);
                    float v = path.distances[i] / 6f;
                    for (int c = 0; c < cols; c++)
                    {
                        Vector3 pos = p + r * prof[c].x + Vector3.up * prof[c].y;
                        Vector3 inward = (p + Vector3.up * springY - pos); inward.y *= 0.6f;
                        shell.v.Add(pos); shell.n.Add(inward.normalized); shell.uv.Add(new Vector2(c / (float)(cols - 1) * 4f, v));
                    }
                    // Lamp strip along both upper walls, every sample
                    if ((i - t.x) % 6 == 0)
                    {
                        foreach (int side in new[] { -1, 1 })
                            lamps.AddBox(p + r * side * (wallX - 0.6f) + Vector3.up * 6.4f, new Vector3(0.25f, 0.12f, 2.2f), Quaternion.LookRotation(Tangent(i)));
                    }
                }
                int rows = t.y - t.x + 1;
                for (int k = 0; k < rows - 1; k++)
                    for (int c = 0; c < cols - 1; c++)
                    {
                        int a = start + k * cols + c, b = a + 1, d = a + cols, e = d + 1;
                        shell.tris.Add(a); shell.tris.Add(b); shell.tris.Add(d);
                        shell.tris.Add(b); shell.tris.Add(e); shell.tris.Add(d);
                    }
                var sm = shell.ToMesh("TunnelShell");
                // Make the winding face the inward normals.
                var tri = sm.triangles; var vv = sm.vertices; var nn = sm.normals;
                Vector3 f0 = Vector3.Cross(vv[tri[1]] - vv[tri[0]], vv[tri[2]] - vv[tri[0]]);
                if (Vector3.Dot(f0, nn[tri[0]]) < 0) { for (int q = 0; q < tri.Length; q += 3) { int tmp = tri[q + 1]; tri[q + 1] = tri[q + 2]; tri[q + 2] = tmp; } sm.triangles = tri; }
                sm.RecalculateTangents();
                var shellGo = MeshObject(root, "TunnelShell", sm, mats["tunnel"], false, true);
                // Simple wall colliders (the arch itself never touches the cars).
                foreach (int side in new[] { -1, 1 })
                {
                    var wall = new MeshBuilder();
                    for (int i = t.x; i <= t.y; i++)
                    {
                        Vector3 p = path.points[i], r = Right(i);
                        Vector3 b0 = p + r * side * wallX;
                        wall.v.Add(b0 + Vector3.down * 0.5f); wall.n.Add(-r * side); wall.uv.Add(Vector2.zero);
                        wall.v.Add(b0 + Vector3.up * 4.5f); wall.n.Add(-r * side); wall.uv.Add(Vector2.zero);
                    }
                    for (int k = 0; k < rows - 1; k++)
                    {
                        int a = k * 2;
                        wall.tris.Add(a); wall.tris.Add(a + 1); wall.tris.Add(a + 2);
                        wall.tris.Add(a + 1); wall.tris.Add(a + 3); wall.tris.Add(a + 2);
                        wall.tris.Add(a); wall.tris.Add(a + 2); wall.tris.Add(a + 1);
                        wall.tris.Add(a + 1); wall.tris.Add(a + 2); wall.tris.Add(a + 3);
                    }
                    var wgo = new GameObject("TunnelWallCollider");
                    wgo.transform.SetParent(root, false);
                    wgo.AddComponent<MeshCollider>().sharedMesh = store.Add(wall.ToMesh("TunnelWall"));
                }
                // Portal frames at both ends
                foreach (int end in new[] { t.x, t.y })
                {
                    Vector3 p = path.points[end], r = Right(end), tg = Tangent(end);
                    if (end == t.y) tg = -tg;
                    var rot = Quaternion.LookRotation(tg);
                    portal.AddBox(p + Vector3.up * (crownY + 1.6f) - tg * 0.6f, new Vector3(wallX * 2 + 4f, 3.6f, 1.6f), rot);
                    foreach (int side in new[] { -1, 1 })
                        portal.AddBox(p + r * side * (wallX + 1.2f) + Vector3.up * (crownY / 2f) - tg * 0.6f, new Vector3(2.4f, crownY + 1f, 1.6f), rot);
                    // Retaining wings
                    foreach (int side in new[] { -1, 1 })
                        portal.AddBox(p + r * side * (wallX + 5.5f) + Vector3.up * 4f - tg * 3f, new Vector3(7f, 9f, 1.2f), rot * Quaternion.Euler(0, side * 35f, 0));
                }
                MeshObject(root, "TunnelPortals", portal.ToMesh("Portals"), mats["concrete"], true);
                MeshObject(root, "TunnelLamps", lamps.ToMesh("TunnelLamps"), mats["tunnelLamp"], false, false);
                // A few real lights for the inside glow (always on: tunnels are dark at noon too).
                int lightsHere = 0;
                for (int i = t.x + 10; i < t.y - 5 && lightsHere < 6; i += 35)
                {
                    var l = new GameObject("TunnelLight").AddComponent<Light>();
                    l.transform.SetParent(root, false);
                    l.transform.position = path.points[i] + Vector3.up * 6f;
                    l.type = LightType.Point; l.range = 30f; l.intensity = 14f; l.color = new Color(1f, 0.78f, 0.5f);
                    l.shadows = LightShadows.None;
                    lightsHere++;
                }
            }
        }

        static void BuildBridges(Transform env, Dictionary<string, Material> mats)
        {
            if (bridges.Count == 0) return;
            var root = new GameObject("Bridges").transform;
            root.SetParent(env);
            foreach (var b in bridges)
            {
                var deck = new MeshBuilder();
                var piers = new MeshBuilder();
                var rail = new MeshBuilder();
                float deckW = HW + 2.2f;
                // Deck underside and edge beams
                var under = Strip(b.x, b.y, new[] { -deckW, -deckW, deckW, deckW }, new[] { -0.15f, -1.6f, -1.6f, -0.15f }, new[] { 0f, 0.3f, 1.7f, 2f }, 8f, "BridgeDeck");
                // Strip faces up; this is the underside, so flip it.
                var tri = under.triangles; for (int q = 0; q < tri.Length; q += 3) { int tmp = tri[q + 1]; tri[q + 1] = tri[q + 2]; tri[q + 2] = tmp; } under.triangles = tri; under.RecalculateNormals();
                deck.AddMesh(under, Matrix4x4.identity);
                // Sidewalk curbs
                foreach (int side in new[] { -1, 1 })
                {
                    float o0 = side * HW, o1 = side * deckW;
                    deck.AddMesh(Strip(b.x, b.y, side < 0 ? new[] { o1, o0 } : new[] { o0, o1 }, new[] { 0.25f, 0.25f }, new[] { 0f, 1f }, 4f, "BridgeCurb"), Matrix4x4.identity);
                }
                // Piers every ~28 m, down to the ground
                for (int i = b.x + 8; i < b.y - 6; i += 14)
                {
                    Vector3 p = path.points[i];
                    float ground = Mathf.Min(Natural(p.x, p.z), def.waterLevel) - 2f;
                    float top = p.y - 1.6f, h = top - ground;
                    if (h < 2f) continue;
                    var rot = Quaternion.LookRotation(Tangent(i));
                    piers.AddBox(new Vector3(p.x, ground + h / 2f, p.z), new Vector3(deckW * 1.3f, h, 2.2f), rot);
                    piers.AddBox(new Vector3(p.x, top - 0.6f, p.z), new Vector3(deckW * 2.1f, 1.2f, 2.8f), rot);
                }
                // Railings: posts and two rails each side
                foreach (int side in new[] { -1, 1 })
                {
                    for (int i = b.x; i <= b.y; i += 2)
                    {
                        Vector3 p = path.points[i] + Right(i) * side * (deckW - 0.2f);
                        rail.AddBox(p + Vector3.up * 0.8f, new Vector3(0.1f, 1.1f, 0.1f), Quaternion.LookRotation(Tangent(i)));
                    }
                    foreach (float y in new[] { 1.3f, 0.75f })
                        rail.AddMesh(Strip(b.x, b.y, new[] { side * (deckW - 0.25f), side * (deckW - 0.15f) }, new[] { y, y }, new[] { 0f, 1f }, 4f, "Rail"), Matrix4x4.identity);
                }
                MeshObject(root, "BridgeDeck", deck.ToMesh("BridgeDeck"), mats["concrete"], false);
                MeshObject(root, "BridgePiers", piers.ToMesh("BridgePiers"), mats["concrete"], true);
                MeshObject(root, "BridgeRails", rail.ToMesh("BridgeRails"), mats["rail"], false);
                // Invisible barriers so cars cannot drive off the deck
                foreach (int side in new[] { -1, 1 })
                {
                    var wall = new MeshBuilder();
                    for (int i = b.x; i <= b.y; i++)
                    {
                        Vector3 p = path.points[i] + Right(i) * side * (deckW - 0.2f);
                        wall.v.Add(p); wall.n.Add(Vector3.up); wall.uv.Add(Vector2.zero);
                        wall.v.Add(p + Vector3.up * 1.6f); wall.n.Add(Vector3.up); wall.uv.Add(Vector2.zero);
                    }
                    int rows = b.y - b.x + 1;
                    for (int k = 0; k < rows - 1; k++)
                    {
                        int a = k * 2;
                        wall.tris.Add(a); wall.tris.Add(a + 1); wall.tris.Add(a + 2); wall.tris.Add(a + 1); wall.tris.Add(a + 3); wall.tris.Add(a + 2);
                        wall.tris.Add(a); wall.tris.Add(a + 2); wall.tris.Add(a + 1); wall.tris.Add(a + 1); wall.tris.Add(a + 2); wall.tris.Add(a + 3);
                    }
                    var wgo = new GameObject("BridgeBarrier");
                    wgo.transform.SetParent(root, false);
                    wgo.AddComponent<MeshCollider>().sharedMesh = store.Add(wall.ToMesh("BridgeBarrier"));
                }
            }
        }

        /// <summary>Chevron boards on the outside of tight bends and a few route boards.</summary>
        static void BuildSigns(Transform env, Dictionary<string, Material> mats)
        {
            var root = new GameObject("Signs").transform;
            root.SetParent(env);
            var posts = new MeshBuilder();
            var boards = new MeshBuilder();
            int n = path.points.Length;
            int lastSign = -1000;
            for (int i = 0; i < n; i++)
            {
                if (structure[i] > 0.01f || CityMask(path.points[i].x, path.points[i].z) > 0.2f) continue;
                float rad = Radius(i);
                if (rad > 140f || i - lastSign < 12) continue;
                float dd = path.distances[i];
                if (dd < 200f || dd > path.length - 120f) continue;
                lastSign = i;
                int side = TurnSign(i) > 0 ? -1 : 1;       // outside of the bend
                Vector3 p = path.points[i], r = Right(i), tg = Tangent(i);
                Vector3 basePos = p + r * side * (HW + 3.0f);
                basePos.y = TerrainHeightAt(basePos.x, basePos.z);
                // Board faces oncoming traffic, arrows point into the bend.
                var rot = Quaternion.LookRotation(-tg);
                posts.AddBox(basePos + Vector3.up * 0.7f, new Vector3(0.08f, 1.4f, 0.08f), rot);
                // UV mirrored so the arrow points to the inside of the bend
                int st = boards.v.Count;
                Vector3 c = basePos + Vector3.up * 1.75f - tg * 0.06f;
                Vector3 ax = rot * Vector3.right * 0.45f, ay = Vector3.up * 0.45f;
                bool flip = side < 0;
                boards.v.Add(c - ax - ay); boards.v.Add(c + ax - ay); boards.v.Add(c - ax + ay); boards.v.Add(c + ax + ay);
                for (int k = 0; k < 4; k++) boards.n.Add(-tg);
                boards.uv.Add(new Vector2(flip ? 1 : 0, 0)); boards.uv.Add(new Vector2(flip ? 0 : 1, 0)); boards.uv.Add(new Vector2(flip ? 1 : 0, 1)); boards.uv.Add(new Vector2(flip ? 0 : 1, 1));
                boards.tris.Add(st); boards.tris.Add(st + 2); boards.tris.Add(st + 1); boards.tris.Add(st + 1); boards.tris.Add(st + 2); boards.tris.Add(st + 3);
                boards.tris.Add(st); boards.tris.Add(st + 1); boards.tris.Add(st + 2); boards.tris.Add(st + 1); boards.tris.Add(st + 3); boards.tris.Add(st + 2);
            }
            if (posts.v.Count == 0) return;
            MeshObject(root, "SignPosts", posts.ToMesh("SignPosts"), mats["metalDark"], false);
            MeshObject(root, "SignBoards", boards.ToMesh("SignBoards"), mats["chevron"], false, false);
        }

        // ================================================================ Mountain Highway

        static readonly Vector3[] MountainControl =
        {
            new Vector3(-300, 0, -470), new Vector3(-60, 0, -500), new Vector3(180, 0, -485), new Vector3(360, 0, -420),
            new Vector3(480, 0, -290), new Vector3(525, 0, -110), new Vector3(515, 0, 90), new Vector3(450, 0, 290),
            new Vector3(320, 0, 420), new Vector3(170, 0, 370), new Vector3(40, 0, 455), new Vector3(-110, 0, 520),
            new Vector3(-250, 0, 455), new Vector3(-350, 0, 330), new Vector3(-430, 0, 170), new Vector3(-470, 0, 10),
            new Vector3(-455, 0, -160), new Vector3(-415, 0, -340),
        };

        /// <summary>Alpine valley with a lake, without the gorge and the ridge spur (the road follows this).</summary>
        static float MountainBase(float x, float z)
        {
            float h = 40f + (Fbm(x, z, 4, 0.0025f, 3.1f) - 0.5f) * 22f;
            float edge = Mathf.Max(Mathf.Abs(x) / 1000f, Mathf.Abs(z) / 1000f);
            float r = Mathf.Sqrt(x * x + (z + 40) * (z + 40));
            // Peaks rise outside the loop
            float outer = S(600f, 900f, r);
            // Domain warping bends the ridgelines so they wander like real mountain crests instead of
            // repeating noise; gullies and spurs give the slopes the drainage look of eroded rock.
            float wx = x + (Fbm(x, z, 3, 0.0021f, 41.7f) - 0.5f) * 420f;
            float wz = z + (Fbm(x, z, 3, 0.0021f, 13.9f) - 0.5f) * 420f;
            float crest = Ridge(wx, wz, 6, 0.0016f, 19.3f);
            h += outer * (60f + 290f * crest * crest * 1.25f) + S(0.85f, 1f, edge) * 60f;
            float far = S(720f, 980f, r);
            float gully = Ridge(wx * 1.0f, wz * 1.0f, 4, 0.0075f, 3.3f) - 0.5f;
            h += far * (gully * 34f + (Fbm(x, z, 4, 0.02f, 7.7f) - 0.5f) * 7f) * (0.4f + crest);
            // The northern half of the loop climbs
            h += S(150f, 520f, z) * (30f + Fbm(x, z, 3, 0.005f, 8.8f) * 25f) * (1 - outer);
            // Lake basin in the middle
            float lake = Mathf.Exp(-(r / 250f) * (r / 250f));
            h -= lake * 30f;
            return h;
        }

        static float Gorge(float x, float z)
        {
            float centre = 20f + 30f * Mathf.Sin(x * 0.012f);
            float d = Mathf.Abs(z - centre);
            float mask = S(300f, 380f, x) * (1 - S(900f, 980f, x));
            return mask * (1 - S(14f, 45f, d)) * 34f;
        }

        static float Spur(float x, float z)
        {
            float band = Mathf.Exp(-Mathf.Pow((z - 40f) / 90f, 2));
            return band * S(-330f, -430f, x) * (55f + 30f * Ridge(x, z, 3, 0.006f, 4.4f));
        }

        static float MountainNatural(float x, float z) => MountainBase(x, z) - Gorge(x, z) + Spur(x, z);

        public static TrackDef MountainHighway => new TrackDef
        {
            id = "MountainHighway", displayName = "Mountain Highway", region = "Alpine valley, lake, tunnel and bridge",
            control = MountainControl, startNear = new Vector2(-60, -500),
            natural = MountainNatural, roadBase = MountainBase, city = null,
            waterLevel = 22f, waterRect = new Rect(-1000, -1000, 2000, 2000), roadLamps = true, coastTrees = false,
            // Sun matches the sun in the horn-koppe_snow HDRI (28 degrees high).
            sun = "28,306", alpine = true, skyHdri = "horn-koppe_snow", dayFog = 0.00022f,
        };
    }
}
