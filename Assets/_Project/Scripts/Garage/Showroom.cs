using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace VelocityX
{
    /// <summary>
    /// The 3D showroom used by the main menu and garage: a rotating turntable,
    /// studio lights that can be switched on one by one (for the intro), a
    /// mirror-reflection of the car under the glossy floor, and an orbit camera.
    /// </summary>
    public class Showroom : MonoBehaviour
    {
        [Header("Set by the builder")]
        public Camera cam;
        public Transform turntable;
        public Renderer[] lightStrips;
        public Light[] studioLights;
        public Renderer platformRing;
        public ReflectionProbe probe;
        public Volume volume;
        public Transform sweepLight;

        public GameObject Car { get; private set; }
        public CarRig Rig { get; private set; }
        CarRig mirrorRig;
        GameObject mirror;
        Material[] stripMats;
        Color[] stripBase;
        float[] lightBase;

        // Orbit camera
        public float yaw = 35, pitch = 8, distance = 7.5f, targetHeight = 0.65f;
        public bool autoRotate = true;
        public float spinSpeed = 6f;
        public Vector3 lookOffset;
        float curYaw, curPitch, curDist, curHeight;
        Vector3 curOffset;
        public bool cameraControlled = true;

        void Awake()
        {
            stripMats = new Material[lightStrips.Length];
            stripBase = new Color[lightStrips.Length];
            for (int i = 0; i < lightStrips.Length; i++)
            {
                stripMats[i] = lightStrips[i].material;   // instance
                stripBase[i] = stripMats[i].GetColor("_EmissionColor");
            }
            lightBase = new float[studioLights.Length];
            for (int i = 0; i < studioLights.Length; i++) lightBase[i] = studioLights[i].intensity;
            curYaw = yaw; curPitch = pitch; curDist = distance; curHeight = targetHeight;
        }

        public void ShowCar(VehicleData data, CarCustomization custom)
        {
            float rot = turntable.localEulerAngles.y;
            if (Car != null) Destroy(Car);
            if (mirror != null) Destroy(mirror);
            Car = CarBuilder.Build(data, custom, CarRole.Display);
            Car.transform.SetParent(turntable, false);
            Car.transform.localPosition = Vector3.zero;
            Rig = Car.GetComponent<CarRig>();
            Rig.SetHeadlights(1f, false);
            Rig.SetTaillights(1f);
            foreach (var r in Car.GetComponentsInChildren<Renderer>()) r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;

            // Fake planar reflection: an upside-down copy seen through the glossy floor.
            mirror = CarBuilder.Build(data, custom, CarRole.Display);
            mirror.name = "Reflection";
            mirror.transform.SetParent(turntable, false);
            mirror.transform.localScale = new Vector3(1, -1, 1);
            mirrorRig = mirror.GetComponent<CarRig>();
            mirrorRig.SetHeadlights(1f, false);
            mirrorRig.SetTaillights(1f);
            foreach (var r in mirror.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
            if (mirrorRig.underglowLight != null) mirrorRig.underglowLight.enabled = false;
            turntable.localRotation = Quaternion.Euler(0, rot, 0);
        }

        public void ApplyCustomization(CarCustomization c)
        {
            if (Rig != null) Rig.ApplyCustomization(c);
            if (mirrorRig != null) mirrorRig.ApplyCustomization(c);
        }

        public void SetHeadlights(float level)
        {
            if (Rig != null) Rig.SetHeadlights(level, false);
            if (mirrorRig != null) mirrorRig.SetHeadlights(level, false);
        }

        public void SetTaillights(float level)
        {
            if (Rig != null) Rig.SetTaillights(level);
            if (mirrorRig != null) mirrorRig.SetTaillights(level);
        }

        /// <summary>Studio lighting level per strip (0..1), used by the intro.</summary>
        public void SetStrip(int i, float level)
        {
            if (i < 0 || i >= stripMats.Length) return;
            stripMats[i].SetColor("_EmissionColor", stripBase[i] * level);
        }

        public void SetAllStrips(float level) { for (int i = 0; i < stripMats.Length; i++) SetStrip(i, level); }

        public void SetStudioLights(float level)
        {
            for (int i = 0; i < studioLights.Length; i++) studioLights[i].intensity = lightBase[i] * level;
        }

        public void RefreshReflections()
        {
            if (probe != null && SettingsManager.Current.reflectionQuality > 0) probe.RenderProbe();
        }

        public void SnapCamera() { curYaw = yaw; curPitch = pitch; curDist = distance; curHeight = targetHeight; curOffset = lookOffset; UpdateCamera(1f); }

        void LateUpdate()
        {
            if (autoRotate) turntable.Rotate(0, spinSpeed * Time.deltaTime, 0);
            if (!cameraControlled) return;
            HandleZoom();
            UpdateCamera(Time.deltaTime * 4f);
        }

        void UpdateCamera(float k)
        {
            curYaw = Mathf.LerpAngle(curYaw, yaw, k);
            curPitch = Mathf.Lerp(curPitch, pitch, k);
            curDist = Mathf.Lerp(curDist, distance, k);
            curHeight = Mathf.Lerp(curHeight, targetHeight, k);
            curOffset = Vector3.Lerp(curOffset, lookOffset, k);
            Vector3 target = turntable.position + Vector3.up * curHeight;
            Quaternion q = Quaternion.Euler(curPitch, curYaw, 0);
            cam.transform.position = target - q * Vector3.forward * curDist;
            cam.transform.rotation = q;
            cam.transform.position += cam.transform.right * curOffset.x + cam.transform.up * curOffset.y;
        }

        void HandleZoom()
        {
            if (Mouse.current != null)
            {
                float s = Mouse.current.scroll.ReadValue().y;
                if (Mathf.Abs(s) > 0.01f && !OverUI()) distance = Mathf.Clamp(distance - Mathf.Sign(s) * 0.5f, 3.8f, 11f);
            }
            var ts = Touchscreen.current;
            if (ts != null && ts.touches.Count > 1 && ts.touches[0].isInProgress && ts.touches[1].isInProgress)
            {
                var a = ts.touches[0]; var b = ts.touches[1];
                float now = Vector2.Distance(a.position.ReadValue(), b.position.ReadValue());
                float before = Vector2.Distance(a.position.ReadValue() - a.delta.ReadValue(), b.position.ReadValue() - b.delta.ReadValue());
                distance = Mathf.Clamp(distance - (now - before) * 0.01f, 3.8f, 11f);
            }
        }

        static bool OverUI() => EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }

    /// <summary>Full-screen invisible panel behind the menus: drag to orbit the car.</summary>
    public class OrbitDrag : MonoBehaviour, IDragHandler, IBeginDragHandler, IEndDragHandler
    {
        public Showroom showroom;
        bool wasAuto;
        public void OnBeginDrag(PointerEventData e) { wasAuto = showroom.autoRotate; showroom.autoRotate = false; }
        public void OnDrag(PointerEventData e)
        {
            if (Touchscreen.current != null && Touchscreen.current.touches.Count > 1 && Touchscreen.current.touches[1].isInProgress) return;
            showroom.yaw += e.delta.x * 0.18f;
            showroom.pitch = Mathf.Clamp(showroom.pitch - e.delta.y * 0.12f, 2f, 40f);
        }
        public void OnEndDrag(PointerEventData e) { showroom.autoRotate = wasAuto; }
    }
}
