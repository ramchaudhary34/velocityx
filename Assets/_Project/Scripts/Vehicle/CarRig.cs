using System.Collections.Generic;
using UnityEngine;

namespace VelocityX
{
    /// <summary>
    /// References to the parts of a built car, and live customisation
    /// (paint, rims, lights) without rebuilding meshes.
    /// </summary>
    public class CarRig : MonoBehaviour
    {
        public VehicleData data;
        public CarCustomization custom;
        public CarShape shape;

        public Transform[] wheelPivots = new Transform[4];   // FL, FR, RL, RR (steer)
        public Transform[] wheelSpins = new Transform[4];    // spin around X
        public Transform steeringWheel;
        public Transform cockpitPoint, bumperPoint, model;
        public Transform[] exhausts;
        public GameObject underglow;
        public Light underglowLight;
        public Light[] headlights;

        public Material paint, stripe, rim, caliper, glass, headlight, taillight;
        readonly List<Renderer> renderers = new List<Renderer>();
        float brakeLevel = -1f, headLevel = -1f;

        public void Register(Renderer r) => renderers.Add(r);

        public void ApplyCustomization(CarCustomization c)
        {
            custom = c;
            CarMaterials.ApplyPaint(paint, c.paint, c.finish);
            CarMaterials.ApplyPaint(stripe, c.stripeColor, c.finish == 4 ? 0 : c.finish);
            CarMaterials.SetColor(rim, c.rimColor);
            float rimSmooth = c.rimColor.grayscale < 0.2f ? 0.55f : 0.85f;
            rim.SetFloat("_Smoothness", rimSmooth);
            CarMaterials.SetColor(caliper, c.caliperColor);
            var gc = Color.Lerp(new Color(0.16f, 0.2f, 0.24f, 0.35f), new Color(0.01f, 0.012f, 0.015f, 0.93f), c.tint);
            CarMaterials.SetColor(glass, gc);
            if (underglow != null)
            {
                underglow.SetActive(c.underglow > 0);
                var m = underglow.GetComponent<Renderer>().sharedMaterial;
                m.SetColor("_EmissionColor", c.underglowColor * 4f);
                m.SetColor("_BaseColor", c.underglowColor);
                if (underglowLight != null) underglowLight.color = c.underglowColor;
            }
        }

        /// <summary>0 = off, 1 = running lights, 2 = braking.</summary>
        public void SetTaillights(float level)
        {
            if (Mathf.Abs(level - brakeLevel) < 0.01f) return;
            brakeLevel = level;
            taillight.SetColor("_EmissionColor", new Color(1f, 0.02f, 0.01f) * Mathf.Lerp(0.4f, 9f, level / 2f));
        }

        public void SetHeadlights(float level, bool realLights)
        {
            if (Mathf.Abs(level - headLevel) < 0.01f) return;
            headLevel = level;
            headlight.SetColor("_EmissionColor", new Color(0.85f, 0.92f, 1f) * Mathf.Lerp(0.6f, 7f, level));
            if (headlights != null)
                foreach (var l in headlights) if (l != null) l.enabled = realLights && level > 0.5f;
        }

        public void SetLayer(int layer)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        void OnDestroy()
        {
            // Materials are per-car instances; free them with the car.
            foreach (var m in new[] { paint, stripe, rim, caliper, glass, headlight, taillight })
                if (m != null) Destroy(m);
            if (underglow != null)
            {
                var r = underglow.GetComponent<Renderer>();
                if (r != null && r.sharedMaterial != null) Destroy(r.sharedMaterial);
            }
        }
    }

    /// <summary>Loads the material templates from Resources and makes per-car copies.</summary>
    public static class CarMaterials
    {
        static readonly Dictionary<string, Material> templates = new Dictionary<string, Material>();

        public static Material Template(string name)
        {
            if (!templates.TryGetValue(name, out var m) || m == null)
            {
                m = Resources.Load<Material>("Materials/" + name);
                if (m == null)
                {
                    Debug.LogWarning($"Missing material template {name}; run Velocity X > Build Game.");
                    m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                }
                templates[name] = m;
            }
            return m;
        }

        public static Material Instance(string name) => new Material(Template(name));

        public static void SetColor(Material m, Color c)
        {
            if (m == null) return;
            m.SetColor("_BaseColor", c);
        }

        /// <summary>0 gloss, 1 metallic, 2 pearl, 3 matte, 4 chrome.</summary>
        public static void ApplyPaint(Material m, Color c, int finish)
        {
            if (m == null) return;
            // Toned-down gloss: realistic paint reflects the world without mirror-like hot spots.
            float metallic = 0.05f, smooth = 0.7f, coat = 0.8f;
            switch (finish)
            {
                case 0: metallic = 0.05f; smooth = 0.7f; break;
                case 1: metallic = 0.55f; smooth = 0.65f; break;
                case 2: metallic = 0.4f; smooth = 0.68f; c = Color.Lerp(c, Color.white, 0.12f); break;
                case 3: metallic = 0.15f; smooth = 0.3f; coat = 0f; break;
                case 4: metallic = 1f; smooth = 0.85f; c = Color.Lerp(c, Color.white, 0.55f); break;
            }
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_ClearCoatMask"))
            {
                m.SetFloat("_ClearCoatMask", coat);
                m.SetFloat("_ClearCoatSmoothness", 0.85f);
            }
        }

        /// <summary>Uses the clear-coat shader only when Settings > Reflections is at its highest.</summary>
        public static string PaintTemplate => SettingsManager.Current != null && SettingsManager.Current.reflectionQuality >= 2
            ? "VX_CarPaint" : "VX_CarPaintSimple";
    }
}
