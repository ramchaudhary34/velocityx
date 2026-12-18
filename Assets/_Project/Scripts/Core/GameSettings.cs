using System;
using UnityEngine;

namespace VelocityX
{
    public enum QualityPreset { Low, Medium, High, Ultra, Custom }

    /// <summary>
    /// Every option the player can change. Saved as JSON next to the profile.
    /// </summary>
    [Serializable]
    public class GameSettings
    {
        public int version = 2;

        // ---------- Graphics ----------
        public int preset = -1;                 // -1 = not chosen yet (auto-detect), else QualityPreset
        public float renderScale = 1f;          // 0.5 .. 1
        public int shadowQuality = 2;           // 0 off, 1 low, 2 medium, 3 high
        public int textureQuality = 0;          // 0 full, 1 half, 2 quarter
        public int antiAliasing = 1;            // 0 off, 1 FXAA, 2 SMAA, 3 MSAA 2x, 4 MSAA 4x
        public int reflectionQuality = 2;       // 0 off, 1 sky only, 2 clear-coat paint
        public int drawDistance = 2;            // 0 near .. 3 ultra
        public int vegetation = 2;              // 0 low .. 3 ultra
        public bool postProcessing = true;
        public bool bloom = true;
        public bool motionBlur = true;
        public bool depthOfField = true;
        public bool hdr = true;
        public int frameRate = 60;              // 30, 45, 60, 90, 120
        public bool showFps = false;

        // ---------- Audio ----------
        public float masterVolume = 1f;
        public float musicVolume = 0.55f;
        public float sfxVolume = 0.9f;
        public float engineVolume = 0.9f;
        public float uiVolume = 0.8f;

        // ---------- Controls ----------
        public int controlLayout = 1;           // 0 steering wheel, 1 buttons, 2 tilt
        public float steerSensitivity = 1f;     // 0.5 .. 1.5
        public float tiltSensitivity = 1f;
        public float controlsOpacity = 0.75f;
        public float controlsSize = 1f;         // 0.8 .. 1.3
        public int touchControls = 0;           // 0 auto, 1 always, 2 never
        public bool autoAccelerate = false;
        public bool vibration = true;
        public int steeringAssist = 1;          // 0 off, 1 low, 2 high
        public bool tractionControl = true;
        public bool abs = true;
        public bool driftAssist = true;

        // ---------- Gameplay & camera ----------
        public bool useMph = false;
        public int defaultCamera = 0;
        public float fieldOfView = 60f;         // 50 .. 75
        public bool cameraShake = true;
        public bool speedEffects = true;
        public bool showMinimap = true;
        public bool raceCinematic = true;
        public bool playIntro = true;

        public GameSettings Clone() => (GameSettings)MemberwiseClone();

        /// <summary>Fills the graphics fields from a preset.</summary>
        public void ApplyPreset(QualityPreset p)
        {
            preset = (int)p;
            switch (p)
            {
                case QualityPreset.Low:
                    renderScale = 0.7f; shadowQuality = 0; textureQuality = 1; antiAliasing = 1; reflectionQuality = 1;
                    drawDistance = 0; vegetation = 0; postProcessing = true; bloom = false; motionBlur = false;
                    depthOfField = false; hdr = false; frameRate = 30; break;
                case QualityPreset.Medium:
                    renderScale = 0.85f; shadowQuality = 1; textureQuality = 0; antiAliasing = 1; reflectionQuality = 1;
                    drawDistance = 1; vegetation = 1; postProcessing = true; bloom = true; motionBlur = false;
                    depthOfField = false; hdr = true; frameRate = 45; break;
                case QualityPreset.High:
                    renderScale = 1f; shadowQuality = 2; textureQuality = 0; antiAliasing = 2; reflectionQuality = 2;
                    drawDistance = 2; vegetation = 2; postProcessing = true; bloom = true; motionBlur = true;
                    depthOfField = true; hdr = true; frameRate = 60; break;
                case QualityPreset.Ultra:
                    renderScale = 1f; shadowQuality = 3; textureQuality = 0; antiAliasing = 4; reflectionQuality = 2;
                    drawDistance = 3; vegetation = 3; postProcessing = true; bloom = true; motionBlur = true;
                    depthOfField = true; hdr = true; frameRate = 60; break;
            }
        }

        /// <summary>Picks a starting preset from what the device reports.</summary>
        public static QualityPreset DetectPreset()
        {
            if (!Application.isMobilePlatform) return QualityPreset.Ultra;
            int ram = SystemInfo.systemMemorySize;      // MB
            int cores = SystemInfo.processorCount;
            int vram = SystemInfo.graphicsMemorySize;
            int score = 0;
            if (ram >= 4000) score++;
            if (ram >= 6000) score++;
            if (ram >= 10000) score++;
            if (cores >= 8) score++;
            if (vram >= 2000) score++;
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Vulkan) score++;
            if (score <= 2) return QualityPreset.Low;
            if (score <= 3) return QualityPreset.Medium;
            if (score <= 5) return QualityPreset.High;
            return QualityPreset.Ultra;
        }

        public static readonly float[] DrawDistances = { 900f, 2000f, 4500f, 6500f };   // far peaks need long view distances
        public static readonly float[] LodBias = { 0.6f, 1f, 1.5f, 2.2f };
        public static readonly int[] FrameRates = { 30, 45, 60, 90, 120 };
    }
}
