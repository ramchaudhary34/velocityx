using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace VelocityX
{
    public enum CameraMode { Chase, Close, Cockpit, Bumper, Cinematic }

    /// <summary>
    /// Driving camera with five views. Smooth follow with speed-based field of view,
    /// light camera shake at high speed and wall avoidance.
    /// While <see cref="overridden"/> is true a cinematic controls the camera instead.
    /// </summary>
    public class CarCamera : MonoBehaviour
    {
        public CarController target;
        public TrackPath path;
        public CameraMode mode;
        public bool overridden;
        public Volume volume;

        Camera cam;
        float yaw, yawVel, heightVel, fov;
        Vector3 cinematicSpot;
        float cinematicTimer;
        ChromaticAberration chroma;
        LensDistortion lens;
        MotionBlur motion;

        public static readonly string[] ModeNames = { "CHASE", "CLOSE CHASE", "COCKPIT", "BUMPER", "TV CINEMATIC" };

        void Awake()
        {
            cam = GetComponent<Camera>();
            fov = 60;
        }

        void Start()
        {
            if (volume != null)
            {
                volume.profile.TryGet(out chroma);
                volume.profile.TryGet(out lens);
                volume.profile.TryGet(out motion);
            }
        }

        public void SetMode(CameraMode m)
        {
            mode = m;
            cinematicTimer = 0;
            if (target != null) yaw = target.transform.eulerAngles.y;
            cam.nearClipPlane = m == CameraMode.Cockpit || m == CameraMode.Bumper ? 0.05f : 0.2f;
        }

        public void NextMode() => SetMode((CameraMode)(((int)mode + 1) % 5));

        /// <summary>Jumps straight to the follow position (no smoothing).</summary>
        public void Snap()
        {
            if (target == null) return;
            yaw = target.transform.eulerAngles.y;
            ComputePose(out var pos, out var rot, true);
            transform.SetPositionAndRotation(pos, rot);
        }

        /// <summary>The pose the chase camera wants right now (used to blend out of cinematics).</summary>
        public void ComputePose(out Vector3 pos, out Quaternion rot, bool instant = false)
        {
            var t = target.transform;
            var rb = target.Body;
            float speed = rb != null ? rb.linearVelocity.magnitude : 0f;
            float dt = instant ? 1f : Time.deltaTime;

            switch (mode)
            {
                case CameraMode.Cockpit:
                    pos = target.Rig.cockpitPoint.position;
                    rot = Quaternion.Slerp(transform.rotation, t.rotation, instant ? 1f : dt * 12f);
                    return;
                case CameraMode.Bumper:
                    pos = target.Rig.bumperPoint.position;
                    rot = t.rotation;
                    return;
                case CameraMode.Cinematic:
                    pos = cinematicSpot;
                    rot = Quaternion.LookRotation(t.position + Vector3.up * 0.8f - pos);
                    return;
            }

            bool close = mode == CameraMode.Close;
            float dist = close ? 4.6f : 6.4f;
            float height = close ? 1.45f : 2.0f;
            dist += Mathf.Clamp01(speed / 80f) * 1.2f;

            // Follow the car's heading, blending toward its velocity in slides.
            float targetYaw = t.eulerAngles.y;
            if (speed > 5f && target.ForwardSpeed > 0)
            {
                Vector3 v = rb.linearVelocity; v.y = 0;
                float velYaw = Quaternion.LookRotation(v).eulerAngles.y;
                targetYaw = Mathf.LerpAngle(targetYaw, velYaw, 0.45f);
            }
            if (target.ForwardSpeed < -2f) targetYaw = t.eulerAngles.y;
            yaw = instant ? targetYaw : Mathf.SmoothDampAngle(yaw, targetYaw, ref yawVel, 0.16f);

            Quaternion yawRot = Quaternion.Euler(0, yaw, 0);
            Vector3 focus = t.position + Vector3.up * (close ? 1.0f : 1.2f);
            pos = focus - yawRot * Vector3.forward * dist + Vector3.up * (height - 1.0f);
            if (!instant) pos.y = Mathf.SmoothDamp(transform.position.y, pos.y, ref heightVel, 0.12f);

            // Keep the camera out of walls and terrain.
            Vector3 dir = pos - focus;
            int mask = ~(1 << CarBuilder.VehicleLayer) & ~(1 << 2);
            if (Physics.SphereCast(focus, 0.3f, dir.normalized, out var hit, dir.magnitude, mask, QueryTriggerInteraction.Ignore))
                pos = focus + dir.normalized * Mathf.Max(1.5f, hit.distance - 0.1f);

            Vector3 lookAt = focus + yawRot * Vector3.forward * 3f;
            rot = Quaternion.LookRotation(lookAt - pos);
        }

        void LateUpdate()
        {
            if (target == null || overridden) return;
            var s = SettingsManager.Current;
            float speed = target.Body.linearVelocity.magnitude;

            if (mode == CameraMode.Cinematic) UpdateCinematicSpot();

            ComputePose(out var pos, out var rot);
            float kmh = speed * 3.6f;
            if (s.cameraShake && mode != CameraMode.Cinematic && kmh > 160f)
            {
                float amp = Mathf.Clamp01((kmh - 160f) / 200f) * (target.NitroActive ? 0.06f : 0.025f);
                pos += transform.right * (Mathf.PerlinNoise(Time.time * 18f, 0) - 0.5f) * amp + transform.up * (Mathf.PerlinNoise(0, Time.time * 18f) - 0.5f) * amp;
            }
            transform.SetPositionAndRotation(pos, rot);

            // Field of view widens with speed (and kicks out with nitro).
            float baseFov = mode == CameraMode.Cockpit ? s.fieldOfView + 5 : s.fieldOfView;
            float targetFov = baseFov + (s.speedEffects ? Mathf.Clamp01(kmh / 300f) * 14f + (target.NitroActive ? 8f : 0f) : 0f);
            if (mode == CameraMode.Cinematic) targetFov = Mathf.Clamp(900f / Vector3.Distance(pos, target.transform.position), 12f, 55f);
            fov = Mathf.Lerp(fov, targetFov, Time.deltaTime * 3f);
            cam.fieldOfView = fov;

            if (s.speedEffects)
            {
                if (chroma != null) chroma.intensity.value = Mathf.Lerp(chroma.intensity.value, target.NitroActive ? 0.22f : Mathf.Clamp01((kmh - 220f) / 200f) * 0.05f, Time.deltaTime * 4f);
                if (lens != null) lens.intensity.value = Mathf.Lerp(lens.intensity.value, target.NitroActive ? -0.18f : 0f, Time.deltaTime * 4f);
            }
        }

        void UpdateCinematicSpot()
        {
            cinematicTimer -= Time.deltaTime;
            float dist = Vector3.Distance(cinematicSpot, target.transform.position);
            bool behind = Vector3.Dot(cinematicSpot - target.transform.position, target.transform.forward) < -10f;
            if (cinematicTimer <= 0 || dist > 110f || (behind && dist > 45f))
            {
                cinematicTimer = 7f;
                if (path != null)
                {
                    int hint = -1;
                    float d = path.Project(target.transform.position, ref hint, out _);
                    float ahead = 40f + target.SpeedKmh * 0.35f;
                    float side = Random.value > 0.5f ? 1 : -1;
                    cinematicSpot = path.PointAt(d + ahead) + path.RightAt(d + ahead) * side * (path.halfWidth + Random.Range(4f, 12f)) + Vector3.up * Random.Range(1.2f, 6f);
                    if (Physics.Raycast(cinematicSpot + Vector3.up * 50f, Vector3.down, out var h, 100f, ~(1 << CarBuilder.VehicleLayer)))
                        cinematicSpot.y = Mathf.Max(cinematicSpot.y, h.point.y + 1.2f);
                }
                else cinematicSpot = target.transform.position + target.transform.forward * 40f + Vector3.up * 3f;
            }
        }
    }
}
