using System;
using UnityEngine;

namespace VelocityX
{
    public struct CarInput
    {
        public float throttle;   // 0..1
        public float brake;      // 0..1 (also reverses when stopped)
        public float steer;      // -1..1
        public bool handbrake;
        public bool nitro;
    }

    /// <summary>
    /// Wheel-collider vehicle physics tuned for touch screens: realistic weight
    /// transfer and grip, plus optional assists (steering, traction control, ABS,
    /// drift assist) from Settings. Performance comes from VehicleData + upgrades.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class CarController : MonoBehaviour
    {
        public CarInput input;
        public bool locked;                  // true during countdown: brakes held, engine can rev
        public float RevOnGrid { get; set; }  // AI engine blips on the start line
        public bool isPlayer;
        public CarRole role;

        public CarRig Rig { get; private set; }
        public VehicleData Data { get; private set; }
        public Rigidbody Body { get; private set; }
        public WheelCollider[] Wheels { get; private set; }

        // ---- live telemetry (read by HUD, audio, effects, AI)
        public float ForwardSpeed { get; private set; }      // m/s, negative when reversing
        public float SpeedKmh => Mathf.Abs(ForwardSpeed) * 3.6f;
        public float Rpm { get; private set; }
        public int Gear { get; private set; } = 1;           // 0 = reverse, 1.. = forward gears
        public bool Reversing { get; private set; }
        public float Throttle { get; private set; }
        public float Nitro { get; private set; } = 1f;       // 0..1 tank
        public bool NitroActive { get; private set; }
        public float DriftAngle { get; private set; }        // degrees between heading and velocity
        public float SteerAngle { get; private set; }
        public bool Grounded { get; private set; }
        public bool OffRoad { get; private set; }
        public float TopSpeed => topSpeed;
        public float[] WheelSlip { get; } = new float[4];    // combined slip per wheel
        public bool[] WheelOnGround { get; } = new bool[4];
        public static float WeatherGrip = 1f;                // < 1 on wet roads
        public event Action<float> Impact;                    // relative speed of a crash
        public event Action GearChanged;

        float power, launchForce, dragC, topSpeed, brakeTorque, gripMul, handling, shiftTime, downforceK, antiRoll;
        float[] gearTop;
        float shiftTimer, steerVel, airTime, flipTimer;
        float[] spinAngle = new float[4];
        WheelFrictionCurve fwdBase, sideBase;
        const int FL = 0, FR = 1, RL = 2, RR = 3;

        public void Setup(CarRig rig, WheelCollider[] wheels, CarRole carRole)
        {
            Rig = rig;
            Data = rig.data;
            Wheels = wheels;
            role = carRole;
            isPlayer = carRole == CarRole.Player;
            Body = GetComponent<Rigidbody>();
            var s = rig.shape;
            Body.centerOfMass = new Vector3(0, 0.38f, (s.frontAxleZ + s.rearAxleZ) * 0.5f + (Data.cabinRear > 0.3f ? -0.08f : 0.08f));
            Body.inertiaTensor = Body.inertiaTensor; // keep Unity's estimate
            ApplyPerformance(rig.custom);
            wheels[0].ConfigureVehicleSubsteps(5f, 12, 15);
        }

        /// <summary>Recalculates performance from the car data and its upgrade levels.</summary>
        public void ApplyPerformance(CarCustomization c)
        {
            var d = Data;
            float powerMul = 1f + 0.07f * c.engine + 0.05f * c.turbo;
            power = d.powerKW * 1000f * powerMul;
            launchForce = d.massKg * (27.78f / d.zeroTo100) * 1.3f * (1f + 0.03f * c.turbo + 0.04f * c.transmission + 0.02f * c.tires);
            topSpeed = d.topSpeedKmh / 3.6f * Mathf.Pow(powerMul, 1f / 3f);
            dragC = power / Mathf.Pow(topSpeed, 3f);
            brakeTorque = d.brakeTorque * (1f + 0.12f * c.brakes);
            gripMul = 1f + 0.05f * c.tires;
            handling = d.handling * (1f + 0.05f * c.suspension);
            shiftTime = 0.24f - 0.045f * c.transmission;
            downforceK = d.massKg * 9.81f * (d.carClass == CarClass.Hyper ? 0.5f : 0.35f) / (60f * 60f);
            antiRoll = d.massKg * 9f * (1f + 0.1f * c.suspension);

            gearTop = new float[d.gears];
            for (int i = 0; i < d.gears; i++) gearTop[i] = topSpeed * 1.03f * Mathf.Pow((i + 1f) / d.gears, 0.72f);

            float cornerMass = d.massKg / 4f;
            float freq = 1.75f + 0.12f * c.suspension;
            for (int i = 0; i < 4; i++)
            {
                var w = Wheels[i];
                var sp = w.suspensionSpring;
                sp.spring = cornerMass * Mathf.Pow(2 * Mathf.PI * freq, 2);
                sp.damper = 2f * 0.38f * Mathf.Sqrt(sp.spring * cornerMass);
                sp.targetPosition = 0.45f;
                w.suspensionSpring = sp;

                var f = w.forwardFriction;
                f.extremumSlip = 0.4f; f.extremumValue = 1f; f.asymptoteSlip = 0.8f; f.asymptoteValue = 0.6f;
                f.stiffness = 1.7f * gripMul;
                w.forwardFriction = f;
                var sd = w.sidewaysFriction;
                sd.extremumSlip = 0.22f; sd.extremumValue = 1f; sd.asymptoteSlip = 0.55f; sd.asymptoteValue = 0.72f;
                bool rear = i >= 2;
                sd.stiffness = d.grip * gripMul * (rear ? 1f - 0.08f * d.driftiness : 1f);
                w.sidewaysFriction = sd;
            }
            fwdBase = Wheels[0].forwardFriction;
            sideBase = Wheels[0].sidewaysFriction;
        }

        /// <summary>
        /// Teleports the car. Setting only the transform is not enough: an interpolated
        /// Rigidbody keeps its old pose and drags the car back to where it was built.
        /// </summary>
        public void Place(Vector3 position, Quaternion rotation)
        {
            var rb = Body != null ? Body : GetComponent<Rigidbody>();
            transform.SetPositionAndRotation(position, rotation);
            if (rb != null)
            {
                rb.position = position;
                rb.rotation = rotation;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            Physics.SyncTransforms();
        }

        public void Respawn(Vector3 position, Quaternion rotation)
        {
            Body.linearVelocity = Vector3.zero;
            Body.angularVelocity = Vector3.zero;
            Body.position = position + Vector3.up * 0.4f;
            Body.rotation = rotation;
            transform.SetPositionAndRotation(Body.position, rotation);
            foreach (var w in Wheels) { w.motorTorque = 0; w.brakeTorque = 0; }
            Gear = 1; Rpm = Data.idleRpm; flipTimer = 0;
        }

        public void AddNitro(float amount) => Nitro = Mathf.Clamp01(Nitro + amount);

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            var settings = SettingsManager.Current;
            Vector3 vel = Body.linearVelocity;
            Vector3 local = transform.InverseTransformDirection(vel);
            ForwardSpeed = local.z;
            float speed = vel.magnitude;

            // ---------------------------------------------------------- inputs
            float throttle = Mathf.Clamp01(input.throttle);
            float brake = Mathf.Clamp01(input.brake);
            bool handbrake = input.handbrake;
            if (locked) { brake = 1f; handbrake = true; throttle = Mathf.Max(throttle, RevOnGrid); }

            // Brake pedal becomes reverse once stopped.
            if (!locked)
            {
                if (!Reversing && brake > 0.2f && throttle < 0.1f && ForwardSpeed < 0.8f) Reversing = true;
                else if (Reversing && (throttle > 0.1f || brake < 0.05f) && ForwardSpeed > -0.5f) Reversing = false;
            }
            float reverseThrottle = 0f;
            if (Reversing) { reverseThrottle = brake; brake = 0f; }
            Throttle = Reversing ? reverseThrottle : throttle;

            // ---------------------------------------------------------- steering
            float speedFactor = Mathf.Clamp01(Mathf.Abs(ForwardSpeed) / (topSpeed * 0.7f));
            int assist = isPlayer ? settings.steeringAssist : 2;
            float highSpeedLock = assist == 0 ? 0.55f : assist == 1 ? 0.7f : 0.8f;
            float maxSteer = Mathf.Lerp(36f, 36f * (1f - highSpeedLock), Mathf.Pow(speedFactor, 0.75f)) * handling;
            float target = Mathf.Clamp(input.steer, -1f, 1f) * maxSteer;

            // Counter-steer help when the rear slides (stops spins on a phone).
            DriftAngle = speed > 3f ? Vector3.SignedAngle(transform.forward, Vector3.ProjectOnPlane(vel, transform.up), transform.up) : 0f;
            if (assist > 0 && speed > 8f && Mathf.Abs(input.steer) < 0.3f && !handbrake)
                target += Mathf.Clamp(DriftAngle * (assist == 2 ? 0.55f : 0.3f), -15f, 15f);

            SteerAngle = Mathf.SmoothDamp(SteerAngle, target, ref steerVel, 0.07f / handling);
            Wheels[FL].steerAngle = SteerAngle;
            Wheels[FR].steerAngle = SteerAngle;

            // ---------------------------------------------------------- engine & gearbox
            UpdateGearbox(throttle, dt);
            bool shifting = shiftTimer > 0f;
            if (shifting) shiftTimer -= dt;

            NitroActive = input.nitro && Nitro > 0.02f && throttle > 0.1f && !Reversing && !locked;
            if (NitroActive) Nitro = Mathf.Max(0, Nitro - dt * 0.2f);
            else Nitro = Mathf.Min(1f, Nitro + dt * (0.012f + (Mathf.Abs(DriftAngle) > 12f && speed > 15f ? 0.09f : 0f) + (speed > 40f ? 0.01f : 0f)));

            float pw = power * (NitroActive ? 1.4f : 1f) * (OffRoad ? 0.7f : 1f);
            float force = throttle * Mathf.Min(launchForce * (NitroActive ? 1.25f : 1f), pw / Mathf.Max(Mathf.Abs(ForwardSpeed), 4f));
            if (shifting) force *= 0.15f;
            if (Reversing) force = ForwardSpeed > -9f ? -reverseThrottle * launchForce * 0.45f : 0f;
            if (locked || ForwardSpeed > topSpeed * (NitroActive ? 1.12f : 1.01f)) force = 0f;

            bool awd = Data.drivetrain == Drivetrain.AWD;
            float R = Data.wheelRadius;
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                float share = awd ? (front ? 0.35f : 0.65f) * 0.5f : (front ? 0f : 0.5f);
                float torque = force * R * share;
                // Traction control: cut torque on a spinning wheel.
                if ((isPlayer ? settings.tractionControl : true) && Wheels[i].GetGroundHit(out var h) && Mathf.Abs(h.forwardSlip) > 0.45f && !Reversing)
                    torque *= 0.35f;
                Wheels[i].motorTorque = torque;
            }

            // ---------------------------------------------------------- brakes & handbrake
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                float bt = brake * brakeTorque * (front ? 0.62f : 0.38f) * 2f;
                if ((isPlayer ? settings.abs : true) && brake > 0 && Wheels[i].GetGroundHit(out var h) && h.forwardSlip < -0.35f) bt *= 0.45f;
                if (!front && handbrake) bt = Mathf.Max(bt, brakeTorque * 2.5f);
                if (throttle < 0.05f && brake < 0.05f && !Reversing) bt = Mathf.Max(bt, 60f); // engine braking
                Wheels[i].brakeTorque = bt;
            }

