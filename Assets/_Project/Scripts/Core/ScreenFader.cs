using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace VelocityX
{
    /// <summary>Full-screen black fade and loading screen used between scenes.</summary>
    public class ScreenFader : MonoBehaviour
    {
        public static ScreenFader Instance { get; private set; }

        CanvasGroup group;
        GameObject loadingRoot;
        Image progressFill;
        Text tipText;

        void Awake()
        {
            Instance = this;
            var canvas = UIKit.CreateCanvas("FaderCanvas", 1000, transform);
            var bg = UIKit.Image(canvas.transform, "Black", new Color(0.02f, 0.025f, 0.035f, 1f));
            UIKit.Stretch(bg.rectTransform);
            group = canvas.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0;
            group.blocksRaycasts = false;

            loadingRoot = new GameObject("Loading", typeof(RectTransform));
            loadingRoot.transform.SetParent(canvas.transform, false);
            UIKit.Stretch((RectTransform)loadingRoot.transform);
            var logo = UIKit.Label(loadingRoot.transform, "VELOCITY X", 64, UIKit.White, TextAnchor.MiddleCenter, UIKit.TitleFont);
            UIKit.Place(logo.rectTransform, new Vector2(0.5f, 0.55f), new Vector2(900, 100));
            var loading = UIKit.Label(loadingRoot.transform, "LOADING", 26, UIKit.Accent, TextAnchor.MiddleCenter, UIKit.BoldFont);
            UIKit.Place(loading.rectTransform, new Vector2(0.5f, 0.46f), new Vector2(600, 40));
            var barBg = UIKit.Image(loadingRoot.transform, "Bar", new Color(1, 1, 1, 0.1f), UIKit.Rounded);
            UIKit.Place(barBg.rectTransform, new Vector2(0.5f, 0.41f), new Vector2(700, 8));
            progressFill = UIKit.Image(barBg.transform, "Fill", UIKit.Accent, UIKit.Rounded);
            progressFill.type = Image.Type.Filled;
            progressFill.fillMethod = Image.FillMethod.Horizontal;
            UIKit.Stretch(progressFill.rectTransform);
            tipText = UIKit.Label(loadingRoot.transform, "", 26, UIKit.Muted, TextAnchor.MiddleCenter, UIKit.BodyFont);
            UIKit.Place(tipText.rectTransform, new Vector2(0.5f, 0.12f), new Vector2(1400, 60));
            loadingRoot.SetActive(false);
        }

        public IEnumerator FadeOut(float t) => FadeTo(1f, t);
        public IEnumerator FadeIn(float t) => FadeTo(0f, t);

        public IEnumerator FadeTo(float target, float duration)
        {
            group.blocksRaycasts = true;
            float start = group.alpha;
            for (float e = 0; e < duration; e += Time.unscaledDeltaTime)
            {
                group.alpha = Mathf.Lerp(start, target, Mathf.SmoothStep(0, 1, e / duration));
                yield return null;
            }
            group.alpha = target;
            group.blocksRaycasts = target > 0.01f;
        }

        public void SetInstant(float alpha)
        {
            group.alpha = alpha;
            group.blocksRaycasts = alpha > 0.01f;
        }

        public void ShowLoading(bool show, string tip)
        {
            loadingRoot.SetActive(show);
            if (tip != null) tipText.text = "TIP  ·  " + tip;
            progressFill.fillAmount = 0;
        }

        public void SetProgress(float p) => progressFill.fillAmount = Mathf.Clamp01(p);
    }

    /// <summary>Optional FPS readout (Settings > Graphics > Show FPS).</summary>
    public class FpsCounter : MonoBehaviour
    {
        Text label;
        float acc; int frames; float timer;

        void Start()
        {
            var canvas = UIKit.CreateCanvas("FpsCanvas", 990, transform);
            canvas.GetComponent<GraphicRaycaster>().enabled = false;
            label = UIKit.Label(canvas.transform, "", 22, new Color(0.6f, 1f, 0.6f), TextAnchor.UpperLeft, UIKit.BoldFont);
            UIKit.Anchor(label.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(12, -8), new Vector2(200, 30), new Vector2(0, 1));
        }

        void Update()
        {
            bool show = SettingsManager.Current.showFps;
            if (label.enabled != show) label.enabled = show;
            if (!show) return;
            acc += Time.unscaledDeltaTime; frames++; timer += Time.unscaledDeltaTime;
            if (timer > 0.5f)
            {
                label.text = $"{frames / acc:0} FPS";
                acc = 0; frames = 0; timer = 0;
            }
        }
    }
}
