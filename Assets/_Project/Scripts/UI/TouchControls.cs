using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace VelocityX
{
    /// <summary>A button that reports while it is held (for pedals). Supports multi-touch.</summary>
    public class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public System.Action<bool> onChange;
        public Image visual;
        public Color idle, pressed;
        int pointers;

        public void OnPointerDown(PointerEventData e) { pointers++; Set(true); }
        public void OnPointerUp(PointerEventData e) { pointers = Mathf.Max(0, pointers - 1); if (pointers == 0) Set(false); }

        void Set(bool down)
        {
            onChange?.Invoke(down);
            if (visual != null) visual.color = down ? pressed : idle;
            transform.localScale = Vector3.one * (down ? 0.94f : 1f);
        }

        void OnDisable() { if (pointers > 0) { pointers = 0; Set(false); } }
    }

    /// <summary>On-screen steering wheel: drag in a circle to steer; springs back when released.</summary>
    public class TouchWheel : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public RectTransform wheel;
        float angle, startAngle, startPointerAngle;
        bool held;
        const float MaxAngle = 110f;

        float PointerAngle(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, e.position, e.pressEventCamera, out var local);
            return Mathf.Atan2(local.x, local.y) * Mathf.Rad2Deg;
        }

        public void OnPointerDown(PointerEventData e) { held = true; startAngle = angle; startPointerAngle = PointerAngle(e); }
        public void OnDrag(PointerEventData e)
        {
            angle = Mathf.Clamp(startAngle + Mathf.DeltaAngle(startPointerAngle, PointerAngle(e)), -MaxAngle, MaxAngle);
        }
        public void OnPointerUp(PointerEventData e) => held = false;

        void Update()
        {
            if (!held) angle = Mathf.MoveTowards(angle, 0, Time.unscaledDeltaTime * 420f);
            wheel.localRotation = Quaternion.Euler(0, 0, -angle);
            TouchInput.steer = angle / MaxAngle;
        }

        void OnDisable() { held = false; angle = 0; TouchInput.steer = 0; }
    }

    /// <summary>Builds the touch layout chosen in Settings.</summary>
    public static class TouchControlsBuilder
    {
        public static RectTransform Build(Transform parent, GameSettings s, out Image nitroFill)
        {
            var root = UIKit.Rect(parent, "TouchControls");
            UIKit.Stretch(root);
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.alpha = s.controlsOpacity;
            float k = s.controlsSize;
            TouchInput.Clear();

            // ----- left side: steering
            switch (s.controlLayout)
            {
                case 0:
                {
                    var area = UIKit.Image(root, "WheelArea", new Color(0, 0, 0, 0.001f));
                    area.raycastTarget = true;
                    UIKit.Anchor(area.rectTransform, Vector2.zero, Vector2.zero, new Vector2(60 * k, 40 * k), new Vector2(380 * k, 380 * k), Vector2.zero);
                    var ring = UIKit.Image(area.transform, "Wheel", new Color(1, 1, 1, 0.85f), UIKit.Ring);
                    UIKit.Stretch(ring.rectTransform, 30 * k);
                    var spokeH = UIKit.Image(ring.transform, "SpokeH", new Color(1, 1, 1, 0.7f), UIKit.RoundedSmall);
                    UIKit.Anchor(spokeH.rectTransform, new Vector2(0.06f, 0.5f), new Vector2(0.94f, 0.5f), Vector2.zero, new Vector2(0, 22 * k), new Vector2(0.5f, 0.5f));
                    var spokeV = UIKit.Image(ring.transform, "SpokeV", new Color(1, 1, 1, 0.7f), UIKit.RoundedSmall);
                    UIKit.Anchor(spokeV.rectTransform, new Vector2(0.5f, 0.06f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(22 * k, 0), new Vector2(0.5f, 0.5f));
                    var hub = UIKit.Image(ring.transform, "Hub", UIKit.Accent, UIKit.Circle);
                    UIKit.Place(hub.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(80 * k, 80 * k));
                    var mark = UIKit.Image(ring.transform, "TopMark", UIKit.Accent, UIKit.RoundedSmall);
                    UIKit.Anchor(mark.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -4), new Vector2(18 * k, 34 * k), new Vector2(0.5f, 1f));
                    var tw = area.gameObject.AddComponent<TouchWheel>();
                    tw.wheel = ring.rectTransform;
                    break;
                }
                case 2:
                {
                    var hint = UIKit.Label(root, "TILT TO STEER", 26, new Color(1, 1, 1, 0.6f), TextAnchor.MiddleLeft, UIKit.BoldFont);
                    UIKit.Anchor(hint.rectTransform, Vector2.zero, Vector2.zero, new Vector2(70, 60), new Vector2(400, 40), Vector2.zero);
                    break;
                }
                default:
                {
                    Pedal(root, "<", new Vector2(60 * k, 60 * k), new Vector2(190 * k, 190 * k), v => TouchInput.left = v, true);
                    Pedal(root, ">", new Vector2(275 * k, 60 * k), new Vector2(190 * k, 190 * k), v => TouchInput.right = v, true);
                    break;
                }
            }

            // ----- right side: pedals, handbrake, nitro
            Pedal(root, "GAS", new Vector2(-60 * k, 60 * k), new Vector2(170 * k, 270 * k), v => TouchInput.throttle = v, false, true);
            Pedal(root, "BRAKE", new Vector2(-250 * k, 60 * k), new Vector2(170 * k, 190 * k), v => TouchInput.brake = v, false, true);
            Pedal(root, "DRIFT", new Vector2(-250 * k, 270 * k), new Vector2(170 * k, 110 * k), v => TouchInput.handbrake = v, false, true);
            var nitro = Pedal(root, "NITRO", new Vector2(-75 * k, 350 * k), new Vector2(140 * k, 140 * k), v => TouchInput.nitro = v, false, true, true);
            nitroFill = UIKit.Image(nitro, "Fill", UIKit.Accent2, UIKit.Ring);
            UIKit.Stretch(nitroFill.rectTransform, -6);
            nitroFill.type = Image.Type.Filled;
            nitroFill.fillMethod = Image.FillMethod.Radial360;
            nitroFill.fillOrigin = (int)Image.Origin360.Top;
            return root;
        }

        static Transform Pedal(RectTransform root, string label, Vector2 pos, Vector2 size, System.Action<bool> onChange, bool leftSide, bool right = false, bool round = false)
        {
            var img = UIKit.Image(root, "Btn_" + label, new Color(0.05f, 0.06f, 0.08f, 0.55f), round ? UIKit.Circle : UIKit.Rounded);
            img.raycastTarget = true;
            var anchor = right ? new Vector2(1, 0) : Vector2.zero;
            UIKit.Anchor(img.rectTransform, anchor, anchor, pos, size, anchor);
            var edge = img.gameObject.AddComponent<Outline>();
            edge.effectColor = new Color(1, 1, 1, 0.35f);
            edge.effectDistance = new Vector2(2, -2);
            var t = UIKit.Label(img.transform, label, label.Length > 2 ? 30 : 56, UIKit.White, TextAnchor.MiddleCenter, UIKit.BoldFont);
            UIKit.Stretch(t.rectTransform);
            var hb = img.gameObject.AddComponent<HoldButton>();
            hb.onChange = onChange;
            hb.visual = img;
            hb.idle = img.color;
            hb.pressed = label == "GAS" ? new Color(UIKit.Good.r, UIKit.Good.g, UIKit.Good.b, 0.6f)
                       : label == "NITRO" ? new Color(UIKit.Accent2.r, UIKit.Accent2.g, UIKit.Accent2.b, 0.6f)
                       : new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.6f);
            return img.transform;
        }
    }
}