            // Handbrake loosens the rear tyres for a drift.
            float rearSide = handbrake && speed > 6f ? Mathf.Lerp(0.55f, 0.35f, Data.driftiness) : 1f;
            for (int i = 2; i < 4; i++)
            {
                var sf = Wheels[i].sidewaysFriction;
                float baseStiff = sideBase.stiffness * (1f - 0.08f * Data.driftiness);
                float targetStiff = baseStiff * rearSide * (OffRoad ? 0.75f : 1f) * WeatherGrip;
                sf.stiffness = Mathf.MoveTowards(sf.stiffness, targetStiff, dt * (rearSide < 1 ? 8f : 2.5f));
                Wheels[i].sidewaysFriction = sf;
            }
            for (int i = 0; i < 2; i++)
            {
                var sf = Wheels[i].sidewaysFriction;
                sf.stiffness = sideBase.stiffness * (OffRoad ? 0.78f : 1f) * WeatherGrip;
                Wheels[i].sidewaysFriction = sf;
            }

            // ---------------------------------------------------------- aero, drift assist, stability
            Grounded = false; int onTerrain = 0;
            for (int i = 0; i < 4; i++)
            {
                WheelOnGround[i] = Wheels[i].GetGroundHit(out var hit);
                if (WheelOnGround[i])
                {
                    Grounded = true;
                    WheelSlip[i] = Mathf.Abs(hit.sidewaysSlip) + Mathf.Max(0, Mathf.Abs(hit.forwardSlip) - 0.3f);
                    if (hit.collider is TerrainCollider) onTerrain++;
                }
                else WheelSlip[i] = 0;
            }
            OffRoad = onTerrain >= 2;

