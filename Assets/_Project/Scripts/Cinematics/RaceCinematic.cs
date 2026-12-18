using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace VelocityX
{
    /// <summary>
    /// Race introduction, following docs/ENVIRONMENT.md section 7:
    ///   Camera 1  wide starting-grid overview (with the race information panel)
    ///   Camera 2  rear view of all participating cars
    ///   Camera 3  side view along the competitors
    ///   Camera 4  low-angle front view, held while 3-2-1-GO runs
    ///   Camera 5  the player's driving camera, blended in after GO
    /// Shots never cut: each one blends from the previous camera's ongoing motion.
    /// Tap or any key skips straight to the countdown shot.
    /// </summary>
    public class RaceCinematic : MonoBehaviour
    {
        struct Shot
        {
            public float duration;
            public Func<float, Vector3> pos;
            public Func<float, Vector3> look;
            public Func<float, float> fov;
            public float focus;               // depth of field distance, 0 = off
        }

        const float Blend = 1.1f;             // seconds of cross-blend between shots
        bool skip;
        Camera cam;

        public IEnumerator Play(RaceManager rm, CarCamera carCam, RaceHUD hud, Func<IEnumerator> countdown, float countdownSeconds)
        {
            cam = carCam.GetComponent<Camera>();
            carCam.overridden = true;
            var path = rm.Path;
            float hw = path.halfWidth;
            var cfg = rm.Config;
            DepthOfField dof = null;
            rm.volume.profile.TryGet(out dof);
            bool dofAllowed = SettingsManager.Current.depthOfField && dof != null;

            Vector3 P(float d) => path.PointAt(d);
            Vector3 Rt(float d) => path.RightAt(d);
            Vector3 Up = Vector3.up;
            int count = rm.racers.Count;
            // Grid runs from d = -12 (pole) back to the last slot.
            float gridFront = -rm.track.gridFrontDistance;
            float gridBack = gridFront - (count - 1) * Mathf.Max(6.2f, rm.track.gridSlotSpacing), gridMid = (gridFront + gridBack) * 0.5f;
            var data = rm.Player.car.Data;

            var shots = new[]
            {
                new Shot // Camera 1: wide overview, high and to the side, slowly craning down
                {
                    duration = 5.0f,
                    pos = t => P(gridMid + 35 - 25 * t) + Rt(gridMid) * (hw + 34 - 8 * t) + Up * Mathf.Lerp(30, 18, Ease(t)),
                    look = t => P(gridMid) + Up * 1f,
                    fov = t => Mathf.Lerp(50, 44, t),
                },
                new Shot // Camera 2: behind the whole field, low, looking down the grid
                {
                    duration = 3.6f, focus = 14f,
                    pos = t => P(gridBack - 16 + 4 * t) + Rt(gridBack) * Mathf.Lerp(-2.5f, 2.5f, t) + Up * Mathf.Lerp(1.4f, 2.2f, t),
                    look = t => P(gridFront + 10) + Up * 0.8f,
                    fov = t => Mathf.Lerp(34, 30, t),
                },
                new Shot // Camera 3: side dolly past every competitor
                {
                    duration = 4.4f, focus = 6.5f,
                    pos = t => { float d = Mathf.Lerp(gridBack - 4, gridFront + 6, Ease(t)); return P(d) + Rt(d) * (hw + 2.2f) + Up * 0.9f; },
                    look = t => { float d = Mathf.Lerp(gridBack + 2, gridFront + 10, Ease(t)); return P(d) + Up * 0.6f; },
                    fov = t => 36,
                },
                new Shot // Camera 4: low front view of the grid under the gantry (countdown shot)
                {
                    duration = 100f,
                    pos = t => P(gridFront + 16 - 3 * Mathf.Clamp01(t * 25f)) + Rt(gridFront) * 1.2f + Up * 0.45f,
                    look = t => P(gridMid) + Up * 1.1f,
                    fov = t => Mathf.Lerp(42, 36, Mathf.Clamp01(t * 25f)),
                },
            };

            hud.SetCinematic(true);
            AudioManager.Instance.Play(Sfx.Whoosh, 0.6f);
            int gridPos = rm.Config.mode == RaceMode.Circuit ? count : 1;   // the player starts from the back
            string mode = cfg.mode == RaceMode.Circuit ? "CIRCUIT RACE" : cfg.mode == RaceMode.TimeTrial ? "TIME TRIAL" : "FREE ROAM";
            hud.ShowTitleCard(rm.track.trackName + (cfg.reverse ? "  REVERSE" : ""), $"{mode}  ·  {cfg.laps} LAPS  ·  {cfg.timeOfDay}  ·  {cfg.weather}".ToUpperInvariant(), 4.6f);
            hud.ShowRaceInfo(mode, new[]
            {
                ("TRACK", rm.track.displayName.ToUpperInvariant()),
                ("PARTICIPANTS", count.ToString()),
                ("DRIVER", rm.Player.name),
                ("VEHICLE", data.displayName.ToUpperInvariant()),
                ("STARTING POSITION", $"P{gridPos} / {count}"),
            }, 8.4f);

            // Cameras 1-3
            bool first = true;
            Shot prev = default;
            for (int s = 0; s < 3 && !skip; s++)
            {
                var shot = shots[s];
                ApplyDof(dof, dofAllowed, shot.focus);
                if (s == 2) hud.ShowTitleCard(data.displayName.ToUpperInvariant(), $"{data.maker.ToUpperInvariant()}  ·  {data.carClass.ToString().ToUpperInvariant()}  ·  STARTING P{gridPos}", 4f);
                for (float e = 0; e < shot.duration; e += Time.deltaTime)
                {
                    if (SkipPressed()) { skip = true; break; }
                    float w = first ? 1f : Ease(Mathf.Clamp01(e / Blend));
                    Pose(shot, e / shot.duration, prev, first ? 0 : 1f + e / prev.duration, w);
                    yield return null;
                }
                if (!skip && s < 2) AudioManager.Instance.Play(Sfx.Whoosh, 0.3f, 1.2f);
                prev = shot; first = false;
            }
            if (skip) { hud.HideTitleCard(); hud.HideRaceInfo(); prev = default; first = true; }

            // Camera 4 while the countdown runs
            rm.SetCountdownState();
            var cd = shots[3];
            ApplyDof(dof, false, 0);
            rm.StartCoroutine(countdown());
            float cdLength = countdownSeconds + 0.35f;
            for (float e = 0; e < cdLength; e += Time.deltaTime)
            {
                float w = first ? 1f : Ease(Mathf.Clamp01(e / Blend));
                Pose(cd, e / cd.duration, prev, first ? 0 : 1f + e / prev.duration, w);
                yield return null;
            }

            // Camera 5: blend into the player's driving camera as the field launches.
            hud.SetCinematic(false);
            Vector3 fromPos = cam.transform.position; Quaternion fromRot = cam.transform.rotation; float fromFov = cam.fieldOfView;
            float blend = 1.4f;
            for (float e = 0; e < blend; e += Time.deltaTime)
            {
                float t = Ease(e / blend);
                carCam.ComputePose(out var tp, out var tr, true);
                cam.transform.position = Vector3.Lerp(fromPos, tp, t);
                cam.transform.rotation = Quaternion.Slerp(fromRot, tr, t);
                cam.fieldOfView = Mathf.Lerp(fromFov, SettingsManager.Current.fieldOfView, t);
                yield return null;
            }
            carCam.Snap();
            carCam.overridden = false;
        }

        void Pose(Shot a, float ta, Shot b, float tb, float w)
        {
            Vector3 pa = a.pos(ta);
            Quaternion ra = Quaternion.LookRotation(a.look(ta) - pa);
            float fa = a.fov(ta);
            if (w < 1f && b.pos != null)
            {
                Vector3 pb = b.pos(tb);
                Quaternion rb = Quaternion.LookRotation(b.look(tb) - pb);
                pa = Vector3.Lerp(pb, pa, w);
                ra = Quaternion.Slerp(rb, ra, w);
                fa = Mathf.Lerp(b.fov(tb), fa, w);
            }
            cam.transform.SetPositionAndRotation(pa, ra);
            cam.fieldOfView = fa;
        }

        static void ApplyDof(DepthOfField dof, bool allowed, float focus)
        {
            if (dof == null) return;
            dof.active = allowed && focus > 0;
            if (focus > 0) { dof.mode.value = DepthOfFieldMode.Bokeh; dof.focusDistance.value = focus; dof.aperture.value = 5.6f; dof.focalLength.value = 50f; }
        }

        static float Ease(float t) => t * t * (3f - 2f * t);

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
