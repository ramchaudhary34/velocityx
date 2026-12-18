using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace VelocityX
{
    /// <summary>
    /// The game's opening film, rendered live in the showroom: headlights flicker on
    /// in the dark, studio lights power up one by one, macro shots of the wheel and
    /// paint, an engine rev, then the VELOCITY X logo reveal. Tap to skip.
    /// </summary>
    public class IntroCinematic : MonoBehaviour
    {
        Showroom room;
        Canvas canvas;
        Image letterTop, letterBottom, flash, streak;
        Text caption, logo, logoSub;
        RectTransform logoGroup;
        CanvasGroup logoAlpha, captionAlpha;
        bool skipped;
        AudioSource engine;
        DepthOfField dof;
        Bloom bloom;
        float bloomBase;

        public bool Done { get; private set; }

        public static IntroCinematic Create(Showroom room)
        {
            var go = new GameObject("IntroCinematic");
            var ic = go.AddComponent<IntroCinematic>();
            ic.room = room;
            ic.BuildUI();
            return ic;
        }

        void BuildUI()
        {
            canvas = UIKit.CreateCanvas("IntroCanvas", 50, transform);
            letterTop = UIKit.Image(canvas.transform, "Top", Color.black);
            UIKit.Anchor(letterTop.rectTransform, new Vector2(0, 1), new Vector2(1, 1), Vector2.zero, new Vector2(0, 140), new Vector2(0.5f, 1));
            letterBottom = UIKit.Image(canvas.transform, "Bottom", Color.black);
            UIKit.Anchor(letterBottom.rectTransform, new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, 140), new Vector2(0.5f, 0));

            caption = UIKit.Label(canvas.transform, "", 40, UIKit.White, TextAnchor.MiddleLeft, UIKit.BoldFont);
            UIKit.Anchor(caption.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(120, 200), new Vector2(1200, 60), new Vector2(0, 0.5f));
            captionAlpha = caption.gameObject.AddComponent<CanvasGroup>();
            captionAlpha.alpha = 0;

            logoGroup = UIKit.Rect(canvas.transform, "Logo");
            UIKit.Place(logoGroup, new Vector2(0.5f, 0.56f), new Vector2(1600, 400));
            logoAlpha = logoGroup.gameObject.AddComponent<CanvasGroup>();
            logoAlpha.alpha = 0;
            var glow = UIKit.Image(logoGroup, "Glow", new Color(1f, 0.3f, 0.12f, 0.35f), UIKit.Glow);
            UIKit.Place(glow.rectTransform, new Vector2(0.5f, 0.55f), new Vector2(1500, 420));
            logo = UIKit.Label(logoGroup, "VELOCITY X", 170, UIKit.White, TextAnchor.MiddleCenter, UIKit.TitleFont);
            UIKit.Place(logo.rectTransform, new Vector2(0.5f, 0.6f), new Vector2(1600, 220));
            UIKit.AddShadow(logo, 0.5f, 5);
            var line = UIKit.Image(logoGroup, "Line", UIKit.Accent, UIKit.SoftEdge);
            UIKit.Place(line.rectTransform, new Vector2(0.5f, 0.32f), new Vector2(1100, 4));
            logoSub = UIKit.Label(logoGroup, "U L T I M A T E   S U P E R C A R   ·   O P E N   W O R L D", 34, UIKit.Accent2, TextAnchor.MiddleCenter, UIKit.BoldFont);
            UIKit.Place(logoSub.rectTransform, new Vector2(0.5f, 0.2f), new Vector2(1600, 50));

            streak = UIKit.Image(canvas.transform, "Streak", new Color(1f, 0.85f, 0.7f, 0f), UIKit.SoftEdge);
            UIKit.Place(streak.rectTransform, new Vector2(0.5f, 0.6f), new Vector2(2600, 6));

            flash = UIKit.Image(canvas.transform, "Flash", new Color(0, 0, 0, 1));
            UIKit.Stretch(flash.rectTransform);

            var skip = UIKit.Label(canvas.transform, "TAP TO SKIP", 24, new Color(1, 1, 1, 0.45f), TextAnchor.MiddleRight, UIKit.BoldFont);
            UIKit.Anchor(skip.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-60, 50), new Vector2(400, 40), new Vector2(1, 0));
        }

        public IEnumerator Play()
        {
            room.cameraControlled = false;
            room.autoRotate = false;
            room.turntable.localRotation = Quaternion.Euler(0, 20, 0);
            room.SetAllStrips(0);
            room.SetStudioLights(0);
            room.SetHeadlights(0);
            room.SetTaillights(0);
            var cam = room.cam;
            if (room.volume != null)
            {
                room.volume.profile.TryGet(out dof);
                room.volume.profile.TryGet(out bloom);
                if (bloom != null) bloomBase = bloom.intensity.value;
            }
            var am = AudioManager.Instance;
            am.StopMusic();
            yield return null;
            room.RefreshReflections();

            var car = room.Car.transform;
            var shape = room.Rig.shape;
            var d = room.Rig.data;
            float L = d.length, W = d.width;
            Vector3 C(float x, float y, float z) => car.TransformPoint(new Vector3(x, y, z));

            // ---------- Shot 1: darkness, headlights flicker on (0 - 3.6 s)
            StartCoroutine(Fade(flash, 1, 0, 1.2f));
            SetDof(true, 1.3f, 2.0f);
            float headY = shape.Top(0.97f) - 0.02f, headZ = L * 0.5f - 0.15f, headX = W * 0.32f;
            yield return Shot(3.6f, t =>
            {
                Vector3 pos = C(Mathf.Lerp(headX + 1.3f, headX + 0.5f, t), headY + 0.05f, headZ + Mathf.Lerp(1.4f, 1.0f, t));
                Look(cam, pos, C(headX, headY, headZ - 0.05f), 30);
                if (t > 0.3f && t < 0.33f) room.SetHeadlights(1f);
                else if (t > 0.33f && t < 0.37f) room.SetHeadlights(0.1f);
                else if (t > 0.37f && t < 0.42f) room.SetHeadlights(1f);
                else if (t > 0.42f && t < 0.45f) room.SetHeadlights(0.2f);
                else if (t >= 0.45f) room.SetHeadlights(1f);
                room.SetTaillights(t > 0.45f ? 1f : 0f);
            }, () => { am.Play(Sfx.Thunk, 0.9f); }, 0.3f, "BUILT FOR SPEED");
            if (skipped) { Finish(); yield break; }

            // ---------- Shot 2: wheel macro with a light sweeping across (3.6 - 7.0 s)
            StartCoroutine(StripsOn(0, 2, 0.6f));
            SetDof(true, 1.1f, 1.8f);
            float wz = shape.frontAxleZ, wx = shape.trackHalf + 0.25f;
            yield return Shot(3.4f, t =>
            {
                Vector3 pos = C(wx + Mathf.Lerp(1.6f, 1.05f, t), Mathf.Lerp(0.35f, 0.42f, t), wz + Mathf.Lerp(-0.9f, 0.5f, t));
                Look(cam, pos, C(wx - 0.2f, d.wheelRadius, wz), 32);
                if (room.sweepLight != null) room.sweepLight.position = C(wx + 2.2f, 1.6f, Mathf.Lerp(L, -L, t));
                room.Rig.wheelSpins[1].localRotation = Quaternion.Euler(t * 160f, 0, 0);
            }, null, 0, "");
            if (skipped) { Finish(); yield break; }

            // ---------- Shot 3: side profile dolly, studio comes alive (7.0 - 10.6 s)
            StartCoroutine(StripsOn(2, room.lightStrips.Length, 0.35f));
            StartCoroutine(RampStudio(0.75f, 2.4f));
            am.PlayMusic("menu");
            SetDof(true, 4.8f, 2.8f);
            yield return Shot(3.6f, t =>
            {
                Vector3 pos = C(W * 0.5f + 3.6f, 0.55f, Mathf.Lerp(L * 0.7f, -L * 0.7f, t));
                Look(cam, pos, pos + car.TransformDirection(new Vector3(-1f, 0.02f, -0.15f)), 36);
            }, null, 0, "DESIGNED TO THRILL");
            if (skipped) { Finish(); yield break; }

            // ---------- Shot 4: rear three-quarter, engine rev (10.6 - 13.4 s)
            SetDof(true, 3.6f, 2.4f);
            PlayRev(d);
            yield return Shot(2.8f, t =>
            {
                Vector3 pos = C(-W * 0.5f - 1.6f, 0.38f, -L * 0.5f - Mathf.Lerp(1.6f, 2.4f, t));
                Look(cam, pos, C(0, 0.6f, -L * 0.25f), 34);
                room.SetTaillights(1f + Mathf.Clamp01(Mathf.Sin(t * Mathf.PI * 3f)) * 1f);
            }, null, 0, "ENGINEERED FOR THE OPEN ROAD");
            if (skipped) { Finish(); yield break; }

            // ---------- Shot 5: hero crane-up and logo reveal (13.4 - 19 s)
            SetDof(false, 0, 0);
            room.autoRotate = true;
            room.spinSpeed = 4f;
            am.Play(Sfx.Riser, 0.7f);
            bool revealed = false;
            yield return Shot(5.6f, t =>
            {
                float a = Mathf.Lerp(210f, 150f, t) * Mathf.Deg2Rad;
                Vector3 pos = room.turntable.position + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * Mathf.Lerp(5.5f, 9.2f, Ease(t)) + Vector3.up * Mathf.Lerp(0.5f, 2.3f, Ease(t));
                Look(cam, pos, room.turntable.position + Vector3.up * Mathf.Lerp(0.5f, 0.2f, t), 40);
                if (!revealed && t > 0.35f)
                {
                    revealed = true;
                    am.Play(Sfx.Boom, 1f);
                    StartCoroutine(RevealLogo());
                }
            }, null, 0, null);
            Finish();
        }

        IEnumerator Shot(float duration, System.Action<float> update, System.Action onCue, float cueAt, string text)
        {
            if (!string.IsNullOrEmpty(text)) StartCoroutine(Caption(text, duration));
            bool cued = false;
            for (float e = 0; e < duration; e += Time.deltaTime)
            {
                if (SkipPressed()) { skipped = true; yield break; }
                float t = e / duration;
                if (!cued && onCue != null && t >= cueAt) { cued = true; onCue(); }
                update(t);
                yield return null;
            }
            update(1f);
        }

        static void Look(Camera cam, Vector3 pos, Vector3 target, float fov)
        {
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.LookRotation(target - pos);
            cam.fieldOfView = fov;
        }

        void SetDof(bool on, float focus, float aperture)
        {
            if (dof == null) return;
            dof.active = on && SettingsManager.Current.depthOfField;
            dof.mode.value = DepthOfFieldMode.Bokeh;
            dof.focusDistance.value = focus;
            // Gentle background softening only: the car itself must stay crisp.
            dof.aperture.value = Mathf.Max(aperture * 3f, 5.6f);
            dof.focalLength.value = 42f;
        }

        IEnumerator StripsOn(int from, int to, float interval)
        {
            for (int i = from; i < to; i++)
            {
                if (skipped) yield break;
                room.SetStrip(i, 1f);
                AudioManager.Instance.Play(Sfx.Thunk, 0.6f, Random.Range(0.9f, 1.15f));
                yield return new WaitForSeconds(interval);
            }
        }

        IEnumerator RampStudio(float delay, float duration)
        {
            yield return new WaitForSeconds(delay);
            for (float e = 0; e < duration; e += Time.deltaTime)
            {
                if (skipped) yield break;
                room.SetStudioLights(e / duration);
                yield return null;
            }
            room.SetStudioLights(1);
            room.RefreshReflections();
        }

        IEnumerator Caption(string text, float duration)
        {
            caption.text = text;
            for (float e = 0; e < duration; e += Time.deltaTime)
            {
                captionAlpha.alpha = Mathf.Clamp01((e - 0.4f) / 0.5f) * Mathf.Clamp01((duration - e) / 0.5f);
                caption.rectTransform.anchoredPosition = new Vector2(120 + e * 12f, 200);
                yield return null;
            }
            captionAlpha.alpha = 0;
        }

        IEnumerator RevealLogo()
        {
            // White flash, logo punches in, a light streak sweeps across it
            StartCoroutine(Fade(flash, 0.0f, 0f, 0.01f));
            flash.color = new Color(1, 1, 1, 0.65f);
            StartCoroutine(Fade(flash, 0.65f, 0, 0.6f, true));
            if (bloom != null) bloom.intensity.value = bloomBase * 3f;
            for (float e = 0; e < 1.2f; e += Time.deltaTime)
            {
                float t = Mathf.Clamp01(e / 0.7f);
                logoAlpha.alpha = t;
                logoGroup.localScale = Vector3.one * Mathf.Lerp(1.25f, 1f, Ease(t));
                streak.color = new Color(1f, 0.85f, 0.7f, Mathf.Sin(Mathf.Clamp01(e / 1.2f) * Mathf.PI) * 0.9f);
                streak.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-900, 900, e / 1.2f), 0);
                if (bloom != null) bloom.intensity.value = Mathf.Lerp(bloomBase * 3f, bloomBase, e / 1.2f);
                yield return null;
            }
            if (bloom != null) bloom.intensity.value = bloomBase;
            streak.color = new Color(1, 1, 1, 0);
        }

        IEnumerator Fade(Image img, float from, float to, float duration, bool white = false)
        {
            Color c = white ? Color.white : Color.black;
            for (float e = 0; e < duration; e += Time.deltaTime)
            {
                c.a = Mathf.Lerp(from, to, e / duration);
                img.color = c;
                yield return null;
            }
            c.a = to;
            img.color = c;
        }

        void PlayRev(VehicleData d)
        {
            var clip = ProceduralAudio.EngineLoop(d.cylinders, d.soundRoughness, d.soundPitch, true, d.id.GetHashCode());
            engine = gameObject.AddComponent<AudioSource>();
            engine.clip = clip; engine.loop = true; engine.volume = 0;
            engine.Play();
            StartCoroutine(RevRoutine());
        }

        IEnumerator RevRoutine()
        {
            float[] keys = { 0.25f, 0.25f, 1.9f, 0.6f, 2.4f, 0.4f, 0.25f };
            float[] times = { 0f, 0.3f, 0.75f, 1.1f, 1.6f, 2.3f, 3.2f };
            for (float e = 0; e < 3.2f; e += Time.deltaTime)
            {
                if (skipped) break;
                int k = 0;
                while (k < times.Length - 2 && e > times[k + 1]) k++;
                float t = Mathf.InverseLerp(times[k], times[k + 1], e);
                engine.pitch = Mathf.Lerp(keys[k], keys[k + 1], t);
                engine.volume = Mathf.Clamp01(e * 3f) * Mathf.Clamp01((3.2f - e) * 2f) * 0.8f * AudioManager.EngineVolume;
                yield return null;
            }
            engine.Stop();
        }

        void Finish()
        {
            StopAllCoroutines();
            if (engine != null) engine.Stop();
            room.SetAllStrips(1);
            room.SetStudioLights(1);
            room.SetHeadlights(1);
            room.SetTaillights(1);
            room.autoRotate = true;
            room.spinSpeed = 6f;
            room.cameraControlled = true;
            room.RefreshReflections();
            if (dof != null) dof.active = false;
            if (bloom != null) bloom.intensity.value = bloomBase;
            AudioManager.Instance.PlayMusic("menu");
            Done = true;
            StartCoroutine(Outro());
        }

        IEnumerator Outro()
        {
            // Keep the logo up for the title screen; the menu fades it away.
            if (skipped)
            {
                flash.color = new Color(0, 0, 0, 0);
                logoAlpha.alpha = 1; logoGroup.localScale = Vector3.one;
            }
            captionAlpha.alpha = 0;
            for (float e = 0; e < 1f; e += Time.deltaTime)
            {
                float h = Mathf.Lerp(140, 0, e);
                letterTop.rectTransform.sizeDelta = new Vector2(0, h);
                letterBottom.rectTransform.sizeDelta = new Vector2(0, h);
                yield return null;
            }
            letterTop.enabled = letterBottom.enabled = false;
            foreach (var t in canvas.GetComponentsInChildren<Text>()) if (t.text == "TAP TO SKIP") t.enabled = false;
        }

        public IEnumerator HideLogo()
        {
            if (logoAlpha == null || logoGroup == null) { if (this != null) Destroy(gameObject); yield break; }
            for (float e = 0; e < 0.5f; e += Time.deltaTime)
            {
                logoAlpha.alpha = 1 - e / 0.5f;
                logoGroup.localScale = Vector3.one * (1f + e * 0.2f);
                yield return null;
            }
            Destroy(gameObject);
        }

        static float Ease(float t) => t * t * (3 - 2 * t);

        static bool SkipPressed()
        {
            if (Keyboard.current != null && (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.escapeKey.wasPressedThisFrame)) return true;
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) return true;
            if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame) return true;
            if (Gamepad.current != null && Gamepad.current.buttonSouth.wasPressedThisFrame) return true;
            return false;
        }
    }
}