            if (speed > 0.5f) Body.AddForce(-vel.normalized * (dragC * speed * speed + (OffRoad ? Data.massKg * 1.2f : 0f)));
            if (Grounded) Body.AddForce(-transform.up * downforceK * speed * speed);

            bool driftHelp = isPlayer ? settings.driftAssist : false;
            if (driftHelp && Grounded && speed > 12f && Mathf.Abs(DriftAngle) > 8f)
            {
                // Keep momentum through the slide and stop it turning into a spin.
                Body.AddForce(transform.forward * Data.massKg * 2.2f * throttle);
                float yawRate = Body.angularVelocity.y;
                float limit = 1.6f;
                if (Mathf.Abs(yawRate) > limit) Body.AddTorque(Vector3.up * -(yawRate - Mathf.Sign(yawRate) * limit) * Data.massKg * 0.9f);
            }

            ApplyAntiRoll(FL, FR);
            ApplyAntiRoll(RL, RR);

            // In the air: keep the car level so jumps land cleanly.
            if (!Grounded)
            {
                airTime += dt;
                if (airTime > 0.25f)
                {
                    Vector3 up = transform.up;
                    Vector3 axis = Vector3.Cross(up, Vector3.up);
                    Body.AddTorque(axis * Data.massKg * 2.5f - Body.angularVelocity * Data.massKg * 0.4f);
                }
            }
            else airTime = 0;

