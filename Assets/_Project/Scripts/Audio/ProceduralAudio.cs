using UnityEngine;

namespace VelocityX
{
    /// <summary>
    /// Generates every sound in the game from code (engines, tyres, wind, rain,
    /// UI blips and the synthwave music), so no audio files or licences are needed.
    /// Replace any clip with a recorded one later by assigning it in AudioManager.
    /// </summary>
    public static class ProceduralAudio
    {
        public const int Rate = 44100;
        const float TwoPi = Mathf.PI * 2f;

        // ------------------------------------------------------------------ engines

        /// <summary>
        /// One-second seamless engine loop recorded "at" <see cref="EngineRefRpm"/>.
        /// Play it with pitch = rpm / EngineRefRpm.
        /// </summary>
        public static AudioClip EngineLoop(int cylinders, float roughness, float tone, bool onLoad, int seed)
        {
            var rng = new System.Random(seed);
            int n = Rate;                                   // exactly 1 s, so integer Hz loop perfectly
            var data = new float[n];
            // Firing frequency at the reference rpm, rounded to a multiple of 4 Hz
            float fire = cylinders * EngineRefRpm / 120f * tone;
            int f0 = Mathf.Max(8, Mathf.RoundToInt(fire / 4f) * 4);
            int harmonics = onLoad ? 14 : 8;
            var amp = new float[harmonics + 1];
            var phase = new float[harmonics + 1];
            for (int k = 1; k <= harmonics; k++)
            {
                float tilt = onLoad ? 0.85f : 1.35f;
                amp[k] = 1f / Mathf.Pow(k, tilt) * (0.65f + (float)rng.NextDouble() * 0.7f);
                if (cylinders <= 6 && k % 2 == 0) amp[k] *= 1.3f;      // raspy flat-six / V6
                if (cylinders >= 12 && k % 3 == 0) amp[k] *= 1.4f;     // smooth V12 shriek
                phase[k] = (float)rng.NextDouble() * TwoPi;
            }
            // Sub-harmonics give the uneven "burble" of a cross-plane V8.
            float subAmp = cylinders == 8 ? 0.55f : cylinders == 6 ? 0.3f : 0.18f;
            subAmp *= 0.6f + roughness;
            // Combustion noise, filtered circularly so the loop has no seam.
            var noise = new float[n];
            for (int i = 0; i < n; i++) noise[i] = (float)rng.NextDouble() * 2f - 1f;
            CircularLowpass(noise, onLoad ? 0.35f : 0.15f);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float s = 0;
                for (int k = 1; k <= harmonics; k++) s += amp[k] * Mathf.Sin(TwoPi * k * f0 * t + phase[k]);
                s += subAmp * Mathf.Sin(TwoPi * (f0 / 2) * t) * 0.6f;
                s += subAmp * Mathf.Sin(TwoPi * (f0 / 4) * t + 1.3f) * 0.4f;
                float pulse = 0.5f + 0.5f * Mathf.Sin(TwoPi * f0 * t);
                s += noise[i] * pulse * (0.4f + roughness * 1.1f);
                float drive = onLoad ? 1.8f + roughness : 1.1f;
                data[i] = Tanh(s * drive * 0.45f);
            }
            CircularLowpass(data, onLoad ? 0.55f : 0.25f);
            Normalize(data, onLoad ? 0.8f : 0.55f);
            var clip = AudioClip.Create(onLoad ? "EngineOn" : "EngineOff", n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public const float EngineRefRpm = 4000f;

        // ------------------------------------------------------------------ loops

        public static AudioClip TireScreech()
        {
            int n = Rate * 2;
            var d = new float[n];
            var rng = new System.Random(7);
            float b1 = 0, b2 = 0, lfo = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float noise = (float)rng.NextDouble() * 2 - 1;
                b1 += (noise - b1) * 0.25f;
                b2 += (b1 - b2) * 0.25f;
                float band = b1 - b2;
                lfo = 0.5f + 0.5f * Mathf.Sin(TwoPi * 6f * t) * Mathf.Sin(TwoPi * 1.5f * t);
                float tone = Mathf.Sin(TwoPi * 1150f * t + 2f * Mathf.Sin(TwoPi * 13f * t)) * 0.35f
                           + Mathf.Sin(TwoPi * 1750f * t) * 0.15f;
                d[i] = (band * 2.2f + tone) * (0.6f + 0.4f * lfo);
            }
            Normalize(d, 0.6f);
            return Make("Screech", SmoothLoop(d, 2000));
        }

