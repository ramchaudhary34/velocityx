using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace VelocityX
{
    /// <summary>
    /// Small toolkit that builds the whole interface from code, with one visual
    /// style: dark glass panels, an orange-red accent and condensed racing fonts.
    /// Sprites (rounded boxes, circles, rings, gradients) are generated at runtime.
    /// </summary>
    public static class UIKit
    {
        public static readonly Color Accent = new Color(1f, 0.27f, 0.13f);
        public static readonly Color Accent2 = new Color(0.1f, 0.85f, 1f);
        public static readonly Color Gold = new Color(1f, 0.78f, 0.2f);
        public static readonly Color White = new Color(0.97f, 0.97f, 1f);
        public static readonly Color Muted = new Color(0.62f, 0.66f, 0.74f);
        public static readonly Color Panel = new Color(0.035f, 0.045f, 0.065f, 0.82f);
        public static readonly Color PanelLight = new Color(1f, 1f, 1f, 0.06f);
        public static readonly Color Good = new Color(0.25f, 0.95f, 0.45f);

        static Font title, bold, body;
        public static Font TitleFont => title ??= Load("Fonts/Audiowide-Regular");
        public static Font BoldFont => bold ??= Load("Fonts/Rajdhani-Bold");
        public static Font BodyFont => body ??= Load("Fonts/Rajdhani-SemiBold");

        static Font Load(string path)
        {
            var f = Resources.Load<Font>(path);
            return f != null ? f : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        // ------------------------------------------------------------ sprites
        static Sprite rounded, roundedSmall, circle, ring, gradientH, gradientV, glow, softEdge;
        public static Sprite Rounded => rounded ??= MakeRounded(64, 18);
        public static Sprite RoundedSmall => roundedSmall ??= MakeRounded(32, 7);
        public static Sprite Circle => circle ??= MakeCircle(128, 0f);
        public static Sprite Ring => ring ??= MakeCircle(256, 0.86f);
        public static Sprite GradientH => gradientH ??= MakeGradient(true);
        public static Sprite GradientV => gradientV ??= MakeGradient(false);
        public static Sprite Glow => glow ??= MakeGlow(128);
        public static Sprite SoftEdge => softEdge ??= MakeSoftEdge();

        static Sprite MakeRounded(int size, int radius)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, radius, size - radius);
                    float cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    byte a = (byte)(Mathf.Clamp01(radius - d + 0.5f) * 255);
                    px[y * size + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px); tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), Vector2.one * 0.5f, 100, 0, SpriteMeshType.FullRect,
                new Vector4(radius, radius, radius, radius));
        }

        static Sprite MakeCircle(int size, float inner)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            float r = size * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
                    float a = Mathf.Clamp01(r - d - 0.5f);
                    if (inner > 0) a *= Mathf.Clamp01(d - r * inner + 0.5f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            tex.SetPixels32(px); tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), Vector2.one * 0.5f, 100);
        }

        static Sprite MakeGradient(bool horizontal)
        {
            var tex = new Texture2D(horizontal ? 128 : 2, horizontal ? 2 : 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int i = 0; i < 128; i++)
            {
                var c = new Color(1, 1, 1, i / 127f);
                if (horizontal) { tex.SetPixel(i, 0, c); tex.SetPixel(i, 1, c); }
                else { tex.SetPixel(0, i, c); tex.SetPixel(1, i, c); }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), Vector2.one * 0.5f, 100);
        }

        static Sprite MakeGlow(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float r = size * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r)) / r;
                    float a = Mathf.Pow(Mathf.Clamp01(1 - d), 2.2f);
                    tex.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), Vector2.one * 0.5f, 100);
        }

        /// <summary>Horizontal bar that fades out at both ends (light streaks, dividers).</summary>
        static Sprite MakeSoftEdge()
        {
            var tex = new Texture2D(256, 4, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < 256; x++)
            {
                float t = x / 255f;
                float a = Mathf.Sin(t * Mathf.PI);
                for (int y = 0; y < 4; y++) tex.SetPixel(x, y, new Color(1, 1, 1, a * a));
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, 256, 4), Vector2.one * 0.5f, 100);
        }

        // ------------------------------------------------------------ canvas & layout

        public static Canvas CreateCanvas(string name, int order, Transform parent = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            if (parent != null) go.transform.SetParent(parent, false);
            var c = go.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = order;
            var s = go.GetComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            s.referenceResolution = new Vector2(1920, 1080);
            s.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            s.matchWidthOrHeight = 1f;
            EnsureEventSystem();
            return c;
        }

        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null || UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null) return;
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            UnityEngine.Object.DontDestroyOnLoad(es);
        }

        public static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static void Stretch(RectTransform rt, float inset = 0)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset); rt.offsetMax = new Vector2(-inset, -inset);
        }

        /// <summary>Centres a box of <paramref name="size"/> at a normalised screen point.</summary>
        public static void Place(RectTransform rt, Vector2 anchor, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = Vector2.zero;
        }

        public static void Anchor(RectTransform rt, Vector2 min, Vector2 max, Vector2 pos, Vector2 size, Vector2 pivot)
        {
            rt.anchorMin = min; rt.anchorMax = max; rt.pivot = pivot;
            rt.anchoredPosition = pos; rt.sizeDelta = size;
        }

        // ------------------------------------------------------------ widgets

        public static Image Image(Transform parent, string name, Color color, Sprite sprite = null)
        {
            var rt = Rect(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.sprite = sprite;
            if (sprite != null && sprite.border != Vector4.zero) img.type = UnityEngine.UI.Image.Type.Sliced;
            img.raycastTarget = false;
            return img;
        }

        public static Text Label(Transform parent, string text, int size, Color color, TextAnchor align = TextAnchor.MiddleLeft, Font font = null)
        {
            var rt = Rect(parent, "Text");
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font ?? BodyFont;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        public static Text Wrapped(Transform parent, string text, int size, Color color, TextAnchor align = TextAnchor.UpperLeft)
        {
            var t = Label(parent, text, size, color, align);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            return t;
        }

        public static Outline AddShadow(Graphic g, float alpha = 0.6f, float dist = 2f)
        {
            var s = g.gameObject.AddComponent<Shadow>();
            s.effectColor = new Color(0, 0, 0, alpha);
            s.effectDistance = new Vector2(dist, -dist);
            return null;
        }

        public enum ButtonStyle { Primary, Secondary, Ghost, Icon }

        public static Button Button(Transform parent, string text, Action onClick, ButtonStyle style = ButtonStyle.Secondary, int fontSize = 30)
        {
            var bg = Image(parent, "Button_" + text, Color.white, Rounded);
            bg.raycastTarget = true;
            switch (style)
            {
                case ButtonStyle.Primary: bg.color = Accent; break;
                case ButtonStyle.Secondary: bg.color = new Color(1, 1, 1, 0.08f); break;
                case ButtonStyle.Ghost: bg.color = new Color(1, 1, 1, 0.0f); break;
                case ButtonStyle.Icon: bg.color = new Color(0.04f, 0.05f, 0.07f, 0.7f); break;
            }
            var b = bg.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            var label = Label(bg.transform, text, fontSize, White, TextAnchor.MiddleCenter, BoldFont);
            Stretch(label.rectTransform);
            if (style == ButtonStyle.Secondary || style == ButtonStyle.Icon)
            {
                var edge = Image(bg.transform, "Edge", new Color(1, 1, 1, 0.12f), Rounded);
                Stretch(edge.rectTransform);
                edge.transform.SetAsFirstSibling();
                edge.gameObject.AddComponent<Outline>().effectColor = new Color(1, 1, 1, 0.08f);
                edge.color = new Color(1, 1, 1, 0);
            }
            var fx = bg.gameObject.AddComponent<ButtonFx>();
            fx.baseColor = bg.color;
            fx.style = style;
            b.onClick.AddListener(() => { AudioManager.Ui(style == ButtonStyle.Primary ? Sfx.Confirm : Sfx.Click); onClick?.Invoke(); });
            return b;
        }

        public static Text ButtonLabel(Button b) => b.GetComponentInChildren<Text>();

        /// <summary>A "&lt; value &gt;" picker row used throughout Settings and race setup.</summary>
        public static Selector Selector(Transform parent, string label, string[] options, int index, Action<int> onChange, float width = 900)
        {
            var row = Image(parent, "Row_" + label, PanelLight, Rounded);
            var le = row.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 76; le.preferredWidth = width;
            var name = Label(row.transform, label, 28, White, TextAnchor.MiddleLeft, BoldFont);
            Anchor(name.rectTransform, new Vector2(0, 0), new Vector2(0.5f, 1), new Vector2(28, 0), new Vector2(-28, 0), new Vector2(0, 0.5f));
            var sel = row.gameObject.AddComponent<Selector>();
            sel.options = options;
            sel.index = Mathf.Clamp(index, 0, options.Length - 1);
            sel.onChange = onChange;

            var left = Button(row.transform, "<", () => sel.Step(-1), ButtonStyle.Icon, 32);
            Anchor((RectTransform)left.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(30, 0), new Vector2(60, 56), new Vector2(0.5f, 0.5f));
            var right = Button(row.transform, ">", () => sel.Step(1), ButtonStyle.Icon, 32);
            Anchor((RectTransform)right.transform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-40, 0), new Vector2(60, 56), new Vector2(0.5f, 0.5f));
            sel.valueText = Label(row.transform, "", 28, Accent2, TextAnchor.MiddleCenter, BoldFont);
            Anchor(sel.valueText.rectTransform, new Vector2(0.5f, 0), new Vector2(1, 1), new Vector2(-5, 0), new Vector2(-150, 0), new Vector2(0.5f, 0.5f));
            sel.pips = Rect(row.transform, "Pips");
            Anchor(sel.pips, new Vector2(0.5f, 0), new Vector2(1, 0), new Vector2(-5, 10), new Vector2(-150, 4), new Vector2(0.5f, 0));
            sel.Refresh();
            return sel;
        }

        public static Slider Slider(Transform parent, string label, float min, float max, float value, Func<float, string> format, Action<float> onChange, float width = 900)
        {
            var row = Image(parent, "Row_" + label, PanelLight, Rounded);
            var le = row.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 76; le.preferredWidth = width;
            var name = Label(row.transform, label, 28, White, TextAnchor.MiddleLeft, BoldFont);
            Anchor(name.rectTransform, new Vector2(0, 0), new Vector2(0.5f, 1), new Vector2(28, 0), new Vector2(-28, 0), new Vector2(0, 0.5f));
            var valueText = Label(row.transform, format(value), 28, Accent2, TextAnchor.MiddleRight, BoldFont);
            Anchor(valueText.rectTransform, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-24, 0), new Vector2(120, 0), new Vector2(1, 0.5f));

            var area = Rect(row.transform, "Slider");
            Anchor(area, new Vector2(0.5f, 0.5f), new Vector2(1, 0.5f), new Vector2(-70, 0), new Vector2(-180, 40), new Vector2(0.5f, 0.5f));
            var track = Image(area, "Track", new Color(1, 1, 1, 0.12f), Rounded);
            Anchor(track.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), Vector2.zero, new Vector2(0, 8), new Vector2(0.5f, 0.5f));
            var fillArea = Rect(area, "FillArea");
            Anchor(fillArea, new Vector2(0, 0.5f), new Vector2(1, 0.5f), Vector2.zero, new Vector2(0, 8), new Vector2(0.5f, 0.5f));
            var fill = Image(fillArea, "Fill", Accent, Rounded);
            Stretch(fill.rectTransform);
            var handleArea = Rect(area, "HandleArea");
            Stretch(handleArea);
            var handle = Image(handleArea, "Handle", White, Circle);
            handle.rectTransform.sizeDelta = new Vector2(34, 34);
            handle.raycastTarget = true;

            var s = area.gameObject.AddComponent<Slider>();
            s.fillRect = fill.rectTransform;
            s.handleRect = handle.rectTransform;
            s.targetGraphic = handle;
            s.minValue = min; s.maxValue = max;
            s.SetValueWithoutNotify(value);
            var hit = area.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);
            s.onValueChanged.AddListener(v => { valueText.text = format(v); onChange(v); });
            return s;
        }

        public static Text SectionHeader(Transform parent, string text)
        {
            var t = Label(parent, text, 24, Accent, TextAnchor.LowerLeft, BoldFont);
            var le = t.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 54;
            return t;
        }

        /// <summary>A scrollable vertical list. Returns the content transform to add rows to.</summary>
        public static RectTransform ScrollList(Transform parent, out ScrollRect scroll, float spacing = 10)
        {
            var view = Rect(parent, "Scroll");
            Stretch(view);
            view.gameObject.AddComponent<RectMask2D>();
            var hit = view.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);
            scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40;
            var content = Rect(view, "Content");
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.sizeDelta = Vector2.zero;
            var vl = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = spacing;
            vl.childControlHeight = true; vl.childControlWidth = true;
            vl.childForceExpandHeight = false; vl.childForceExpandWidth = true;
            vl.padding = new RectOffset(4, 24, 8, 40);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = content;
            scroll.viewport = view;
            return content;
        }

        /// <summary>Horizontal stat bar (0..10) with an optional "upgraded" preview segment.</summary>
        public static StatBar StatBar(Transform parent, string label)
        {
            var root = Rect(parent, "Stat_" + label);
            var le = root.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 46;
            var name = Label(root, label, 22, Muted, TextAnchor.MiddleLeft, BoldFont);
            Anchor(name.rectTransform, new Vector2(0, 0), new Vector2(0, 1), new Vector2(0, 0), new Vector2(160, 0), new Vector2(0, 0.5f));
            var bg = Image(root, "Bg", new Color(1, 1, 1, 0.1f), RoundedSmall);
            Anchor(bg.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(80, 0), new Vector2(-240, 10), new Vector2(0.5f, 0.5f));
            var preview = Image(bg.transform, "Preview", Good, RoundedSmall);
            Anchor(preview.rectTransform, Vector2.zero, new Vector2(0, 1), Vector2.zero, Vector2.zero, new Vector2(0, 0.5f));
            var fill = Image(bg.transform, "Fill", White, RoundedSmall);
            Anchor(fill.rectTransform, Vector2.zero, new Vector2(0, 1), Vector2.zero, Vector2.zero, new Vector2(0, 0.5f));
            var value = Label(root, "", 24, White, TextAnchor.MiddleRight, BoldFont);
            Anchor(value.rectTransform, new Vector2(1, 0), new Vector2(1, 1), Vector2.zero, new Vector2(70, 0), new Vector2(1, 0.5f));
            var sb = root.gameObject.AddComponent<StatBar>();
            sb.fill = fill.rectTransform; sb.preview = preview.rectTransform; sb.value = value;
            return sb;
        }

        public static string FormatTime(float s)
        {
            if (s <= 0 || float.IsInfinity(s)) return "--:--.---";
            int m = (int)(s / 60);
            return $"{m}:{s - m * 60:00.000}";
        }

        public static string Credits(int c) => c.ToString("N0") + " CR";
    }

    /// <summary>Press animation and colour feedback for buttons.</summary>
    public class ButtonFx : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public Color baseColor;
        public UIKit.ButtonStyle style;
        public bool selected;
        float target = 1f, scale = 1f;
        bool hover;
        Image img;

        void Awake() => img = GetComponent<Image>();
        public void OnPointerDown(PointerEventData e) => target = 0.94f;
        public void OnPointerUp(PointerEventData e) => target = 1f;
        public void OnPointerEnter(PointerEventData e) => hover = true;
        public void OnPointerExit(PointerEventData e) { hover = false; target = 1f; }

        public void SetSelected(bool s) => selected = s;

        void Update()
        {
            scale = Mathf.Lerp(scale, target, Time.unscaledDeltaTime * 18f);
            transform.localScale = Vector3.one * scale;
            Color c = baseColor;
            if (selected) c = style == UIKit.ButtonStyle.Primary ? baseColor : new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.9f);
            else if (hover) c = style == UIKit.ButtonStyle.Primary ? Color.Lerp(baseColor, Color.white, 0.15f) : new Color(1, 1, 1, Mathf.Max(baseColor.a, 0.16f));
            img.color = Color.Lerp(img.color, c, Time.unscaledDeltaTime * 14f);
        }
    }

    public class Selector : MonoBehaviour
    {
        public string[] options;
        public int index;
        public Action<int> onChange;
        public Text valueText;
        public RectTransform pips;
        Image[] pipImages;

        public void Step(int dir)
        {
            index = (index + dir + options.Length) % options.Length;
            Refresh();
            onChange?.Invoke(index);
        }

        public void SetIndex(int i) { index = Mathf.Clamp(i, 0, options.Length - 1); Refresh(); }

        public void Refresh()
        {
            valueText.text = options[index];
            if (pipImages == null && options.Length <= 8)
            {
                pipImages = new Image[options.Length];
                float w = 26, gap = 6, total = options.Length * (w + gap) - gap;
                for (int i = 0; i < options.Length; i++)
                {
                    var p = UIKit.Image(pips, "Pip", Color.white, UIKit.RoundedSmall);
                    p.rectTransform.anchorMin = p.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                    p.rectTransform.sizeDelta = new Vector2(w, 4);
                    p.rectTransform.anchoredPosition = new Vector2(-total / 2 + w / 2 + i * (w + gap), 0);
                    pipImages[i] = p;
                }
            }
            if (pipImages != null)
                for (int i = 0; i < pipImages.Length; i++)
                    pipImages[i].color = i == index ? UIKit.Accent2 : new Color(1, 1, 1, 0.15f);
        }
    }

    public class StatBar : MonoBehaviour
    {
        public RectTransform fill, preview;
        public Text value;
        float shown, shownPreview, target, targetPreview;

        public void Set(float v, float upgraded)
        {
            target = Mathf.Clamp(v, 0, 10);
            targetPreview = Mathf.Clamp(Mathf.Max(v, upgraded), 0, 10);
            value.text = upgraded > v + 0.05f ? $"{v:0.0} <color=#40F070>+{upgraded - v:0.0}</color>" : $"{v:0.0}";
            value.supportRichText = true;
        }

        void Update()
        {
            shown = Mathf.Lerp(shown, target, Time.unscaledDeltaTime * 8f);
            shownPreview = Mathf.Lerp(shownPreview, targetPreview, Time.unscaledDeltaTime * 8f);
            fill.anchorMax = new Vector2(shown / 10f, 1);
            preview.anchorMax = new Vector2(shownPreview / 10f, 1);
        }
    }

    /// <summary>Fades and slides a screen in and out.</summary>
    public class UIScreen : MonoBehaviour
    {
        public CanvasGroup group;
        public Vector2 slide = new Vector2(-60, 0);
        RectTransform rt;
        Vector2 home;
        float t, target;

        public static UIScreen Create(Transform parent, string name)
        {
            var rt = UIKit.Rect(parent, name);
            UIKit.Stretch(rt);
            var s = rt.gameObject.AddComponent<UIScreen>();
            s.group = rt.gameObject.AddComponent<CanvasGroup>();
            s.rt = rt;
            s.home = Vector2.zero;
            s.group.alpha = 0; s.group.interactable = false; s.group.blocksRaycasts = false;
            rt.gameObject.SetActive(false);
            return s;
        }

        public bool Visible => target > 0.5f;

        public void Show(bool show)
        {
            target = show ? 1 : 0;
            if (show) gameObject.SetActive(true);
            group.interactable = show;
            group.blocksRaycasts = show;
        }

        void Update()
        {
            t = Mathf.MoveTowards(t, target, Time.unscaledDeltaTime * 4.5f);
            float e = Mathf.SmoothStep(0, 1, t);
            group.alpha = e;
            rt.anchoredPosition = home + slide * (1 - e);
            if (t <= 0 && target <= 0) gameObject.SetActive(false);
        }
    }
}
