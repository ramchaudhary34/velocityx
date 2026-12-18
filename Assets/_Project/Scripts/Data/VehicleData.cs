using System.Collections.Generic;
using UnityEngine;

namespace VelocityX
{
    public enum CarClass { Sports, Super, Hyper }
    public enum Drivetrain { RWD, AWD }

    /// <summary>
    /// Everything about one car: performance, sound and the shape the procedural
    /// body builder uses. All cars are original fictional designs.
    /// Create more with Assets > Create > Velocity X > Vehicle.
    /// </summary>
    [CreateAssetMenu(menuName = "Velocity X/Vehicle", fileName = "Vehicle")]
    public class VehicleData : ScriptableObject
    {
        [Header("Identity")]
        public string id = "car";
        public string displayName = "Car";
        public string maker = "Velocity";
        public CarClass carClass = CarClass.Sports;
        [TextArea] public string description;
        public int price = 0;

        [Header("Performance")]
        public float topSpeedKmh = 300f;
        public float zeroTo100 = 3.5f;
        public float powerKW = 500f;
        public float massKg = 1500f;
        [Range(1f, 2.5f)] public float grip = 1.8f;
        [Range(0.5f, 1.5f)] public float handling = 1f;   // steering response
        public float brakeTorque = 4200f;
        public Drivetrain drivetrain = Drivetrain.RWD;
        public int gears = 7;
        public float redlineRpm = 8500f;
        public float idleRpm = 950f;
        [Range(0f, 1f)] public float driftiness = 0.5f;

        [Header("Engine sound")]
        public int cylinders = 8;
        [Range(0.5f, 1.6f)] public float soundPitch = 1f;
        [Range(0f, 1f)] public float soundRoughness = 0.5f;

        [Header("Body shape (metres)")]
        public float length = 4.5f;
        public float width = 2.0f;
        public float wheelbase = 2.65f;
        [Range(0.3f, 0.6f)] public float frontOverhangShare = 0.45f;
        public float wheelRadius = 0.35f;
        public float tireWidth = 0.3f;
        public float groundClearance = 0.12f;
        public float noseHeight = 0.55f;
        public float hoodHeight = 0.88f;
        public float deckHeight = 0.98f;
        public float tailHeight = 0.9f;
        public float roofHeight = 1.18f;
        [Range(0.3f, 0.9f)] public float cabinFront = 0.66f;   // where the windscreen starts (0 = rear, 1 = nose)
        [Range(0.1f, 0.7f)] public float cabinRear = 0.36f;
        [Range(0.3f, 0.8f)] public float windscreenShare = 0.45f;
        [Range(0.2f, 0.8f)] public float rearWindowShare = 0.4f;
        [Range(0.5f, 0.95f)] public float roofWidth = 0.7f;
        [Range(0f, 0.3f)] public float tumblehome = 0.12f;
        [Range(2f, 6f)] public float squareness = 3.2f;
        [Range(0f, 0.12f)] public float fenderBulge = 0.06f;
        [Range(0.8f, 1f)] public float noseWidth = 0.86f;
        [Range(0.85f, 1.05f)] public float waist = 0.95f;
        [Range(0.85f, 1.05f)] public float tailWidth = 0.95f;

        [Header("Styling")]
        public int stockSpoiler = 0;       // 0 none, 1 lip, 2 wing, 3 big wing
        public int headlightStyle = 0;     // 0 slim, 1 tall, 2 split
        public int taillightStyle = 0;     // 0 bar, 1 round, 2 split
        public bool sideIntakes = true;
        public bool hoodVents = false;
        public int exhaustStyle = 0;       // 0 twin, 1 quad, 2 centre
        public Color defaultColor = Color.red;
        public int defaultRimStyle = 0;
        public int defaultFinish = 1;                                  // 0 gloss, 1 metallic, 2 pearl, 3 matte, 4 chrome
        public Color defaultCaliperColor = new Color(1f, 0.74f, 0.02f);
        public Color defaultRimColor = new Color(0.06f, 0.062f, 0.068f);

        [Header("Imported 3D model (optional)")]
        [Tooltip("A licensed car model prepared with Velocity X > Import Car Model. When set, it replaces the generated body. Wheels must be named Wheel_FL, Wheel_FR, Wheel_RL, Wheel_RR.")]
        public GameObject modelPrefab;
        [Tooltip("Yaw applied to the model so its nose points along +Z.")]
        public float modelYaw;
        public Vector3 modelOffset;

        // ---- Derived values used by the UI (0..10) ----
        public float StatSpeed => Mathf.Clamp(topSpeedKmh / 42f, 0, 10);
        public float StatAccel => Mathf.Clamp(10f - (zeroTo100 - 2.2f) * 3.2f, 0, 10);
        public float StatHandling => Mathf.Clamp(grip * 3.2f + handling * 2.2f - 1.6f, 0, 10);
        public float StatBraking => Mathf.Clamp(brakeTorque / 520f, 0, 10);
    }
}
