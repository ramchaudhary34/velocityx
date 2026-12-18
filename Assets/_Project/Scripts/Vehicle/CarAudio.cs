using System.Collections.Generic;
using UnityEngine;

namespace VelocityX
{
    /// <summary>
    /// Engine (on-throttle and off-throttle layers, pitched by RPM), tyre squeal,
    /// wind and crash sounds. Each car model gets its own synthesised engine note.
    /// </summary>
    public class CarAudio : MonoBehaviour
    {
        static readonly Dictionary<string, AudioClip[]> engineCache = new Dictionary<string, AudioClip[]>();
        static AudioClip screech, wind;

        CarController car;
        AudioSource on, off, tires, windSrc;
        float pitchBase;
        bool player;
        float revBlip;

        public void Setup(CarController c, CarRole role)
        {
            car = c;
            player = role == CarRole.Player;
            var d = c.Data;
            if (!engineCache.TryGetValue(d.id, out var clips))
            {
                int seed = d.id.GetHashCode();
                clips = new[]
                {
                    ProceduralAudio.EngineLoop(d.cylinders, d.soundRoughness, d.soundPitch, true, seed),
                    ProceduralAudio.EngineLoop(d.cylinders, d.soundRoughness, d.soundPitch, false, seed + 1),
                };
                engineCache[d.id] = clips;
            }
            screech ??= ProceduralAudio.TireScreech();
            wind ??= ProceduralAudio.Noise("Wind", 0.06f, 0.004f, 3f, 0f);

            on = Make("EngineOn", clips[0]);
            off = Make("EngineOff", clips[1]);
            tires = Make("Tires", screech);
            if (player) windSrc = Make("Wind", wind);
            pitchBase = 1f / ProceduralAudio.EngineRefRpm;
            car.Impact += OnImpact;
            car.GearChanged += () => revBlip = 0.12f;
        }

        AudioSource Make(string n, AudioClip clip)
        {
            var go = new GameObject(n);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0, 0.6f, 0);
            var s = go.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = true;
            s.playOnAwake = false;
            s.volume = 0;
            s.spatialBlend = player ? 0.35f : 1f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = 6f; s.maxDistance = 220f;
            s.dopplerLevel = player ? 0f : 0.6f;
            s.time = Random.Range(0f, clip.length * 0.9f);
            s.Play();
            return s;
        }

        void Update()
        {
            if (car == null) return;
            bool paused = Time.timeScale < 0.01f;
            float master = paused ? 0f : 1f;
            float ev = AudioManager.EngineVolume * master;
            float fx = AudioManager.SfxVolume * master;

            float rpm = car.Rpm;
            float pitch = Mathf.Clamp(rpm * pitchBase, 0.2f, 3f);
            if (revBlip > 0) { revBlip -= Time.deltaTime; }
            on.pitch = off.pitch = pitch;
            float load = Mathf.Clamp01(car.Throttle + (car.NitroActive ? 0.2f : 0));
            float level = player ? 0.85f : 0.75f;
            on.volume = Mathf.Lerp(on.volume, level * ev * Mathf.Lerp(0.15f, 1f, load) * (revBlip > 0 ? 0.55f : 1f), Time.deltaTime * 12f);
            off.volume = Mathf.Lerp(off.volume, level * ev * Mathf.Lerp(0.75f, 0.2f, load), Time.deltaTime * 12f);

            float slip = 0;
            for (int i = 0; i < 4; i++) if (car.WheelOnGround[i]) slip = Mathf.Max(slip, car.WheelSlip[i]);
            float screechVol = Mathf.Clamp01((slip - 0.35f) * 2f) * (car.OffRoad ? 0.2f : 1f) * Mathf.Clamp01(car.SpeedKmh / 25f);
            tires.volume = Mathf.Lerp(tires.volume, screechVol * 0.6f * fx, Time.deltaTime * 10f);
            tires.pitch = 0.9f + Mathf.Clamp01(car.SpeedKmh / 200f) * 0.25f;

            if (windSrc != null)
            {
                windSrc.volume = Mathf.Clamp01((car.SpeedKmh - 40f) / 260f) * 0.45f * fx;
                windSrc.pitch = 0.7f + car.SpeedKmh / 400f;
            }
        }

        void OnImpact(float rel)
        {
            float v = Mathf.Clamp01(rel / 25f);
            if (AudioManager.Instance == null) return;
            if (player) AudioManager.Instance.Play(Sfx.Impact, v, Random.Range(0.85f, 1.1f));
            else AudioSource.PlayClipAtPoint(ProceduralAudioCache.Impact, transform.position, v * AudioManager.SfxVolume);
            if (player && SettingsManager.Current.vibration && rel > 12f)
            {
#if UNITY_ANDROID || UNITY_IOS
                Handheld.Vibrate();
#endif
            }
        }
    }

    static class ProceduralAudioCache
    {
        static AudioClip impact;
        public static AudioClip Impact => impact ??= ProceduralAudio.Impact();
    }
}
