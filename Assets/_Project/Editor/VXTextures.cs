using System.IO;
using UnityEditor;
using UnityEngine;

namespace VelocityX.EditorTools
{
    /// <summary>Procedurally generated textures saved as PNG assets.</summary>
    public static class VXTextures
    {
        public const string Folder = "Assets/_Project/Generated/Textures";

        public static Texture2D Save(Texture2D tex, string name, bool normal = false, bool linear = false, TextureWrapMode wrap = TextureWrapMode.Repeat, bool alpha = true)
        {
            Directory.CreateDirectory(Folder);
            string path = $"{Folder}/{name}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.sRGBTexture = !linear && !normal;
            imp.wrapMode = wrap;
            imp.mipmapEnabled = true;
            imp.alphaIsTransparency = alpha && !normal && !linear;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Texture2D New(int w, int h) => new Texture2D(w, h, TextureFormat.RGBA32, false, false);

        // ---------------------------------------------------------- tileable noise

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                int n = x * 374761393 + y * 668265263 + seed * 982451653;
                n = (n ^ (n >> 13)) * 1274126177;
                return ((n ^ (n >> 16)) & 0xffffff) / (float)0xffffff;
            }
        }

        /// <summary>Value noise that tiles with the given period.</summary>
        public static float TileNoise(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            int Wrap(int v) => ((v % period) + period) % period;
            float a = Hash(Wrap(x0), Wrap(y0), seed), b = Hash(Wrap(x0 + 1), Wrap(y0), seed);
            float c = Hash(Wrap(x0), Wrap(y0 + 1), seed), d = Hash(Wrap(x0 + 1), Wrap(y0 + 1), seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        public static float TileFbm(float u, float v, int baseFreq, int octaves, int seed)
        {
            float sum = 0, amp = 0.5f, norm = 0;
            int f = baseFreq;
            for (int o = 0; o < octaves; o++)
            {
                sum += TileNoise(u * f, v * f, f, seed + o * 17) * amp;
                norm += amp; amp *= 0.5f; f *= 2;
            }
            return sum / norm;
        }

        // ---------------------------------------------------------- textures

        /// <summary>URP metallic/smoothness map (R = metallic, A = smoothness) from a roughness map.</summary>
        public static Texture2D MetalSmoothFromRough(string roughPath, string name, float metallic, float smoothScale = 1f)
        {
            var src = new Texture2D(2, 2);
            src.LoadImage(File.ReadAllBytes(roughPath));
            var px = src.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                byte s = (byte)Mathf.Clamp((255 - px[i].r) * smoothScale, 0, 255);
                byte m = (byte)(metallic * 255);
                px[i] = new Color32(m, m, m, s);
            }
            var tex = New(src.width, src.height);
            tex.SetPixels32(px); tex.Apply();
            return Save(tex, name, linear: true);
        }

        public static Texture2D SoftParticle()
        {
            int s = 64; var tex = New(s, s);
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(s / 2f, s / 2f)) / (s / 2f);
                    float a = Mathf.Pow(Mathf.Clamp01(1 - d), 1.6f);
                    tex.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            tex.Apply();
            return Save(tex, "SoftParticle", wrap: TextureWrapMode.Clamp);
        }