        public static AudioClip Noise(string name, float lowpass, float highpass, float seconds, float crackle)
        {
            int n = (int)(Rate * seconds);
            var d = new float[n];
            var rng = new System.Random(name.GetHashCode());
            float lp = 0, hp = 0;
            for (int i = 0; i < n; i++)
            {
                float x = (float)rng.NextDouble() * 2 - 1;
                lp += (x - lp) * lowpass;
                hp += (lp - hp) * highpass;
                float s = lp - hp;
                if (crackle > 0 && rng.NextDouble() < crackle) s += ((float)rng.NextDouble() - 0.5f) * 1.5f;
                d[i] = s;
            }
            Normalize(d, 0.6f);
            return Make(name, SmoothLoop(d, 4000));
        }

        // ------------------------------------------------------------------ one-shots

        public static AudioClip Tone(string name, float freq, float seconds, float decay, float square = 0f, float slideTo = -1f)
        {
            int n = (int)(Rate * seconds);
            var d = new float[n];
            float ph = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float f = slideTo > 0 ? Mathf.Lerp(freq, slideTo, t / seconds) : freq;
                ph += f / Rate;
                float sine = Mathf.Sin(TwoPi * ph);
                float sq = Mathf.Sign(sine);
                float env = Mathf.Exp(-t * decay) * Mathf.Clamp01(t * 400f);
                d[i] = Mathf.Lerp(sine, sq * 0.5f, square) * env;
            }
            Normalize(d, 0.7f);
            return Make(name, d);
        }

