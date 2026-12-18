using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace VelocityX
{
    public enum Sfx { Click, Back, Confirm, Purchase, Beep, Go, Whoosh, Impact, Thunk, Boom, Riser, Error, Notify }

    /// <summary>
    /// Music and 2D sound effects with separate volume channels
    /// (master, music, effects, engine, UI) controlled from Settings.
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }

        AudioSource musicA, musicB;
        bool usingA = true;
        readonly List<AudioSource> pool = new List<AudioSource>();
        readonly Dictionary<Sfx, AudioClip> clips = new Dictionary<Sfx, AudioClip>();
        readonly Dictionary<string, AudioClip> music = new Dictionary<string, AudioClip>();
        float duck = 1f, duckTarget = 1f;
        string currentTrack;

        public static float SfxVolume => SettingsManager.Current.sfxVolume;
        public static float EngineVolume => SettingsManager.Current.engineVolume;
        public static float UiVolume => SettingsManager.Current.uiVolume;
        public static float MusicVolume => SettingsManager.Current.musicVolume;

        void Awake()
        {
            Instance = this;
            musicA = MakeSource("MusicA", true);
            musicB = MakeSource("MusicB", true);
            for (int i = 0; i < 8; i++) pool.Add(MakeSource("Sfx" + i, false));

            clips[Sfx.Click] = ProceduralAudio.Tone("Click", 1400, 0.07f, 60f, 0.2f, 900);
            clips[Sfx.Back] = ProceduralAudio.Tone("Back", 700, 0.09f, 45f, 0.2f, 450);
            clips[Sfx.Confirm] = ProceduralAudio.Tone("Confirm", 880, 0.25f, 14f, 0.3f, 1320);
            clips[Sfx.Purchase] = ProceduralAudio.Tone("Purchase", 660, 0.5f, 6f, 0.4f, 1760);
            clips[Sfx.Error] = ProceduralAudio.Tone("Error", 220, 0.25f, 10f, 0.8f, 160);
            clips[Sfx.Notify] = ProceduralAudio.Tone("Notify", 1046, 0.35f, 9f, 0.1f);
            clips[Sfx.Beep] = ProceduralAudio.Tone("Beep", 660, 0.35f, 6f, 0.6f);
            clips[Sfx.Go] = ProceduralAudio.Tone("Go", 1320, 0.8f, 3f, 0.6f);
            clips[Sfx.Whoosh] = ProceduralAudio.Whoosh(0.9f);
            clips[Sfx.Impact] = ProceduralAudio.Impact();
            clips[Sfx.Thunk] = ProceduralAudio.LightThunk();
            clips[Sfx.Boom] = ProceduralAudio.Boom();
            clips[Sfx.Riser] = ProceduralAudio.Riser(3.2f);
        }

        AudioSource MakeSource(string n, bool loop)
        {
            var go = new GameObject(n);
            go.transform.SetParent(transform);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = loop;
            s.spatialBlend = 0;
            s.ignoreListenerPause = true;
            return s;
        }

        void Update()
        {
            duck = Mathf.MoveTowards(duck, duckTarget, Time.unscaledDeltaTime * 1.5f);
            float v = MusicVolume * duck;
            var active = usingA ? musicA : musicB;
            var other = usingA ? musicB : musicA;
            active.volume = Mathf.MoveTowards(active.volume, v, Time.unscaledDeltaTime * 0.8f);
            other.volume = Mathf.MoveTowards(other.volume, 0, Time.unscaledDeltaTime * 0.8f);
            if (other.volume <= 0.001f && other.isPlaying) other.Stop();
        }

        /// <summary>"menu" or "race". Generated the first time it is needed.</summary>
        public void PlayMusic(string track)
        {
            if (currentTrack == track) return;
            currentTrack = track;
            if (!music.TryGetValue(track, out var clip))
            {
                clip = track == "race"
                    ? ProceduralAudio.Synthwave("RaceMusic", 126, 50, 1f)     // D minor, driving
                    : ProceduralAudio.Synthwave("MenuMusic", 100, 57, 0.35f); // A minor, calm
                music[track] = clip;
            }
            usingA = !usingA;
            var src = usingA ? musicA : musicB;
            src.clip = clip;
            src.volume = 0;
            src.Play();
        }

        public void StopMusic() { currentTrack = null; usingA = !usingA; }

        /// <summary>Lower the music, e.g. during the race countdown.</summary>
        public void Duck(float amount) => duckTarget = amount;

        public void Play(Sfx sfx, float volume = 1f, float pitch = 1f)
        {
            if (!clips.TryGetValue(sfx, out var clip)) return;
            bool ui = sfx <= Sfx.Purchase || sfx == Sfx.Error || sfx == Sfx.Notify;
            PlayClip(clip, volume * (ui ? UiVolume : SfxVolume), pitch);
        }

        public void PlayClip(AudioClip clip, float volume, float pitch = 1f)
        {
            if (clip == null) return;
            AudioSource free = pool[0];
            foreach (var s in pool) if (!s.isPlaying) { free = s; break; }
            free.pitch = pitch;
            free.PlayOneShot(clip, volume);
        }

        public static void Ui(Sfx s = Sfx.Click) { if (Instance != null) Instance.Play(s); }
    }
}
