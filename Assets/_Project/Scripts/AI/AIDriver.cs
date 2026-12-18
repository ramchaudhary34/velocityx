using UnityEngine;

namespace VelocityX
{
    /// <summary>
    /// Racing AI: follows the track's racing line, brakes for corners using the
    /// pre-computed safe speeds, overtakes slower cars and recovers when stuck.
    /// Also used for slower civilian traffic in free roam.
    /// </summary>
    public class AIDriver : MonoBehaviour
    {
        public TrackPath path;
        public float skill = 0.9f;             // 0..1 fraction of the safe corner speed
        public float laneOffset;               // preferred distance from the centre line
        public bool traffic;                   // obey a speed cap and keep to the lane
        public float trafficSpeed = 22f;
        public Transform rubberBandTarget;     // usually the player
        public bool active = true;

        CarController car;
        int pathHint = -1;
        float avoidOffset, stuckTimer, reverseTimer, offTrackTimer;
        float personality;

        public float Progress { get; private set; }

        void Awake()
        {
            car = GetComponent<CarController>();
            personality = Random.Range(-0.03f, 0.03f);
        }

        void FixedUpdate()
        {
            if (car == null || path == null || !active) return;
            if (car.locked)
            {
                // Rev engines on the grid.
                car.input = new CarInput { throttle = Mathf.PerlinNoise(Time.time * 1.7f, laneOffset) > 0.55f ? 1f : 0f };
                return;
            }

            Vector3 pos = transform.position;
            float d = path.Project(pos, ref pathHint, out float lateral);
            Progress = d;
            float speed = car.ForwardSpeed;

            // ---- recovery when stuck against a wall
            if (reverseTimer > 0)
            {
                reverseTimer -= Time.fixedDeltaTime;
                float back = -Mathf.Sign(lateral);
                car.input = new CarInput { brake = 1f, steer = back };
                return;
            }
            if (Mathf.Abs(speed) < 1.5f) stuckTimer += Time.fixedDeltaTime; else stuckTimer = 0;
            if (stuckTimer > 2.5f) { stuckTimer = 0; reverseTimer = 1.4f; }
            if (Mathf.Abs(lateral) > path.halfWidth + 14f) offTrackTimer += Time.fixedDeltaTime; else offTrackTimer = 0;
            if (offTrackTimer > 4f || (stuckTimer > 1.5f && reverseTimer <= 0 && offTrackTimer > 1f))
            {
                offTrackTimer = 0;
                ResetToTrack(d);
                return;
            }

            // ---- avoidance: look for a car ahead and pick a side
            float desiredLane = laneOffset;
            Vector3 fwd = transform.forward;
            if (Physics.SphereCast(pos + Vector3.up * 0.6f + fwd * 2.6f, 1.1f, fwd, out var hit, 18f + speed * 0.4f, 1 << CarBuilder.VehicleLayer, QueryTriggerInteraction.Ignore))
            {
                var other = hit.rigidbody != null ? hit.rigidbody.GetComponent<CarController>() : null;
                if (other != null && other.ForwardSpeed < speed + 2f)
                {
                    float otherLat = Vector3.Dot(other.transform.position - path.PointAt(d), path.RightAt(d));
                    float side = otherLat > lateral ? -1f : 1f;
                    if (traffic) side = 1f;
                    avoidOffset = Mathf.MoveTowards(avoidOffset, side * 3.4f, Time.fixedDeltaTime * 4f);
                }
            }
            else avoidOffset = Mathf.MoveTowards(avoidOffset, 0, Time.fixedDeltaTime * 1.5f);
            float maxLat = path.halfWidth - 1.6f;
            float lane = Mathf.Clamp(desiredLane + avoidOffset, -maxLat, maxLat);

            // ---- steering toward a point ahead
            float look = 7f + Mathf.Abs(speed) * 0.42f;
            Vector3 target = path.PointAt(d + look) + path.RightAt(d + look) * lane;
            Vector3 localT = transform.InverseTransformPoint(target);
            float angle = Mathf.Atan2(localT.x, localT.z) * Mathf.Rad2Deg;
            float steer = Mathf.Clamp(angle / 26f, -1f, 1f);

            // ---- speed: slowest safe speed over the braking distance ahead
            float s = skill + personality;
            if (rubberBandTarget != null && !traffic)
            {
                var pc = rubberBandTarget.GetComponent<CarController>();
                float gap = Vector3.Distance(pos, rubberBandTarget.position);
                bool ahead = Vector3.Dot(rubberBandTarget.position - pos, path.TangentAt(d)) < 0;
                if (gap > 120f) s *= ahead ? 0.94f : 1.04f;
                if (pc != null && pc.SpeedKmh < 5f) s *= 1f;
            }
            float targetSpeed = float.MaxValue;
            float scan = 20f + speed * speed / 14f;
            for (float k = 0; k <= scan; k += 6f) targetSpeed = Mathf.Min(targetSpeed, path.SafeSpeedAt(d + k));
            targetSpeed *= Mathf.Clamp(s, 0.5f, 1.1f);
            targetSpeed = Mathf.Min(targetSpeed, car.TopSpeed);
            if (traffic) targetSpeed = Mathf.Min(targetSpeed, trafficSpeed);

            float throttle = 0, brake = 0;
            float err = targetSpeed - speed;
            if (err > 0.5f) throttle = Mathf.Clamp01(err / 3f + 0.4f);
            else if (err < -1.5f) brake = Mathf.Clamp01(-err / 8f);
            if (Mathf.Abs(steer) > 0.85f && speed > 25f) throttle *= 0.6f;

            bool nitro = !traffic && skill > 0.85f && Mathf.Abs(steer) < 0.15f && err > 10f && car.Nitro > 0.5f;
            car.input = new CarInput { throttle = throttle, brake = brake, steer = steer, handbrake = false, nitro = nitro };
        }

        public void ResetToTrack(float d)
        {
            Vector3 p = path.PointAt(d) + path.RightAt(d) * Mathf.Clamp(laneOffset, -3, 3);
            car.Respawn(p + Vector3.up * 0.3f, Quaternion.LookRotation(path.TangentAt(d)));
            pathHint = -1;
        }
    }
}
