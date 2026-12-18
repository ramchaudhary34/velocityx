using UnityEngine;
using UnityEngine.InputSystem;

namespace VelocityX
{
    /// <summary>
    /// Shared state written by the on-screen touch controls.
    /// </summary>
    public static class TouchInput
    {
        public static float steer;            // from wheel or buttons, -1..1
        public static bool left, right;
        public static bool throttle, brake, handbrake, nitro;
        public static void Clear() { steer = 0; left = right = throttle = brake = handbrake = nitro = false; }
    }

    /// <summary>
    /// Turns keyboard, gamepad, touch and tilt into <see cref="CarInput"/> for the player's car.
    /// Keyboard: W/S or arrows, A/D steer, Space handbrake, Shift nitro.
    /// </summary>
    public class PlayerCarInput : MonoBehaviour
    {
        CarController car;
        float digitalSteer;
        bool accelerometerEnabled;

        void Awake() => car = GetComponent<CarController>();

        void OnEnable() => TouchInput.Clear();

        void Update()
        {
            var s = SettingsManager.Current;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            float throttle = 0, brake = 0, analogSteer = 0;
            int dirSteer = 0;
            bool hand = false, nitro = false, analog = false;

            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) throttle = 1;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) brake = 1;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) dirSteer -= 1;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) dirSteer += 1;
                hand |= kb.spaceKey.isPressed;
                nitro |= kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            }
            if (pad != null)
            {
                throttle = Mathf.Max(throttle, pad.rightTrigger.ReadValue());
                brake = Mathf.Max(brake, pad.leftTrigger.ReadValue());
                float x = pad.leftStick.ReadValue().x;
                if (Mathf.Abs(x) > 0.12f) { analogSteer = x; analog = true; }
                hand |= pad.buttonSouth.isPressed;
                nitro |= pad.buttonEast.isPressed || pad.rightShoulder.isPressed;
            }

            // Touch
            if (TouchInput.throttle) throttle = 1;
            if (TouchInput.brake) brake = 1;
            hand |= TouchInput.handbrake;
            nitro |= TouchInput.nitro;
            switch (s.controlLayout)
            {
                case 0: // steering wheel
                    if (Mathf.Abs(TouchInput.steer) > 0.01f) { analogSteer = TouchInput.steer; analog = true; }
                    break;
                case 2: // tilt
                    if (Accelerometer.current != null)
                    {
                        if (!accelerometerEnabled) { InputSystem.EnableDevice(Accelerometer.current); accelerometerEnabled = true; }
                        Vector3 a = Accelerometer.current.acceleration.ReadValue();
                        // Landscape: tilting the phone like a steering wheel changes x/y
                        float tilt = Mathf.Clamp(a.x * 2.2f * s.tiltSensitivity, -1f, 1f);
                        if (Screen.orientation == ScreenOrientation.LandscapeRight) tilt = -tilt;
                        if (Mathf.Abs(tilt) > 0.04f) { analogSteer = tilt; analog = true; }
                    }
                    break;
                default:
                    if (TouchInput.left) dirSteer -= 1;
                    if (TouchInput.right) dirSteer += 1;
                    break;
            }
            if (s.autoAccelerate && brake < 0.1f) throttle = 1;

            // Digital steering ramps in smoothly; it centres faster than it turns.
            float rate = (dirSteer != 0 ? 3.2f : 5f) * s.steerSensitivity;
            if (dirSteer != 0 && Mathf.Sign(dirSteer) != Mathf.Sign(digitalSteer) && Mathf.Abs(digitalSteer) > 0.05f) rate *= 2f;
            digitalSteer = Mathf.MoveTowards(digitalSteer, dirSteer, rate * Time.deltaTime);

            float steer = analog ? Mathf.Clamp(analogSteer * s.steerSensitivity, -1, 1) : Mathf.Clamp(digitalSteer, -1, 1);
            car.input = new CarInput { throttle = throttle, brake = brake, steer = steer, handbrake = hand, nitro = nitro };
        }

        void OnDisable()
        {
            if (accelerometerEnabled && Accelerometer.current != null) InputSystem.DisableDevice(Accelerometer.current);
            accelerometerEnabled = false;
            if (car != null) car.input = default;
        }
    }
}