            // Upside-down for a while: flip back onto the wheels.
            if (Vector3.Dot(transform.up, Vector3.up) < 0.2f && speed < 3f) flipTimer += dt; else flipTimer = 0;
            if (flipTimer > 2.5f)
            {
                flipTimer = 0;
                var fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
                Respawn(transform.position + Vector3.up * 0.8f, Quaternion.LookRotation(fwd == Vector3.zero ? Vector3.forward : fwd));
            }
        }

        void UpdateGearbox(float throttle, float dt)
        {
            float v = Mathf.Abs(ForwardSpeed);
            float idle = Data.idleRpm, red = Data.redlineRpm;
            float targetRpm;
            if (Reversing)
            {
                if (Gear != 0) { Gear = 0; GearChanged?.Invoke(); }
                targetRpm = idle + (red - idle) * Mathf.Clamp01(v / (gearTop[0] * 0.8f));
            }
            else
            {
                if (Gear == 0) { Gear = 1; GearChanged?.Invoke(); }
                int g = Gear - 1;
                float lower = g > 0 ? gearTop[g - 1] * 0.62f : 0f;
                float ratio = Mathf.Clamp01((v - lower * 0.0f) / gearTop[g]);
                targetRpm = idle + (red - idle) * ratio;
                if (locked || v < 2.5f) targetRpm = Mathf.Max(targetRpm, Mathf.Lerp(idle, red * 0.85f, throttle)); // launch revs
                if (WheelSlip[2] + WheelSlip[3] > 1.2f && throttle > 0.5f) targetRpm = Mathf.Max(targetRpm, red * 0.9f); // wheelspin

                if (!locked && shiftTimer <= 0)
                {
                    if (g < gearTop.Length - 1 && ratio > 0.96f && throttle > 0.2f) Shift(+1);
                    else if (g > 0 && v < gearTop[g - 1] * 0.78f) Shift(-1);
                }
            }
            if (shiftTimer > 0) targetRpm *= 0.82f;
            Rpm = Mathf.Lerp(Rpm, Mathf.Clamp(targetRpm, idle, red * 1.02f), dt * (shiftTimer > 0 ? 18f : 10f));
        }

        void Shift(int dir)
        {
            Gear += dir;
            shiftTimer = dir > 0 ? shiftTime : shiftTime * 0.5f;
            GearChanged?.Invoke();
        }

        void ApplyAntiRoll(int left, int right)
        {
            var wl = Wheels[left]; var wr = Wheels[right];
            float travelL = 1f, travelR = 1f;
            bool gl = wl.GetGroundHit(out var hl), gr = wr.GetGroundHit(out var hr);
            if (gl) travelL = (-wl.transform.InverseTransformPoint(hl.point).y - wl.radius) / wl.suspensionDistance;
            if (gr) travelR = (-wr.transform.InverseTransformPoint(hr.point).y - wr.radius) / wr.suspensionDistance;
            float f = (travelL - travelR) * antiRoll;
            if (gl) Body.AddForceAtPosition(wl.transform.up * -f, wl.transform.position);
            if (gr) Body.AddForceAtPosition(wr.transform.up * f, wr.transform.position);
        }

        void LateUpdate()
        {
            // Wheel visuals follow the colliders.
            for (int i = 0; i < 4; i++)
            {
                Wheels[i].GetWorldPose(out var pos, out _);
                var pivot = Rig.wheelPivots[i];
                pivot.position = pos;
                pivot.localRotation = Quaternion.Euler(0, i < 2 ? SteerAngle : 0f, 0);
                float rpm = Wheels[i].rpm;
                if (locked && i >= 2 && Throttle > 0.5f) rpm = 0; // held by brakes
                spinAngle[i] = (spinAngle[i] + rpm * 6f * Time.deltaTime) % 360f;
                bool left = i % 2 == 0;
                Rig.wheelSpins[i].localRotation = Quaternion.Euler(left ? -spinAngle[i] : spinAngle[i], 0, 0);
            }
            if (Rig.steeringWheel != null)
                Rig.steeringWheel.localRotation = Quaternion.Euler(-24f, 0, 0) * Quaternion.Euler(0, 0, -SteerAngle * 9f);
        }

        void OnCollisionEnter(Collision c)
        {
            float rel = c.relativeVelocity.magnitude;
            if (rel > 4f) Impact?.Invoke(rel);
        }
    }
}
