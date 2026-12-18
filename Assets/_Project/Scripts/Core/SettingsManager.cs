using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace VelocityX
{
    /// <summary>
    /// Loads, saves and applies <see cref="GameSettings"/>.
    /// Scenes register their camera and post-processing volume so changes apply live.
    /// The URP asset is cloned at start so runtime changes never touch the project asset.
    /// </summary>
    public static class SettingsManager
    {
        public static GameSettings Current { get; private set; }
        public static event Action Changed;

        static UniversalRenderPipelineAsset runtimeAsset;
        static bool initialised;

        public static void Init()
        {
            if (initialised) return;
            initialised = true;
            Current = SaveSystem.Load<GameSettings>("settings");
            if (Current.preset < 0)
            {
                Current.ApplyPreset(GameSettings.DetectPreset());
                Save();
            }
            var baseAsset = QualitySettings.renderPipeline as UniversalRenderPipelineAsset
                            ?? GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
            if (baseAsset != null)
            {
                runtimeAsset = UnityEngine.Object.Instantiate(baseAsset);
                runtimeAsset.name = baseAsset.name + " (Runtime)";
                QualitySettings.renderPipeline = runtimeAsset;
            }
            ApplyGlobal();
        }

        public static void Save() => SaveSystem.Save("settings", Current);

        /// <summary>Call after changing any field of <see cref="Current"/>.</summary>
        public static void NotifyChanged(bool save = true)
        {
            ApplyGlobal();
            if (save) Save();
            Changed?.Invoke();
        }

        static void ApplyGlobal()
        {
            var s = Current;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = s.frameRate;
            QualitySettings.globalTextureMipmapLimit = Mathf.Clamp(s.textureQuality, 0, 2);
            QualitySettings.lodBias = GameSettings.LodBias[Mathf.Clamp(s.drawDistance, 0, 3)];
            QualitySettings.anisotropicFiltering = s.textureQuality == 0 ? AnisotropicFiltering.Enable : AnisotropicFiltering.Disable;
            AudioListener.volume = s.masterVolume;

            if (runtimeAsset != null)
            {
                runtimeAsset.renderScale = Mathf.Clamp(s.renderScale, 0.5f, 1f);
                runtimeAsset.supportsHDR = s.hdr;
                runtimeAsset.msaaSampleCount = s.antiAliasing == 4 ? 4 : s.antiAliasing == 3 ? 2 : 1;
                float[] shadowDist = { 0f, 60f, 110f, 180f };
                int[] shadowRes = { 256, 1024, 2048, 2048 };
                runtimeAsset.shadowDistance = shadowDist[Mathf.Clamp(s.shadowQuality, 0, 3)];
                runtimeAsset.mainLightShadowmapResolution = shadowRes[Mathf.Clamp(s.shadowQuality, 0, 3)];
                runtimeAsset.shadowCascadeCount = s.shadowQuality >= 3 ? 3 : s.shadowQuality == 2 ? 2 : 1;
            }
        }

        /// <summary>Camera level options: anti-aliasing, post-processing, draw distance.</summary>
        public static void ApplyToCamera(Camera cam, bool limitFar = true)
        {
            if (cam == null) return;
            var s = Current;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = s.postProcessing;
            data.antialiasing = s.antiAliasing == 1 ? AntialiasingMode.FastApproximateAntialiasing
                              : s.antiAliasing == 2 ? AntialiasingMode.SubpixelMorphologicalAntiAliasing
                              : AntialiasingMode.None;
            data.antialiasingQuality = AntialiasingQuality.High;
            data.renderShadows = s.shadowQuality > 0;
            cam.allowHDR = s.hdr;
            cam.allowMSAA = s.antiAliasing >= 3;
            if (limitFar) cam.farClipPlane = GameSettings.DrawDistances[Mathf.Clamp(s.drawDistance, 0, 3)];
        }

        /// <summary>Turns individual post effects on and off.</summary>
        public static void ApplyToVolume(VolumeProfile profile)
        {
            if (profile == null) return;
            var s = Current;
            if (profile.TryGet(out Bloom bloom)) bloom.active = s.bloom;
            if (profile.TryGet(out MotionBlur mb)) mb.active = s.motionBlur && s.speedEffects;
            if (profile.TryGet(out DepthOfField dof)) dof.active = s.depthOfField;
        }

        public static void ApplyToLight(Light sun)
        {
            if (sun == null) return;
            sun.shadows = Current.shadowQuality == 0 ? LightShadows.None
                        : Current.shadowQuality == 1 ? LightShadows.Hard : LightShadows.Soft;
        }

        public static float SpeedFactor => Current.useMph ? 2.23694f : 3.6f;
        public static string SpeedUnit => Current.useMph ? "MPH" : "KM/H";
    }
}