        public static AudioClip Whoosh(float seconds)
        {
            int n = (int)(Rate * seconds);
            var d = new float[n];
            var rng = new System.Random(3);
            float lp = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float x = (float)rng.NextDouble() * 2 - 1;
                float cutoff = Mathf.Lerp(0.02f, 0.35f, Mathf.Sin(t * Mathf.PI));
                lp += (x - lp) * cutoff;
                d[i] = lp * Mathf.Sin(t * Mathf.PI) * Mathf.Sin(t * Mathf.PI);
            }
            Normalize(d, 0.7f);
            return Make("Whoosh", d);
        }

        public static AudioClip Impact()
        {
            int n = (int)(Rate * 0.5f);
            var d = new float[n];
            var rng = new System.Random(11);
            float lp = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float x = (float)rng.NextDouble() * 2 - 1;
                lp += (x - lp) * 0.12f;
                d[i] = (lp * 1.5f + Mathf.Sin(TwoPi * (70f + 60f * Mathf.Exp(-t * 20)) * t)) * Mathf.Exp(-t * 9f);
            }
            Normalize(d, 0.8f);
            return Make("Impact", d);
        }

        /// <summary>A heavy studio light switching on (used in the intro).</summary>
        public static AudioClip LightThunk()
        {
            int n = (int)(Rate * 1.2f);
            var d = new float[n];
            var rng = new System.Random(5);
            float lp = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float x = (float)rng.NextDouble() * 2 - 1;
                lp += (x - lp) * 0.05f;
                float body = Mathf.Sin(TwoPi * 48f * t) * Mathf.Exp(-t * 5f);
                float click = x * Mathf.Exp(-t * 90f) * 0.6f;
                float hum = Mathf.Sin(TwoPi * 100f * t) * 0.08f * Mathf.Exp(-t * 2f);
                d[i] = body + click + lp * Mathf.Exp(-t * 4f) * 2f + hum;
            }
            Normalize(d, 0.85f);
            return Make("Thunk", d);
        }

        /// <summary>Deep cinematic hit used for logo reveals.</summary>
        public static AudioClip Boom()
        {
            int n = (int)(Rate * 3.5f);
            var d = new float[n];
            var rng = new System.Random(9);
            float lp = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float x = (float)rng.NextDouble() * 2 - 1;
                lp += (x - lp) * 0.03f;
                float sub = Mathf.Sin(TwoPi * (38f + 40f * Mathf.Exp(-t * 6f)) * t);
                d[i] = (sub * 1.2f + lp * 3f) * Mathf.Exp(-t * 1.4f) * Mathf.Clamp01(t * 200f);
            }
            Normalize(d, 0.9f);
            return Make("Boom", d);
        }

        /// <summary>Rising noise swell (riser) for the intro.</summary>
        public static AudioClip Riser(float seconds)
        {
            int n = (int)(Rate * seconds);
            var d = new float[n];
            var rng = new System.Random(21);
            float lp = 0, ph = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float x = (float)rng.NextDouble() * 2 - 1;
                lp += (x - lp) * Mathf.Lerp(0.01f, 0.4f, t * t);
                ph += Mathf.Lerp(80f, 640f, t * t) / Rate;
                d[i] = (lp * 0.8f + Mathf.Sin(TwoPi * ph) * 0.25f) * t * t;
            }
            Normalize(d, 0.6f);
            return Make("Riser", d);
        }

        // ------------------------------------------------------------------ music

        /// <summary>
        /// A seamless 8-bar synthwave loop (stereo). <paramref name="drive"/> 0 = calm menu, 1 = race.
        /// </summary>
        public static AudioClip Synthwave(string name, float bpm, int keyRoot, float drive)
        {
            float beat = 60f / bpm;
            int bars = 8;
            int n = (int)(Rate * beat * 4 * bars);
            var L = new float[n];
            var R = new float[n];
            var arp = new float[n];
            int[][] chords = { new[] { 0, 3, 7 }, new[] { -4, 0, 3 }, new[] { 3, 7, 10 }, new[] { -2, 2, 5 } }; // i - VI - III - VII
            int[] chordRoot = { 0, -4, 3, -2 };
            var rng = new System.Random(keyRoot * 31 + (int)bpm);
            float bassLp = 0, padLpL = 0, padLpR = 0, hatHp = 0, snLp = 0;
            float[] padPh = new float[6];
            float bassPh = 0, arpPh = 0;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float beatPos = t / beat;
                int beatIdx = (int)beatPos;
                float inBeat = (beatPos - beatIdx) * beat;          // seconds since the beat
                int bar = beatIdx / 4;
                int chord = (bar / 2) % 4;
                float sixteenth = beat / 4f;
                int stepIdx = (int)(t / sixteenth);
                float inStep = t - stepIdx * sixteenth;
                float eighth = beat / 2f;
                int eighthIdx = (int)(t / eighth);
                float inEighth = t - eighthIdx * eighth;

                float pump = 1f - 0.55f * Mathf.Exp(-inBeat * 9f) * (0.4f + drive * 0.6f);

                // Bass: driving eighths with octave jumps
                int[] pattern = { 0, 0, 12, 0, 0, 12, 0, 7 };
                float bassFreq = Midi(keyRoot - 12 + chordRoot[chord] + pattern[eighthIdx % 8]);
                bassPh += bassFreq / Rate; bassPh -= Mathf.Floor(bassPh);
                float saw = bassPh * 2f - 1f;
                float bassCut = 0.02f + 0.18f * Mathf.Exp(-inEighth * 18f);
                bassLp += (saw - bassLp) * bassCut;
                float bass = bassLp * Mathf.Exp(-inEighth * 3f) * 0.9f * pump;

                // Pad: detuned saws on the chord
                float pl = 0, pr = 0;
                for (int v = 0; v < 3; v++)
                {
                    float f = Midi(keyRoot + 12 + chords[chord][v]);
                    padPh[v] += f * 1.003f / Rate; padPh[v] -= Mathf.Floor(padPh[v]);
                    padPh[v + 3] += f * 0.997f / Rate; padPh[v + 3] -= Mathf.Floor(padPh[v + 3]);
                    pl += padPh[v] * 2 - 1; pr += padPh[v + 3] * 2 - 1;
                }
                float padCut = 0.03f + 0.02f * Mathf.Sin(TwoPi * t / (beat * 16));
                padLpL += (pl - padLpL) * padCut; padLpR += (pr - padLpR) * padCut;
                float chordT = t % (beat * 8);
                float padEnv = Mathf.Clamp01(chordT / 0.4f) * Mathf.Clamp01((beat * 8 - chordT) / 0.15f + 0.6f);
                float padL = padLpL * 0.22f * padEnv * pump, padR = padLpR * 0.22f * padEnv * pump;

                // Arp: sixteenth plucks
                int[] arpOrder = { 0, 1, 2, 1, 0, 2, 1, 2 };
                float af = Midi(keyRoot + 24 + chords[chord][arpOrder[stepIdx % 8]]);
                arpPh += af / Rate; arpPh -= Mathf.Floor(arpPh);
                float sq = arpPh < 0.5f ? 1f : -1f;
                float arpV = sq * Mathf.Exp(-inStep * 22f) * 0.12f * (0.5f + drive * 0.5f);
                arp[i] = arpV;

                // Drums
                float kick = Mathf.Sin(TwoPi * (45f + 110f * Mathf.Exp(-inBeat * 32f)) * inBeat) * Mathf.Exp(-inBeat * 7f);
                kick *= 0.9f * (0.55f + drive * 0.45f);
                float noise = (float)rng.NextDouble() * 2 - 1;
                hatHp += (noise - hatHp) * 0.5f;
                float hatSig = noise - hatHp;
                bool offbeat = eighthIdx % 2 == 1;
                float hat = offbeat ? hatSig * Mathf.Exp(-inEighth * 55f) * 0.25f : hatSig * Mathf.Exp(-inEighth * 90f) * 0.08f * drive;
                float snare = 0;
                if (beatIdx % 4 == 1 || beatIdx % 4 == 3)
                {
                    snLp += (noise - snLp) * 0.4f;
                    snare = (snLp * 0.8f + Mathf.Sin(TwoPi * 185f * inBeat) * 0.4f) * Mathf.Exp(-inBeat * 16f) * 0.45f * drive;
                }

                float mono = bass + kick + snare;
                L[i] = mono + padL + hat * 0.8f;
                R[i] = mono + padR + hat;
            }
            // Ping-pong echo on the arp, circular so the loop stays seamless.
            int delay = (int)(Rate * beat * 0.75f);
            for (int i = 0; i < n; i++)
            {
                float dry = arp[i];
                float e1 = arp[(i - delay + n) % n] * 0.45f;
                float e2 = arp[(i - delay * 2 + n * 2) % n] * 0.25f;
                L[i] += dry + e1;
                R[i] += dry * 0.7f + e2 + e1 * 0.3f;
            }
            var inter = new float[n * 2];
            for (int i = 0; i < n; i++) { inter[i * 2] = Tanh(L[i] * 0.9f); inter[i * 2 + 1] = Tanh(R[i] * 0.9f); }
            Normalize(inter, 0.75f);
            var clip = AudioClip.Create(name, n, 2, Rate, false);
            clip.SetData(inter, 0);
            return clip;
        }

        // ------------------------------------------------------------------ helpers

        static float Midi(int note) => 440f * Mathf.Pow(2f, (note - 69) / 12f);

        static float Tanh(float x)
        {
            float e = Mathf.Exp(2f * Mathf.Clamp(x, -10f, 10f));
            return (e - 1f) / (e + 1f);
        }

        static void Normalize(float[] d, float peak)
        {
            float max = 1e-5f;
            foreach (var v in d) max = Mathf.Max(max, Mathf.Abs(v));
            float g = peak / max;
            for (int i = 0; i < d.Length; i++) d[i] *= g;
        }

        /// <summary>Crossfades the tail into the head and drops the tail, so the loop has no click.</summary>
        static float[] SmoothLoop(float[] d, int fade)
        {
            int n = d.Length - fade;
            var r = new float[n];
            for (int i = 0; i < n; i++) r[i] = d[i];
            for (int i = 0; i < fade; i++)
            {
                float w = i / (float)fade;
                r[i] = d[i] * w + d[n + i] * (1 - w);
            }
            return r;
        }

        /// <summary>One-pole low-pass run twice around the buffer so start and end match.</summary>
        static void CircularLowpass(float[] x, float a)
        {
            int n = x.Length;
            var src = (float[])x.Clone();
            float y = 0;
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < n; i++)
                {
                    y += (src[i] - y) * a;
                    if (pass == 1) x[i] = y;
                }
        }

        static AudioClip Make(string name, float[] d)
        {
            var c = AudioClip.Create(name, d.Length, 1, Rate, false);
            c.SetData(d, 0);
            return c;
        }
    }
}