        public static Texture2D Smoke()
        {
            int s = 128; var tex = New(s, s);
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(s / 2f, s / 2f)) / (s / 2f);
                    float n = TileFbm(x / (float)s, y / (float)s, 4, 4, 3);
                    float a = Mathf.Clamp01((1 - d) * 1.4f) * Mathf.Clamp01(n * 1.6f - 0.2f);
                    tex.SetPixel(x, y, new Color(1, 1, 1, a * a));
                }
            tex.Apply();
            return Save(tex, "Smoke", wrap: TextureWrapMode.Clamp);
        }

        /// <summary>Tileable ripple normal map for the sea.</summary>
        public static Texture2D WaterNormal()
        {
            int s = 256; var h = new float[s, s];
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                    h[x, y] = TileFbm(x / (float)s, y / (float)s, 8, 5, 41);
            return Save(HeightToNormal(h, s, 6f), "WaterNormal", normal: true);
        }

        public static Texture2D HeightToNormal(float[,] h, int s, float strength)
        {
            var tex = New(s, s);
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float dx = h[(x + 1) % s, y] - h[(x - 1 + s) % s, y];
                    float dy = h[x, (y + 1) % s] - h[x, (y - 1 + s) % s];
                    var n = new Vector3(-dx * strength, -dy * strength, 1).normalized;
                    tex.SetPixel(x, y, new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1));
                }
            tex.Apply();
            return tex;
        }

        /// <summary>
        /// Glass-and-steel facade (4x4 windows per tile): albedo, metallic/smoothness and
        /// a night-time emission mask with some windows lit.
        /// </summary>
        public static void Facade(int variant, out Texture2D albedo, out Texture2D metal, out Texture2D emission)
        {
            int s = 512; int cells = 4; int cell = s / cells;
            var a = New(s, s); var m = New(s, s); var e = New(s, s);
            var rng = new System.Random(100 + variant);
            Color frame = variant == 0 ? new Color(0.52f, 0.53f, 0.55f) : variant == 1 ? new Color(0.18f, 0.19f, 0.21f) : new Color(0.62f, 0.58f, 0.52f);
            Color glass = variant == 0 ? new Color(0.12f, 0.17f, 0.22f) : variant == 1 ? new Color(0.08f, 0.12f, 0.16f) : new Color(0.16f, 0.2f, 0.24f);
            var lit = new bool[cells, cells];
            var warm = new Color[cells, cells];
            for (int i = 0; i < cells; i++) for (int j = 0; j < cells; j++)
            {
                lit[i, j] = rng.NextDouble() < 0.45;
                float t = (float)rng.NextDouble();
                warm[i, j] = Color.Lerp(new Color(1f, 0.78f, 0.45f), new Color(0.75f, 0.85f, 1f), t * t);
            }
            float mull = variant == 1 ? 0.05f : 0.12f;
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    int cx = x / cell, cy = y / cell;
                    float fx = (x % cell) / (float)cell, fy = (y % cell) / (float)cell;
                    bool isFrame = fx < mull || fx > 1 - mull * 0.5f || fy < mull * 1.6f || fy > 1 - mull * 0.4f;
                    float n = TileNoise(x / 16f, y / 16f, s / 16, 7) * 0.08f;
                    if (isFrame)
                    {
                        a.SetPixel(x, y, frame * (0.92f + n));
                        m.SetPixel(x, y, new Color(0.1f, 0.1f, 0.1f, 0.35f));
                        e.SetPixel(x, y, Color.black);
                    }
                    else
                    {
                        float grad = Mathf.Lerp(0.85f, 1.15f, fy);
                        a.SetPixel(x, y, glass * grad);
                        m.SetPixel(x, y, new Color(0.8f, 0.8f, 0.8f, 0.92f));
                        var w = lit[cx, cy] ? warm[cx, cy] * Mathf.Lerp(0.7f, 1f, fy) : Color.black;
                        e.SetPixel(x, y, w);
                    }
                }
            a.Apply(); m.Apply(); e.Apply();
            albedo = Save(a, "Facade" + variant);
            metal = Save(m, "Facade" + variant + "_MS", linear: true);
            emission = Save(e, "Facade" + variant + "_E");
        }

        public static Texture2D Crowd()
        {
            int w = 512, h = 64; var tex = New(w, h);
            var rng = new System.Random(5);
            Color[] shirts = { Color.white, new Color(0.9f, 0.1f, 0.1f), new Color(0.1f, 0.3f, 0.9f), new Color(1f, 0.8f, 0.1f), new Color(0.1f, 0.1f, 0.1f), new Color(0.2f, 0.7f, 0.3f), new Color(1f, 0.45f, 0.1f) };
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) tex.SetPixel(x, y, new Color(0.12f, 0.12f, 0.14f));
            for (int i = 0; i < 1400; i++)
            {
                int cx = rng.Next(w), cy = rng.Next(h);
                Color c = shirts[rng.Next(shirts.Length)] * (0.6f + (float)rng.NextDouble() * 0.4f);
                Color skin = Color.Lerp(new Color(0.95f, 0.75f, 0.6f), new Color(0.35f, 0.22f, 0.15f), (float)rng.NextDouble());
                for (int y = -3; y <= 3; y++) for (int x = -2; x <= 2; x++)
                {
                    int px = (cx + x + w) % w, py = Mathf.Clamp(cy + y, 0, h - 1);
                    tex.SetPixel(px, py, y > 1 ? skin : c);
                }
            }
            tex.Apply();
            return Save(tex, "Crowd");
        }

        public static Texture2D Stripes(string name, Color a, Color b, int count, int w = 128, int h = 8)
        {
            var tex = New(w, h);
            for (int x = 0; x < w; x++)
            {
                bool first = (x * count / w) % 2 == 0;
                for (int y = 0; y < h; y++) tex.SetPixel(x, y, first ? a : b);
            }
            tex.Apply();
            return Save(tex, name);
        }

        public static Texture2D Checker()
        {
            int w = 128, h = 16; var tex = New(w, h);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                tex.SetPixel(x, y, ((x / 8) + (y / 8)) % 2 == 0 ? Color.white : new Color(0.05f, 0.05f, 0.05f));
            tex.Apply();
            tex.filterMode = FilterMode.Point;
            return Save(tex, "Checker");
        }

        /// <summary>Subtle brushed noise used on the showroom floor.</summary>
        public static Texture2D FloorNormal()
        {
            int s = 256; var h = new float[s, s];
            for (int y = 0; y < s; y++) for (int x = 0; x < s; x++)
                h[x, y] = TileFbm(x / (float)s, y / (float)s, 16, 3, 77) * 0.6f + ((x % 64 == 0 || y % 64 == 0) ? -0.4f : 0);
            return Save(HeightToNormal(h, s, 2f), "FloorNormal", normal: true);
        }

        // ---------------------------------------------------------- vegetation

        /// <summary>
        /// Alpha-cutout foliage card: a branch spray of needles (pine) or overlapping leaves
        /// (broadleaf), with colour variation and darker inner layers for depth.
        /// </summary>
        public static Texture2D FoliageCard(bool pine, int seed)
        {
            int s = 512; var tex = New(s, s);
            var col = new Color[s * s];
            for (int i = 0; i < col.Length; i++) col[i] = new Color(0, 0, 0, 0);
            var r = new System.Random(seed);
            float Rnd() => (float)r.NextDouble();
            Color baseA = pine ? new Color(0.10f, 0.20f, 0.09f) : new Color(0.20f, 0.33f, 0.09f);
            Color baseB = pine ? new Color(0.20f, 0.32f, 0.13f) : new Color(0.38f, 0.50f, 0.16f);

            void Plot(float fx, float fy, Color c, float rad)
            {
                int x0 = Mathf.FloorToInt(fx - rad), x1 = Mathf.CeilToInt(fx + rad), y0 = Mathf.FloorToInt(fy - rad), y1 = Mathf.CeilToInt(fy + rad);
                for (int y = Mathf.Max(0, y0); y <= Mathf.Min(s - 1, y1); y++)
                    for (int x = Mathf.Max(0, x0); x <= Mathf.Min(s - 1, x1); x++)
                    {
                        float d = Mathf.Sqrt((x - fx) * (x - fx) + (y - fy) * (y - fy));
                        if (d > rad) continue;
                        col[y * s + x] = new Color(c.r, c.g, c.b, 1);
                    }
            }
            void Line(Vector2 a, Vector2 b, Color c, float w)
            {
                int steps = Mathf.CeilToInt(Vector2.Distance(a, b) / 0.7f) + 1;
                for (int k = 0; k <= steps; k++) { var p = Vector2.Lerp(a, b, k / (float)steps); Plot(p.x, p.y, c, w); }
            }

            if (pine)
            {
                // A few drooping twigs fanning from the bottom centre, each covered in needles.
                for (int layer = 0; layer < 3; layer++)
                {
                    float shade = 0.55f + layer * 0.22f;
                    int twigs = 6 + layer * 2;
                    for (int t = 0; t < twigs; t++)
                    {
                        float ang = Mathf.Lerp(-1.05f, 1.05f, (t + Rnd() * 0.6f) / twigs);
                        Vector2 a = new Vector2(s * 0.5f, s * 0.04f);
                        Vector2 dir = new Vector2(Mathf.Sin(ang), Mathf.Cos(ang));
                        float len = s * (0.55f + Rnd() * 0.35f) * (1 - Mathf.Abs(ang) * 0.25f);
                        Vector2 prev = a;
                        int segs = 40;
                        for (int k = 1; k <= segs; k++)
                        {
                            float f = k / (float)segs;
                            Vector2 p = a + dir * len * f + new Vector2(0, -f * f * len * 0.12f);
                            Line(prev, p, new Color(0.16f, 0.11f, 0.07f) * shade, 1.4f);
                            prev = p;
                            // Needles on both sides
                            for (int side = -1; side <= 1; side += 2)
                            {
                                Vector2 nd = new Vector2(dir.y, -dir.x) * side;
                                nd = (nd * 0.8f + dir * 0.6f).normalized;
                                float nl = s * 0.045f * (1.1f - f * 0.5f) * (0.8f + Rnd() * 0.4f);
                                var c = Color.Lerp(baseA, baseB, Rnd()) * shade * (0.85f + f * 0.3f);
                                Line(p, p + nd * nl, c, 1.1f);
                            }
                        }
                    }
                }
            }
            else
            {
                // Overlapping leaves; back layers darker.
                for (int layer = 0; layer < 3; layer++)
                {
                    float shade = 0.5f + layer * 0.25f;
                    int leaves = 70 + layer * 30;
                    for (int l = 0; l < leaves; l++)
                    {
                        // Inside a soft cloud shape
                        float a = Rnd() * Mathf.PI * 2, rr = Mathf.Sqrt(Rnd()) * s * 0.42f;
                        Vector2 c0 = new Vector2(s * 0.5f + Mathf.Cos(a) * rr, s * 0.5f + Mathf.Sin(a) * rr * 0.85f);
                        float ang = Rnd() * Mathf.PI * 2;
                        Vector2 d = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                        float len = s * (0.035f + Rnd() * 0.025f), wid = len * 0.45f;
                        var c = Color.Lerp(baseA, baseB, Rnd()) * shade;
                        if (Rnd() < 0.12f) c = Color.Lerp(c, new Color(0.45f, 0.45f, 0.15f), 0.4f);
                        // ellipse leaf
                        for (float u = -1; u <= 1; u += 0.08f)
                        {
                            float w = Mathf.Sqrt(Mathf.Max(0, 1 - u * u)) * wid;
                            Vector2 p = c0 + d * u * len;
                            var cc = c * (0.85f + 0.3f * (u * 0.5f + 0.5f));
                            Plot(p.x, p.y, cc, Mathf.Max(0.8f, w));
                        }
                    }
                }
            }
            // Bleed colour into transparent texels so mipmaps do not get dark fringes.
            Color avg = pine ? baseA * 0.8f : baseA;
            for (int i = 0; i < col.Length; i++) if (col[i].a == 0) col[i] = new Color(avg.r, avg.g, avg.b, 0);
            tex.SetPixels(col);
            tex.Apply();
            var t2 = Save(tex, pine ? "FoliagePine" + seed : "FoliageLeaf" + seed, wrap: TextureWrapMode.Clamp);
            var imp = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t2));
            imp.mipMapsPreserveCoverage = true; imp.alphaTestReferenceValue = 0.5f; imp.SaveAndReimport();
            return t2;
        }

        /// <summary>Black chevron arrows on a yellow road-sign board with a white rim.</summary>
        public static Texture2D Chevron()
        {
            int s = 128; var tex = New(s, s);
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float u = x / (float)s, v = y / (float)s;
                    Color c = new Color(1f, 0.78f, 0.05f);
                    if (u < 0.04f || u > 0.96f || v < 0.04f || v > 0.96f) c = Color.white;
                    else
                    {
                        // two arrows pointing right: |v-0.5| + (u - offset) pattern
                        float a = Mathf.Repeat(u * 2.2f + Mathf.Abs(v - 0.5f) * 1.6f, 1f);
                        if (a < 0.38f && v > 0.14f && v < 0.86f && u > 0.1f && u < 0.9f) c = new Color(0.03f, 0.03f, 0.03f);
                    }
                    tex.SetPixel(x, y, c);
                }
            tex.Apply();
            return Save(tex, "Chevron", wrap: TextureWrapMode.Clamp, alpha: false);
        }

        /// <summary>Clump of grass blades for terrain detail.</summary>
        public static Texture2D GrassBlades()
        {
            int w = 256, h = 256; var tex = New(w, h);
            var col = new Color[w * h];
            for (int i = 0; i < col.Length; i++) col[i] = new Color(0.25f, 0.33f, 0.12f, 0);
            var r = new System.Random(9);
            for (int b = 0; b < 70; b++)
            {
                float x0 = 20 + (float)r.NextDouble() * (w - 40);
                float height = h * (0.45f + (float)r.NextDouble() * 0.53f);
                float lean = ((float)r.NextDouble() - 0.5f) * 70f;
                float width = 3.5f + (float)r.NextDouble() * 3f;
                var c = Color.Lerp(new Color(0.18f, 0.3f, 0.08f), new Color(0.48f, 0.55f, 0.2f), (float)r.NextDouble());
                for (int y = 0; y < height; y++)
                {
                    float f = y / height;
                    float x = x0 + lean * f * f;
                    float ww = width * (1 - f);
                    var cc = c * (0.6f + 0.5f * f);
                    for (int xx = Mathf.FloorToInt(x - ww); xx <= Mathf.CeilToInt(x + ww); xx++)
                        if (xx >= 0 && xx < w) col[y * w + xx] = new Color(cc.r, cc.g, cc.b, 1);
                }
            }
            tex.SetPixels(col);
            tex.Apply();
            return Save(tex, "GrassBlades", wrap: TextureWrapMode.Clamp);
        }
    }
}
