using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace VelocityX
{
    /// <summary>
    /// Time of day (day, sunset, night) and weather (clear, rain, fog):
    /// sky, sun, ambient light, fog, wet roads, rain and night-time lights.
    /// Also applies the draw-distance and vegetation settings to the terrain.
    /// </summary>
    public class EnvironmentController : MonoBehaviour
    {
        [Header("Set by the builder")]
        public Light sun;
        public Material skyDay, skySunset, skyNight, skyOvercast;
        public Cubemap reflDay, reflSunset, reflNight, reflOvercast;
        public Terrain terrain;
        public Material[] roadMaterials;
        public Material[] nightEmissives;      // street lamps, windows: bright at night
        public Material water;
        public Volume volume;
        public Light[] nightLights;            // a few real street lights, on at night only

        [Header("Daytime look of this track (set by the builder)")]
        public Vector3 daySunEuler = new Vector3(52, 130, 0);   // matches the sun in the day HDRI
        public float dayFogDensity = 0.0011f;
        public Color dayFogColor = new Color(0.66f, 0.74f, 0.84f);
        public Color dayAmbientSky = new Color(0.5f, 0.6f, 0.75f);
        public Color dayAmbientGround = new Color(0.22f, 0.21f, 0.18f);
        public float dayPostExposure = 0.1f;
        public bool frozenWater;               // alpine lake: ice keeps its colour

        Color[] roadBase;
        float[] roadSmooth;
        Color[] nightBase;
        ParticleSystem rain;
        AudioSource rainAudio;
        Transform cam;
        public TimeOfDay Time_ { get; private set; }
        public Weather Weather { get; private set; }

        struct Look
        {
            public Material sky; public Cubemap refl; public float skyExposure, skyRotation;
            public Vector3 sunEuler; public Color sunColor; public float sunIntensity;
            public Color ambSky, ambEq, ambGround;
            public Color fog; public float fogDensity;
            public float postExposure, temperature;
        }

        void Awake()
        {
            if (roadMaterials != null)
            {
                roadBase = new Color[roadMaterials.Length];
                roadSmooth = new float[roadMaterials.Length];
                for (int i = 0; i < roadMaterials.Length; i++)
                {
                    roadBase[i] = roadMaterials[i].GetColor("_BaseColor");
                    roadSmooth[i] = roadMaterials[i].GetFloat("_Smoothness");
                }
            }
            if (nightEmissives != null)
            {
                nightBase = new Color[nightEmissives.Length];
                for (int i = 0; i < nightEmissives.Length; i++) nightBase[i] = nightEmissives[i].GetColor("_EmissionColor");
            }
        }

        void OnDestroy()
        {
            // Restore shared materials so the edit-time assets are not left "wet" or "night".
            if (roadMaterials != null && roadBase != null)
                for (int i = 0; i < roadMaterials.Length; i++)
                {
                    roadMaterials[i].SetColor("_BaseColor", roadBase[i]);
                    roadMaterials[i].SetFloat("_Smoothness", roadSmooth[i]);
                }
            if (nightEmissives != null && nightBase != null)
                for (int i = 0; i < nightEmissives.Length; i++) nightEmissives[i].SetColor("_EmissionColor", nightBase[i]);
        }

        public void Apply(TimeOfDay tod, Weather weather)
        {
            Time_ = tod; Weather = weather;
            Look l = tod switch
            {
                TimeOfDay.Day => new Look
                {
                    sky = skyDay, refl = reflDay, skyExposure = 1.0f, skyRotation = 0,
                    sunEuler = daySunEuler, sunColor = new Color(1f, 0.96f, 0.9f), sunIntensity = 2.2f,
                    ambSky = dayAmbientSky, ambEq = new Color(0.48f, 0.5f, 0.5f), ambGround = dayAmbientGround,
                    fog = dayFogColor, fogDensity = dayFogDensity, postExposure = dayPostExposure, temperature = 0,
                },
                TimeOfDay.Sunset => new Look
                {
                    sky = skySunset, refl = reflSunset, skyExposure = 1.05f, skyRotation = 0,
                    sunEuler = new Vector3(9, 250, 0), sunColor = new Color(1f, 0.62f, 0.36f), sunIntensity = 2.6f,
                    ambSky = new Color(0.45f, 0.42f, 0.5f), ambEq = new Color(0.55f, 0.4f, 0.32f), ambGround = new Color(0.16f, 0.13f, 0.12f),
                    fog = new Color(0.78f, 0.58f, 0.46f), fogDensity = 0.0014f, postExposure = 0.25f, temperature = 12,
                },
                _ => new Look
                {
                    sky = skyNight, refl = reflNight, skyExposure = 1.4f, skyRotation = 0,
                    sunEuler = new Vector3(38, 200, 0), sunColor = new Color(0.55f, 0.65f, 1f), sunIntensity = 0.35f,
                    ambSky = new Color(0.07f, 0.09f, 0.16f), ambEq = new Color(0.05f, 0.06f, 0.09f), ambGround = new Color(0.02f, 0.02f, 0.03f),
                    fog = new Color(0.04f, 0.05f, 0.08f), fogDensity = 0.0018f, postExposure = 0.45f, temperature = -10,
                },
            };

            if (weather == Weather.Rain)
            {
                if (tod != TimeOfDay.Night) { l.sky = skyOvercast; l.refl = reflOvercast; l.skyExposure = tod == TimeOfDay.Sunset ? 0.6f : 0.9f; }
                l.sunIntensity *= 0.3f;
                l.fog = Color.Lerp(l.fog, new Color(0.45f, 0.5f, 0.55f) * (tod == TimeOfDay.Night ? 0.15f : 1f), 0.7f);
                l.fogDensity *= 2.6f;
                l.ambSky *= 0.85f;
            }
            else if (weather == Weather.Fog)
            {
                l.fog = Color.Lerp(l.fog, new Color(0.75f, 0.78f, 0.8f) * (tod == TimeOfDay.Night ? 0.12f : 1f), 0.7f);
                l.fogDensity *= 5f;
                l.sunIntensity *= 0.6f;
            }

            // Sky & reflections
            var sky = new Material(l.sky);
            sky.SetFloat("_Exposure", l.skyExposure);
            sky.SetFloat("_Rotation", l.skyRotation);
            RenderSettings.skybox = sky;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = l.refl;
            RenderSettings.reflectionIntensity = tod == TimeOfDay.Night ? 0.6f : 1f;

            // Sun
            sun.transform.rotation = Quaternion.Euler(l.sunEuler);
            sun.color = l.sunColor;
            sun.intensity = l.sunIntensity;
            RenderSettings.sun = sun;

            // Ambient
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = l.ambSky;
            RenderSettings.ambientEquatorColor = l.ambEq;
            RenderSettings.ambientGroundColor = l.ambGround;

            // Fog
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = l.fog;
            RenderSettings.fogDensity = l.fogDensity;

            // Post
            if (volume != null)
            {
                if (volume.profile.TryGet(out ColorAdjustments ca)) ca.postExposure.value = l.postExposure;
                if (volume.profile.TryGet(out WhiteBalance wb)) wb.temperature.value = l.temperature;
            }

            // Wet roads
            bool wet = weather == Weather.Rain;
            CarEffects.WetRoads = wet;
            CarEffects.SnowGround = frozenWater;   // alpine track
            CarController.WeatherGrip = wet ? 0.86f : 1f;
            if (roadMaterials != null)
                for (int i = 0; i < roadMaterials.Length; i++)
                {
                    roadMaterials[i].SetColor("_BaseColor", wet ? roadBase[i] * 0.55f : roadBase[i]);
                    roadMaterials[i].SetFloat("_Smoothness", wet ? 0.86f : roadSmooth[i]);
                }

            // Night lights
            bool night = tod == TimeOfDay.Night || (tod == TimeOfDay.Sunset && weather != Weather.Clear);
            CarEffects.NightLights = night || weather == Weather.Fog || weather == Weather.Rain;
            if (nightEmissives != null)
                for (int i = 0; i < nightEmissives.Length; i++)
                    nightEmissives[i].SetColor("_EmissionColor", nightBase[i] * (night ? 1f : tod == TimeOfDay.Sunset ? 0.25f : 0f));

            if (nightLights != null)
            {
                bool realLights = night && SettingsManager.Current.shadowQuality >= 1;
                foreach (var nl in nightLights) if (nl != null) nl.enabled = realLights;
            }
            if (water != null && !frozenWater) water.SetColor("_BaseColor", tod == TimeOfDay.Night ? new Color(0.01f, 0.02f, 0.035f) : tod == TimeOfDay.Sunset ? new Color(0.05f, 0.09f, 0.12f) : new Color(0.03f, 0.13f, 0.18f));

            SetupRain(wet);
            ApplyQuality();
        }

        void SetupRain(bool on)
        {
            if (!on)
            {
                if (rain != null) rain.gameObject.SetActive(false);
                if (rainAudio != null) rainAudio.Stop();
                return;
            }
            if (rain == null)
            {
                var go = new GameObject("Rain");
                rain = go.AddComponent<ParticleSystem>();
                rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = rain.main;
                main.loop = true;
                main.startLifetime = 1.1f;
                main.startSpeed = 0;
                main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.04f);
                main.startColor = new Color(0.75f, 0.8f, 0.9f, 0.45f);
                main.maxParticles = 4000;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var vel = rain.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
                vel.x = new ParticleSystem.MinMaxCurve(-1f, -1f); vel.y = new ParticleSystem.MinMaxCurve(-22f, -22f); vel.z = new ParticleSystem.MinMaxCurve(0.5f, 0.5f);
                var shape = rain.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(40, 1, 40);
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.045f; r.lengthScale = 1f;
                r.sharedMaterial = CarMaterials.Template("VX_Rain");
                r.shadowCastingMode = ShadowCastingMode.Off;
                rainAudio = go.AddComponent<AudioSource>();
                rainAudio.clip = ProceduralAudio.Noise("Rain", 0.5f, 0.08f, 3f, 0.002f);
                rainAudio.loop = true; rainAudio.spatialBlend = 0;
            }
            rain.gameObject.SetActive(true);
            var em = rain.emission;
            int[] rates = { 900, 1600, 2600, 3400 };
            em.rateOverTime = rates[Mathf.Clamp(SettingsManager.Current.vegetation, 0, 3)];
            rain.Play();
            rainAudio.volume = 0.35f * AudioManager.SfxVolume;
            rainAudio.Play();
        }

        public void ApplyQuality()
        {
            var s = SettingsManager.Current;
            SettingsManager.ApplyToLight(sun);
            if (terrain != null)
            {
                float[] treeDist = { 220f, 380f, 600f, 900f };
                float[] pixelError = { 12f, 8f, 5f, 3f };
                terrain.treeDistance = treeDist[Mathf.Clamp(s.vegetation, 0, 3)];
                terrain.treeMaximumFullLODCount = 50 + s.vegetation * 100;
                terrain.heightmapPixelError = pixelError[Mathf.Clamp(s.drawDistance, 0, 3)];
                terrain.basemapDistance = 150 + s.drawDistance * 150;
                terrain.shadowCastingMode = s.shadowQuality >= 2 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                float[] grassDist = { 0f, 45f, 80f, 130f };
                float[] grassDensity = { 0f, 0.5f, 0.8f, 1f };
                int v = Mathf.Clamp(s.vegetation, 0, 3);
                terrain.drawTreesAndFoliage = true;
                terrain.detailObjectDistance = grassDist[v];
                terrain.detailObjectDensity = grassDensity[v];
            }
        }

        void LateUpdate()
        {
            if (cam == null && Camera.main != null) cam = Camera.main.transform;
            if (rain != null && rain.gameObject.activeSelf && cam != null)
                rain.transform.position = cam.position + Vector3.up * 14f + cam.forward * 8f;
            if (water != null)
            {
                float t = Time.time;
                water.SetTextureOffset("_BumpMap", new Vector2(t * 0.006f, t * 0.004f));
            }
        }
    }
}
