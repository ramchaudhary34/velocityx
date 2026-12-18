using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace VelocityX
{
    /// <summary>
    /// Full settings screen with four tabs (Graphics, Audio, Controls, Gameplay).
    /// Every change applies immediately and is saved.
    /// </summary>
    public class SettingsPanel : MonoBehaviour
    {
        UIScreen screen;
        RectTransform content;
        int tab;
        readonly List<ButtonFx> tabButtons = new List<ButtonFx>();
        Action onClose;
        Selector presetSelector;
        bool rebuilding;

        static readonly string[] Tabs = { "GRAPHICS", "AUDIO", "CONTROLS", "GAMEPLAY" };
        static readonly string[] OnOff = { "OFF", "ON" };

        public static SettingsPanel Create(Transform parent, Action onClose)
        {
            var screen = UIScreen.Create(parent, "Settings");
            var p = screen.gameObject.AddComponent<SettingsPanel>();
            p.screen = screen;
            p.onClose = onClose;
            p.Build();
            return p;
        }

        public bool Visible => screen.Visible;
        public void Show(bool show)
        {
            if (show) { Rebuild(); }
            screen.Show(show);
        }

        void Build()
        {
            var dim = UIKit.Image(transform, "Dim", new Color(0, 0, 0, 0.55f));
            UIKit.Stretch(dim.rectTransform);
            dim.raycastTarget = true;

            var panel = UIKit.Image(transform, "Panel", UIKit.Panel, UIKit.Rounded);
            UIKit.Anchor(panel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1400, 940), new Vector2(0.5f, 0.5f));
            var accent = UIKit.Image(panel.transform, "AccentBar", UIKit.Accent, UIKit.RoundedSmall);
            UIKit.Anchor(accent.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(48, -44), new Vector2(8, 52), new Vector2(0, 1));

            var title = UIKit.Label(panel.transform, "SETTINGS", 52, UIKit.White, TextAnchor.MiddleLeft, UIKit.TitleFont);
            UIKit.Anchor(title.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(72, -70), new Vector2(600, 70), new Vector2(0, 0.5f));

            var close = UIKit.Button(panel.transform, "DONE", Close, UIKit.ButtonStyle.Primary, 30);
            UIKit.Anchor((RectTransform)close.transform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-48, -40), new Vector2(200, 64), new Vector2(1, 1));

            // Tabs
            for (int i = 0; i < Tabs.Length; i++)
            {
                int idx = i;
                var b = UIKit.Button(panel.transform, Tabs[i], () => SelectTab(idx), UIKit.ButtonStyle.Secondary, 28);
                UIKit.Anchor((RectTransform)b.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(48 + i * 235, -130), new Vector2(225, 64), new Vector2(0, 1));
                tabButtons.Add(b.GetComponent<ButtonFx>());
            }

            var listArea = UIKit.Rect(panel.transform, "ListArea");
            UIKit.Anchor(listArea, new Vector2(0, 0), new Vector2(1, 1), new Vector2(0, -60), new Vector2(-96, -290), new Vector2(0.5f, 0.5f));
            content = UIKit.ScrollList(listArea, out _);
        }

        void Close()
        {
            Show(false);
            onClose?.Invoke();
        }

        void SelectTab(int i)
        {
            tab = i;
            Rebuild();
        }

        void Rebuild()
        {
            rebuilding = true;
            for (int i = 0; i < tabButtons.Count; i++) tabButtons[i].SetSelected(i == tab);
            for (int i = content.childCount - 1; i >= 0; i--) Destroy(content.GetChild(i).gameObject);
            var s = SettingsManager.Current;
            switch (tab)
            {
                case 0: BuildGraphics(s); break;
                case 1: BuildAudio(s); break;
                case 2: BuildControls(s); break;
                default: BuildGameplay(s); break;
            }
            rebuilding = false;
        }

        // Changing any single graphics option turns the preset into "Custom".
        void Graphic(Action change)
        {
            change();
            if (!rebuilding)
            {
                SettingsManager.Current.preset = (int)QualityPreset.Custom;
                presetSelector?.SetIndex((int)QualityPreset.Custom);
            }
            SettingsManager.NotifyChanged();
        }

        void Changed(Action change) { change(); SettingsManager.NotifyChanged(); }

        void BuildGraphics(GameSettings s)
        {
            UIKit.SectionHeader(content, "QUALITY");
            presetSelector = UIKit.Selector(content, "Graphics preset", new[] { "LOW", "MEDIUM", "HIGH", "ULTRA", "CUSTOM" }, s.preset, i =>
            {
                if (i == (int)QualityPreset.Custom) { s.preset = i; SettingsManager.NotifyChanged(); return; }
                s.ApplyPreset((QualityPreset)i);
                SettingsManager.NotifyChanged();
                Rebuild();
            });
            var auto = UIKit.Button(content, "AUTO-DETECT FOR THIS DEVICE", () =>
            {
                s.ApplyPreset(GameSettings.DetectPreset());
                SettingsManager.NotifyChanged();
                Rebuild();
            }, UIKit.ButtonStyle.Secondary, 24);
            auto.gameObject.AddComponent<LayoutElement>().preferredHeight = 60;

            UIKit.SectionHeader(content, "RENDERING");
            UIKit.Slider(content, "Resolution", 0.5f, 1f, s.renderScale, v => $"{v * 100:0}%", v => Graphic(() => s.renderScale = v));
            UIKit.Selector(content, "Anti-aliasing", new[] { "OFF", "FXAA", "SMAA", "MSAA 2X", "MSAA 4X" }, s.antiAliasing, i => Graphic(() => s.antiAliasing = i));
            UIKit.Selector(content, "Shadows", new[] { "OFF", "LOW", "MEDIUM", "HIGH" }, s.shadowQuality, i => Graphic(() => s.shadowQuality = i));
            UIKit.Selector(content, "Texture quality", new[] { "FULL", "HALF", "QUARTER" }, s.textureQuality, i => Graphic(() => s.textureQuality = i));
            UIKit.Selector(content, "Car reflections", new[] { "OFF", "SKY", "CLEAR-COAT" }, s.reflectionQuality, i => Graphic(() => s.reflectionQuality = i));
            UIKit.Selector(content, "Draw distance", new[] { "NEAR", "MEDIUM", "FAR", "ULTRA" }, s.drawDistance, i => Graphic(() => s.drawDistance = i));
            UIKit.Selector(content, "Vegetation & particles", new[] { "LOW", "MEDIUM", "HIGH", "ULTRA" }, s.vegetation, i => Graphic(() => s.vegetation = i));
            UIKit.Selector(content, "HDR lighting", OnOff, s.hdr ? 1 : 0, i => Graphic(() => s.hdr = i == 1));

            UIKit.SectionHeader(content, "POST-PROCESSING");
            UIKit.Selector(content, "Post-processing", OnOff, s.postProcessing ? 1 : 0, i => Graphic(() => s.postProcessing = i == 1));
            UIKit.Selector(content, "Bloom & glow", OnOff, s.bloom ? 1 : 0, i => Graphic(() => s.bloom = i == 1));
            UIKit.Selector(content, "Motion blur", OnOff, s.motionBlur ? 1 : 0, i => Graphic(() => s.motionBlur = i == 1));
            UIKit.Selector(content, "Cinematic depth of field", OnOff, s.depthOfField ? 1 : 0, i => Graphic(() => s.depthOfField = i == 1));

            UIKit.SectionHeader(content, "PERFORMANCE");
            int fi = Array.IndexOf(GameSettings.FrameRates, s.frameRate);
            UIKit.Selector(content, "Frame rate limit", new[] { "30 FPS", "45 FPS", "60 FPS", "90 FPS", "120 FPS" }, fi < 0 ? 2 : fi, i => Graphic(() => s.frameRate = GameSettings.FrameRates[i]));
            UIKit.Selector(content, "Show FPS counter", OnOff, s.showFps ? 1 : 0, i => Changed(() => s.showFps = i == 1));
            UIKit.Wrapped(content, "Car reflections changes apply to cars the next time they are loaded.", 22, UIKit.Muted)
                .gameObject.AddComponent<LayoutElement>().preferredHeight = 40;
        }

        void BuildAudio(GameSettings s)
        {
            Func<float, string> pct = v => $"{v * 100:0}%";
            UIKit.SectionHeader(content, "VOLUME");
            UIKit.Slider(content, "Master", 0, 1, s.masterVolume, pct, v => Changed(() => s.masterVolume = v));
            UIKit.Slider(content, "Music", 0, 1, s.musicVolume, pct, v => Changed(() => s.musicVolume = v));
            UIKit.Slider(content, "Sound effects", 0, 1, s.sfxVolume, pct, v => Changed(() => s.sfxVolume = v));
            UIKit.Slider(content, "Engine", 0, 1, s.engineVolume, pct, v => Changed(() => s.engineVolume = v));
            UIKit.Slider(content, "Interface", 0, 1, s.uiVolume, pct, v => Changed(() => s.uiVolume = v));
        }

        void BuildControls(GameSettings s)
        {
            UIKit.SectionHeader(content, "TOUCH CONTROLS");
            UIKit.Selector(content, "Steering", new[] { "STEERING WHEEL", "BUTTONS", "TILT" }, s.controlLayout, i => Changed(() => s.controlLayout = i));
            UIKit.Slider(content, "Steering sensitivity", 0.5f, 1.5f, s.steerSensitivity, v => $"{v:0.00}", v => Changed(() => s.steerSensitivity = v));
            UIKit.Slider(content, "Tilt sensitivity", 0.5f, 2f, s.tiltSensitivity, v => $"{v:0.00}", v => Changed(() => s.tiltSensitivity = v));
            UIKit.Slider(content, "Button size", 0.8f, 1.3f, s.controlsSize, v => $"{v * 100:0}%", v => Changed(() => s.controlsSize = v));
            UIKit.Slider(content, "Button opacity", 0.25f, 1f, s.controlsOpacity, v => $"{v * 100:0}%", v => Changed(() => s.controlsOpacity = v));
            UIKit.Selector(content, "Show touch controls", new[] { "AUTO", "ALWAYS", "NEVER" }, s.touchControls, i => Changed(() => s.touchControls = i));
            UIKit.Selector(content, "Auto-accelerate", OnOff, s.autoAccelerate ? 1 : 0, i => Changed(() => s.autoAccelerate = i == 1));
            UIKit.Selector(content, "Vibration", OnOff, s.vibration ? 1 : 0, i => Changed(() => s.vibration = i == 1));

            UIKit.SectionHeader(content, "DRIVING ASSISTS");
            UIKit.Selector(content, "Steering assist", new[] { "OFF", "LOW", "HIGH" }, s.steeringAssist, i => Changed(() => s.steeringAssist = i));
            UIKit.Selector(content, "Traction control", OnOff, s.tractionControl ? 1 : 0, i => Changed(() => s.tractionControl = i == 1));
            UIKit.Selector(content, "ABS brakes", OnOff, s.abs ? 1 : 0, i => Changed(() => s.abs = i == 1));
            UIKit.Selector(content, "Drift assist", OnOff, s.driftAssist ? 1 : 0, i => Changed(() => s.driftAssist = i == 1));
            UIKit.Wrapped(content, "Keyboard: W/S or arrows to drive, A/D to steer, SPACE handbrake, SHIFT nitro, C camera, R reset, ESC pause. Gamepads work too.", 22, UIKit.Muted)
                .gameObject.AddComponent<LayoutElement>().preferredHeight = 70;
        }

        void BuildGameplay(GameSettings s)
        {
            UIKit.SectionHeader(content, "CAMERA");
            UIKit.Selector(content, "Default camera", CarCamera.ModeNames, s.defaultCamera, i => Changed(() => s.defaultCamera = i));
            UIKit.Slider(content, "Field of view", 50, 75, s.fieldOfView, v => $"{v:0}°", v => Changed(() => s.fieldOfView = v));
            UIKit.Selector(content, "Camera shake", OnOff, s.cameraShake ? 1 : 0, i => Changed(() => s.cameraShake = i == 1));
            UIKit.Selector(content, "Speed effects", OnOff, s.speedEffects ? 1 : 0, i => Changed(() => s.speedEffects = i == 1));

            UIKit.SectionHeader(content, "DISPLAY");
            UIKit.Selector(content, "Speed units", new[] { "KM/H", "MPH" }, s.useMph ? 1 : 0, i => Changed(() => s.useMph = i == 1));
            UIKit.Selector(content, "Minimap", OnOff, s.showMinimap ? 1 : 0, i => Changed(() => s.showMinimap = i == 1));
            UIKit.Selector(content, "Pre-race cinematic", OnOff, s.raceCinematic ? 1 : 0, i => Changed(() => s.raceCinematic = i == 1));
            UIKit.Selector(content, "Intro on launch", OnOff, s.playIntro ? 1 : 0, i => Changed(() => s.playIntro = i == 1));

            UIKit.SectionHeader(content, "DATA");
            var reset = UIKit.Button(content, "RESET ALL SETTINGS TO DEFAULT", () =>
            {
                var fresh = new GameSettings();
                fresh.ApplyPreset(GameSettings.DetectPreset());
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(fresh), SettingsManager.Current);
                SettingsManager.NotifyChanged();
                Rebuild();
            }, UIKit.ButtonStyle.Secondary, 24);
            reset.gameObject.AddComponent<LayoutElement>().preferredHeight = 60;
            UIKit.Wrapped(content, $"Your progress is saved on this device in:\n{SaveSystem.FolderPath}", 20, UIKit.Muted)
                .gameObject.AddComponent<LayoutElement>().preferredHeight = 70;
        }
    }
}
