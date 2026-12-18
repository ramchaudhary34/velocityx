using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace VelocityX
{
    /// <summary>
    /// In-race interface: speedometer, position, laps, timers, minimap, touch
    /// controls, countdown, cinematic letterbox, pause menu and results.
    /// </summary>
    public class RaceHUD : MonoBehaviour
    {
        RaceManager rm;
        Canvas canvas;
        RectTransform hudRoot, controlsRoot;
        CanvasGroup hudGroup;
        Text speedText, unitText, gearText, posText, posOfText, lapText, timeText, bestText, countdownText, wrongWay, notifyTitle, notifySub, freeRoamText;
        Image rpmFill, rpmRed, nitroBar, nitroTouch;
        RectTransform notify, leaderboard;
        Text[] boardRows;
        RawImage minimap;
        Rect mapRect;
        readonly List<Image> mapDots = new List<Image>();
        Image letterTop, letterBottom;
        RectTransform titleCard;
        RectTransform infoPanel;
        Text titleText, subtitleText, skipText;
        UIScreen pauseScreen, resultsScreen;
        SettingsPanel settings;
        float notifyTimer, countdownTimer;
        bool cinematic;

        public void Init(RaceManager manager)
        {
            rm = manager;
            canvas = UIKit.CreateCanvas("RaceHUD", 10, transform);
            hudRoot = UIKit.Rect(canvas.transform, "HUD");
            UIKit.Stretch(hudRoot);
            hudGroup = hudRoot.gameObject.AddComponent<CanvasGroup>();
            BuildTopLeft();
            BuildSpeedo();
            BuildTopRight();
            BuildCenter();
            BuildCinematicOverlay();
            pauseScreen = BuildPause();
            resultsScreen = UIScreen.Create(canvas.transform, "Results");
            settings = SettingsPanel.Create(canvas.transform, () => pauseScreen.Show(true));
            RebuildControls();
        }

        // -------------------------------------------------------------- layout

        void BuildTopLeft()
        {
            var panel = UIKit.Image(hudRoot, "RaceInfo", new Color(0.03f, 0.04f, 0.06f, 0.6f), UIKit.Rounded);
            UIKit.Anchor(panel.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(40, -36), new Vector2(380, 190), new Vector2(0, 1));
            posText = UIKit.Label(panel.transform, "1", 110, UIKit.White, TextAnchor.UpperLeft, UIKit.TitleFont);
            UIKit.Anchor(posText.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(24, 2), new Vector2(120, 130), new Vector2(0, 1));
            posOfText = UIKit.Label(panel.transform, "/6", 40, UIKit.Muted, TextAnchor.UpperLeft, UIKit.BoldFont);
            UIKit.Anchor(posOfText.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(110, -22), new Vector2(100, 50), new Vector2(0, 1));
            lapText = UIKit.Label(panel.transform, "LAP 1/3", 34, UIKit.Accent, TextAnchor.UpperLeft, UIKit.BoldFont);
            UIKit.Anchor(lapText.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(200, -20), new Vector2(200, 40), new Vector2(0, 1));
            timeText = UIKit.Label(panel.transform, "0:00.000", 34, UIKit.White, TextAnchor.UpperLeft, UIKit.BoldFont);
            UIKit.Anchor(timeText.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(200, -62), new Vector2(200, 40), new Vector2(0, 1));
            bestText = UIKit.Label(panel.transform, "BEST --:--.---", 24, UIKit.Muted, TextAnchor.UpperLeft, UIKit.BoldFont);
            UIKit.Anchor(bestText.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(200, -104), new Vector2(200, 30), new Vector2(0, 1));
            freeRoamText = UIKit.Label(panel.transform, "", 30, UIKit.White, TextAnchor.UpperLeft, UIKit.BoldFont);
            UIKit.Anchor(freeRoamText.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(24, -24), new Vector2(340, 150), new Vector2(0, 1));

            leaderboard = UIKit.Rect(hudRoot, "Leaderboard");
            UIKit.Anchor(leaderboard, new Vector2(0, 1), new Vector2(0, 1), new Vector2(40, -240), new Vector2(300, 300), new Vector2(0, 1));
            boardRows = new Text[8];
            for (int i = 0; i < 8; i++)
            {
                var t = UIKit.Label(leaderboard, "", 24, UIKit.White, TextAnchor.MiddleLeft, UIKit.BoldFont);
                UIKit.Anchor(t.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -i * 32), new Vector2(300, 32), new Vector2(0, 1));
                t.supportRichText = true;
                UIKit.AddShadow(t);
                boardRows[i] = t;
            }
        }

        void BuildSpeedo()
        {
            var root = UIKit.Rect(hudRoot, "Speedo");
            UIKit.Anchor(root, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 20), new Vector2(300, 300), new Vector2(0.5f, 0));
            var bg = UIKit.Image(root, "Bg", new Color(0.02f, 0.03f, 0.05f, 0.55f), UIKit.Circle);
            UIKit.Stretch(bg.rectTransform, 20);
            var track = UIKit.Image(root, "Track", new Color(1, 1, 1, 0.1f), UIKit.Ring);
            UIKit.Stretch(track.rectTransform);
            track.type = Image.Type.Filled; track.fillMethod = Image.FillMethod.Radial360; track.fillOrigin = (int)Image.Origin360.Bottom;
            track.fillAmount = 0.75f; track.rectTransform.localRotation = Quaternion.Euler(0, 0, -45);
            rpmRed = UIKit.Image(root, "Redline", new Color(1, 0.15f, 0.1f, 0.5f), UIKit.Ring);
            UIKit.Stretch(rpmRed.rectTransform);
            rpmRed.type = Image.Type.Filled; rpmRed.fillMethod = Image.FillMethod.Radial360; rpmRed.fillOrigin = (int)Image.Origin360.Bottom;
            rpmRed.fillClockwise = false; rpmRed.fillAmount = 0.1f; rpmRed.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            rpmFill = UIKit.Image(root, "Rpm", UIKit.Accent2, UIKit.Ring);
            UIKit.Stretch(rpmFill.rectTransform);
            rpmFill.type = Image.Type.Filled; rpmFill.fillMethod = Image.FillMethod.Radial360; rpmFill.fillOrigin = (int)Image.Origin360.Bottom;
            rpmFill.fillClockwise = true; rpmFill.rectTransform.localRotation = Quaternion.Euler(0, 0, -45);
            speedText = UIKit.Label(root, "0", 92, UIKit.White, TextAnchor.MiddleCenter, UIKit.TitleFont);
            UIKit.Place(speedText.rectTransform, new Vector2(0.5f, 0.55f), new Vector2(260, 110));
            unitText = UIKit.Label(root, "KM/H", 24, UIKit.Muted, TextAnchor.MiddleCenter, UIKit.BoldFont);
            UIKit.Place(unitText.rectTransform, new Vector2(0.5f, 0.36f), new Vector2(200, 30));
            gearText = UIKit.Label(root, "1", 46, UIKit.Accent, TextAnchor.MiddleCenter, UIKit.TitleFont);
            UIKit.Place(gearText.rectTransform, new Vector2(0.5f, 0.17f), new Vector2(100, 60));
            var nbg = UIKit.Image(root, "NitroBg", new Color(1, 1, 1, 0.12f), UIKit.RoundedSmall);
            UIKit.Anchor(nbg.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, -6), new Vector2(200, 10), new Vector2(0.5f, 0));
            nitroBar = UIKit.Image(nbg.transform, "Nitro", UIKit.Accent2, UIKit.RoundedSmall);
            UIKit.Stretch(nitroBar.rectTransform);
            nitroBar.type = Image.Type.Filled; nitroBar.fillMethod = Image.FillMethod.Horizontal;
        }

        void BuildTopRight()
        {
            var pause = UIKit.Button(hudRoot, "II", () => rm.TogglePause(), UIKit.ButtonStyle.Icon, 34);
            UIKit.Anchor((RectTransform)pause.transform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-36, -36), new Vector2(96, 96), new Vector2(1, 1));
            var cam = UIKit.Button(hudRoot, "CAM", () => rm.CycleCamera(), UIKit.ButtonStyle.Icon, 26);
            UIKit.Anchor((RectTransform)cam.transform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-146, -36), new Vector2(96, 96), new Vector2(1, 1));
            var reset = UIKit.Button(hudRoot, "RESET", () => rm.ResetPlayer(), UIKit.ButtonStyle.Icon, 22);
            UIKit.Anchor((RectTransform)reset.transform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-256, -36), new Vector2(96, 96), new Vector2(1, 1));

            var mapBg = UIKit.Image(hudRoot, "Minimap", new Color(0.02f, 0.03f, 0.05f, 0.55f), UIKit.Rounded);
            UIKit.Anchor(mapBg.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-36, -150), new Vector2(280, 280), new Vector2(1, 1));
            minimap = new GameObject("Track", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            minimap.transform.SetParent(mapBg.transform, false);
            UIKit.Stretch(minimap.rectTransform, 14);
            minimap.texture = rm.track.MakeMinimap(256, out mapRect);
            minimap.color = new Color(1, 1, 1, 0.75f);
            minimap.raycastTarget = false;
            foreach (var r in rm.racers)
            {
                var dot = UIKit.Image(minimap.transform, "Dot", r.isPlayer ? UIKit.Accent : r.color, UIKit.Circle);
                dot.rectTransform.sizeDelta = r.isPlayer ? new Vector2(22, 22) : new Vector2(14, 14);
                if (!r.isPlayer) dot.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.6f);
                mapDots.Add(dot);
            }
            mapDots[0].transform.SetAsLastSibling();
        }

        void BuildCenter()
        {
            countdownText = UIKit.Label(canvas.transform, "", 260, UIKit.White, TextAnchor.MiddleCenter, UIKit.TitleFont);
            UIKit.Place(countdownText.rectTransform, new Vector2(0.5f, 0.58f), new Vector2(900, 320));
            UIKit.AddShadow(countdownText, 0.5f, 6);

            wrongWay = UIKit.Label(hudRoot, "WRONG WAY", 72, new Color(1, 0.2f, 0.15f), TextAnchor.MiddleCenter, UIKit.TitleFont);
            UIKit.Place(wrongWay.rectTransform, new Vector2(0.5f, 0.7f), new Vector2(900, 100));
            wrongWay.enabled = false;

            notify = UIKit.Rect(hudRoot, "Notify");
            UIKit.Anchor(notify, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -60), new Vector2(900, 120), new Vector2(0.5f, 1));
            notifyTitle = UIKit.Label(notify, "", 54, UIKit.White, TextAnchor.UpperCenter, UIKit.TitleFont);
            UIKit.Anchor(notifyTitle.rectTransform, new Vector2(0, 1), new Vector2(1, 1), Vector2.zero, new Vector2(0, 70), new Vector2(0.5f, 1));
            UIKit.AddShadow(notifyTitle);
            notifySub = UIKit.Label(notify, "", 30, UIKit.Accent2, TextAnchor.UpperCenter, UIKit.BoldFont);
            UIKit.Anchor(notifySub.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -70), new Vector2(0, 40), new Vector2(0.5f, 1));
            UIKit.AddShadow(notifySub);
            notify.gameObject.SetActive(false);
        }

        void BuildCinematicOverlay()
        {
            letterTop = UIKit.Image(canvas.transform, "LetterTop", Color.black);
            UIKit.Anchor(letterTop.rectTransform, new Vector2(0, 1), new Vector2(1, 1), Vector2.zero, new Vector2(0, 0), new Vector2(0.5f, 1));
            letterBottom = UIKit.Image(canvas.transform, "LetterBottom", Color.black);
            UIKit.Anchor(letterBottom.rectTransform, new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, 0), new Vector2(0.5f, 0));

            titleCard = UIKit.Rect(canvas.transform, "TitleCard");
            UIKit.Anchor(titleCard, new Vector2(0, 0), new Vector2(0, 0), new Vector2(110, 190), new Vector2(1400, 200), new Vector2(0, 0));
            var bar = UIKit.Image(titleCard, "Bar", UIKit.Accent);
            UIKit.Anchor(bar.rectTransform, new Vector2(0, 0), new Vector2(0, 1), new Vector2(0, 0), new Vector2(8, -40), new Vector2(0, 0.5f));
            titleText = UIKit.Label(titleCard, "", 84, UIKit.White, TextAnchor.LowerLeft, UIKit.TitleFont);
            UIKit.Anchor(titleText.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(34, 0), new Vector2(-34, 0), new Vector2(0, 0));
            UIKit.AddShadow(titleText, 0.6f, 3);
            subtitleText = UIKit.Label(titleCard, "", 32, UIKit.Accent2, TextAnchor.UpperLeft, UIKit.BoldFont);
            UIKit.Anchor(subtitleText.rectTransform, new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(38, -6), new Vector2(-38, 0), new Vector2(0, 1));
            UIKit.AddShadow(subtitleText);
            titleCard.gameObject.AddComponent<CanvasGroup>().alpha = 0;

            skipText = UIKit.Label(canvas.transform, "TAP TO SKIP", 24, new Color(1, 1, 1, 0.55f), TextAnchor.MiddleRight, UIKit.BoldFont);
            UIKit.Anchor(skipText.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-50, 36), new Vector2(400, 40), new Vector2(1, 0));
            skipText.enabled = false;
        }

        public void RebuildControls()
        {
            if (controlsRoot != null) Destroy(controlsRoot.gameObject);
            var s = SettingsManager.Current;
            bool show = s.touchControls == 1 || (s.touchControls == 0 && (Application.isMobilePlatform || Touchscreen.current != null));
            if (!show) { controlsRoot = null; nitroTouch = null; return; }
            controlsRoot = TouchControlsBuilder.Build(hudRoot, s, out nitroTouch);
            controlsRoot.SetAsFirstSibling();
            // Lift the speedometer above the pedals on touch layouts.
        }

        // -------------------------------------------------------------- per frame

        void Update()
        {
            if (rm == null || rm.Player == null) return;
            var s = SettingsManager.Current;
            var car = rm.Player.car;
            hudGroup.alpha = Mathf.MoveTowards(hudGroup.alpha, cinematic || rm.State == RaceState.Finished ? 0f : 1f, Time.unscaledDeltaTime * 3f);
            hudGroup.blocksRaycasts = !cinematic;

            float speed = Mathf.Abs(car.ForwardSpeed) * SettingsManager.SpeedFactor;
            speedText.text = speed.ToString("0");
            unitText.text = SettingsManager.SpeedUnit;
            gearText.text = car.Reversing ? "R" : car.SpeedKmh < 1 && car.Throttle < 0.05f ? "N" : car.Gear.ToString();
            float rpm01 = Mathf.InverseLerp(0, car.Data.redlineRpm, car.Rpm);
            rpmFill.fillAmount = rpm01 * 0.75f;
            rpmFill.color = rpm01 > 0.9f ? new Color(1, 0.25f, 0.15f) : UIKit.Accent2;
            nitroBar.fillAmount = car.Nitro;
            nitroBar.color = car.NitroActive ? Color.white : UIKit.Accent2;
            if (nitroTouch != null) nitroTouch.fillAmount = car.Nitro;

            bool freeRoam = rm.Config.mode == RaceMode.FreeRoam;
            freeRoamText.enabled = freeRoam;
            posText.enabled = posOfText.enabled = lapText.enabled = timeText.enabled = bestText.enabled = !freeRoam;
            if (freeRoam)
            {
                var p = GameManager.Instance.Profile;
                freeRoamText.text = $"FREE ROAM\n<size=24><color=#A0A8B8>TOP SPEED</color>  {p.topSpeedKmh * (s.useMph ? 0.621f : 1f):0} {SettingsManager.SpeedUnit}</size>";
                freeRoamText.supportRichText = true;
            }
            else
            {
                bool tt = rm.Config.mode == RaceMode.TimeTrial;
                posText.enabled = posOfText.enabled = !tt;
                posText.text = rm.Player.position.ToString();
                posOfText.text = "/" + rm.racers.Count;
                int lap = Mathf.Clamp(rm.Player.laps + 1, 1, rm.TotalLaps);
                lapText.text = $"LAP {lap}/{rm.TotalLaps}";
                float lapTime = rm.State == RaceState.Racing ? Time.time - rm.Player.lapStart : 0;
                timeText.text = UIKit.FormatTime(tt ? rm.RaceTime : lapTime);
                if (tt) lapText.rectTransform.anchoredPosition = new Vector2(24, -20);
                if (tt) timeText.rectTransform.anchoredPosition = new Vector2(24, -62);
                if (tt) bestText.rectTransform.anchoredPosition = new Vector2(24, -104);
                float best = rm.Player.bestLap;
                bestText.text = "BEST LAP " + UIKit.FormatTime(best);
            }

            // Leaderboard
            leaderboard.gameObject.SetActive(!freeRoam && rm.racers.Count > 1 && s.showMinimap);
            if (leaderboard.gameObject.activeSelf)
            {
                var order = new List<Racer>(rm.racers);
                order.Sort((a, b) => a.position.CompareTo(b.position));
                for (int i = 0; i < boardRows.Length; i++)
                {
                    if (i >= order.Count) { boardRows[i].text = ""; continue; }
                    var r = order[i];
                    string col = r.isPlayer ? "#FF4521" : "#FFFFFF";
                    boardRows[i].text = $"<color=#A0A8B8>{i + 1}</color>  <color={col}>{r.name}</color>";
                }
            }

            // Minimap
            minimap.transform.parent.gameObject.SetActive(s.showMinimap);
            if (s.showMinimap)
            {
                var rt = minimap.rectTransform.rect;
                for (int i = 0; i < rm.racers.Count && i < mapDots.Count; i++)
                {
                    Vector3 p = rm.racers[i].car.transform.position;
                    float u = (p.x - mapRect.x) / mapRect.width, v = (p.z - mapRect.y) / mapRect.height;
                    mapDots[i].rectTransform.anchorMin = mapDots[i].rectTransform.anchorMax = new Vector2(u, v);
                    mapDots[i].rectTransform.anchoredPosition = Vector2.zero;
                }
            }

            // Notifications & countdown
            if (notifyTimer > 0)
            {
                notifyTimer -= Time.unscaledDeltaTime;
                if (notifyTimer <= 0) notify.gameObject.SetActive(false);
            }
            if (countdownTimer > 0)
            {
                countdownTimer -= Time.unscaledDeltaTime;
                float t = 1f - countdownTimer;
                countdownText.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.6f, 1f, Mathf.Clamp01(t * 5f));
                var c = countdownText.color; c.a = Mathf.Clamp01(countdownTimer * 3f); countdownText.color = c;
                if (countdownTimer <= 0) countdownText.text = "";
            }

            // Letterbox
            float target = cinematic ? 130 : 0;
            float h = Mathf.Lerp(letterTop.rectTransform.sizeDelta.y, target, Time.unscaledDeltaTime * 4f);
            letterTop.rectTransform.sizeDelta = new Vector2(0, h);
            letterBottom.rectTransform.sizeDelta = new Vector2(0, h);
        }

        // -------------------------------------------------------------- events

        public void Notify(string title, string sub, float seconds)
        {
            notify.gameObject.SetActive(true);
            notifyTitle.text = title;
            notifySub.text = sub ?? "";
            notifyTimer = seconds;
        }

        public void ShowCountdown(string text, Color color)
        {
            countdownText.text = text;
            countdownText.color = color;
            countdownTimer = 1f;
        }

        public void SetWrongWay(bool on) => wrongWay.enabled = on && Mathf.Repeat(Time.time, 0.8f) < 0.55f;

        public void SetCinematic(bool on)
        {
            cinematic = on;
            skipText.enabled = on;
        }

        public void ShowTitleCard(string title, string sub, float seconds)
        {
            titleText.text = title;
            subtitleText.text = sub ?? "";
            StopCoroutine(nameof(TitleRoutine));
            StartCoroutine(TitleRoutine(seconds));
        }

        /// <summary>Race-preparation panel: label/value rows shown during the grid flyover.</summary>
        public void ShowRaceInfo(string heading, (string label, string value)[] rows, float seconds)
        {
            if (infoPanel != null) Destroy(infoPanel.gameObject);
            infoPanel = UIKit.Rect(canvas.transform, "RaceInfo");
            float h = 96 + rows.Length * 58;
            UIKit.Anchor(infoPanel, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-70, 40), new Vector2(560, h), new Vector2(1, 0.5f));
            var bg = UIKit.Image(infoPanel, "Bg", new Color(0.02f, 0.025f, 0.035f, 0.78f), UIKit.Rounded);
            UIKit.Stretch(bg.rectTransform);
            var accent = UIKit.Image(infoPanel, "Accent", UIKit.Accent, UIKit.RoundedSmall);
            UIKit.Anchor(accent.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 0), new Vector2(0, 6), new Vector2(0.5f, 1));
            var head = UIKit.Label(infoPanel, heading, 30, UIKit.Accent, TextAnchor.MiddleLeft, UIKit.BoldFont);
            UIKit.Anchor(head.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(34, -48), new Vector2(-68, 50), new Vector2(0, 0.5f));
            for (int i = 0; i < rows.Length; i++)
            {
                float y = -106 - i * 58;
                var l = UIKit.Label(infoPanel, rows[i].label, 24, UIKit.Muted, TextAnchor.MiddleLeft, UIKit.BoldFont);
                UIKit.Anchor(l.rectTransform, new Vector2(0, 1), new Vector2(0.45f, 1), new Vector2(34, y), new Vector2(0, 50), new Vector2(0, 0.5f));
                var v = UIKit.Label(infoPanel, rows[i].value, 28, UIKit.White, TextAnchor.MiddleRight, UIKit.BoldFont);
                UIKit.Anchor(v.rectTransform, new Vector2(0.35f, 1), new Vector2(1, 1), new Vector2(-34, y), new Vector2(0, 50), new Vector2(1, 0.5f));
                if (i < rows.Length - 1)
                {
                    var sep = UIKit.Image(infoPanel, "Sep", new Color(1, 1, 1, 0.07f));
                    UIKit.Anchor(sep.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, y - 29), new Vector2(-68, 2), new Vector2(0.5f, 0.5f));
                }
            }
            infoPanel.gameObject.AddComponent<CanvasGroup>().alpha = 0;
            StartCoroutine(InfoRoutine(infoPanel, seconds));
        }

        IEnumerator InfoRoutine(RectTransform panel, float seconds)
        {
            var g = panel.GetComponent<CanvasGroup>();
            for (float e = 0; e < seconds && panel != null; e += Time.deltaTime)
            {
                g.alpha = Mathf.Clamp01(e / 0.5f) * Mathf.Clamp01((seconds - e) / 0.5f);
                panel.anchoredPosition = new Vector2(-70 + (1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01(e / 0.7f))) * 80, 40);
                yield return null;
            }
            if (panel != null) Destroy(panel.gameObject);
        }

        public void HideRaceInfo() { if (infoPanel != null) Destroy(infoPanel.gameObject); }

        public void HideTitleCard() => titleCard.GetComponent<CanvasGroup>().alpha = 0;

        IEnumerator TitleRoutine(float seconds)
        {
            var g = titleCard.GetComponent<CanvasGroup>();
            for (float e = 0; e < seconds; e += Time.deltaTime)
            {
                float a = Mathf.Clamp01(e / 0.5f) * Mathf.Clamp01((seconds - e) / 0.5f);
                g.alpha = a;
                titleCard.anchoredPosition = new Vector2(110 + (1 - Mathf.Clamp01(e / 0.6f)) * -60, 190);
                yield return null;
            }
            g.alpha = 0;
        }

        public void ShowFinish(int position)
        {
            string text = rm.Config.mode == RaceMode.TimeTrial ? "FINISH" : position == 1 ? "VICTORY!" : $"FINISHED P{position}";
            ShowCountdown(text, position == 1 ? UIKit.Gold : UIKit.White);
            countdownText.fontSize = 140;
            countdownTimer = 3f;
        }

        // -------------------------------------------------------------- pause

        UIScreen BuildPause()
        {
            var screen = UIScreen.Create(canvas.transform, "Pause");
            var dim = UIKit.Image(screen.transform, "Dim", new Color(0, 0, 0, 0.6f));
            UIKit.Stretch(dim.rectTransform);
            dim.raycastTarget = true;
            var title = UIKit.Label(screen.transform, "PAUSED", 90, UIKit.White, TextAnchor.MiddleCenter, UIKit.TitleFont);
            UIKit.Place(title.rectTransform, new Vector2(0.5f, 0.78f), new Vector2(900, 120));
            string[] labels = { "RESUME", "RESTART", "SETTINGS", "QUIT TO MENU" };
            System.Action[] actions =
            {
                () => rm.TogglePause(),
                () => rm.Restart(),
                () => { pauseScreen.Show(false); settings.Show(true); },
                () => rm.QuitToMenu(),
            };
            for (int i = 0; i < labels.Length; i++)
            {
                var b = UIKit.Button(screen.transform, labels[i], actions[i], i == 0 ? UIKit.ButtonStyle.Primary : UIKit.ButtonStyle.Secondary, 34);
                UIKit.Place((RectTransform)b.transform, new Vector2(0.5f, 0.6f - i * 0.11f), new Vector2(520, 92));
            }
            return screen;
        }

        public void ShowPause(bool on)
        {
            if (!on) settings.Show(false);
            pauseScreen.Show(on);
        }

        // -------------------------------------------------------------- results

        public void ShowResults(List<Racer> order, Racer player, RaceManager.Reward reward)
        {
            var root = resultsScreen.transform;
            var dim = UIKit.Image(root, "Dim", new Color(0.01f, 0.015f, 0.025f, 0.78f));
            UIKit.Stretch(dim.rectTransform);
            dim.raycastTarget = true;

            bool tt = rm.Config.mode == RaceMode.TimeTrial;
            int pos = order.IndexOf(player) + 1;
            string head = tt ? (string.IsNullOrEmpty(reward.medal) ? "TIME TRIAL COMPLETE" : reward.medal + " MEDAL") : pos == 1 ? "VICTORY" : $"P{pos}  FINISH";
            var title = UIKit.Label(root, head, 96, pos == 1 || reward.medal == "GOLD" ? UIKit.Gold : UIKit.White, TextAnchor.MiddleLeft, UIKit.TitleFont);
            UIKit.Anchor(title.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(120, -80), new Vector2(1400, 130), new Vector2(0, 1));
            var sub = UIKit.Label(root, $"{rm.track.trackName}  ·  {rm.Config.laps} LAPS  ·  {RaceConfig.DifficultyNames[rm.Config.difficulty]}", 30, UIKit.Accent2, TextAnchor.MiddleLeft, UIKit.BoldFont);
            UIKit.Anchor(sub.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(124, -205), new Vector2(1400, 40), new Vector2(0, 1));

            // Standings table
            var table = UIKit.Image(root, "Table", UIKit.Panel, UIKit.Rounded);
            UIKit.Anchor(table.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(110, -40), new Vector2(980, 600), new Vector2(0, 0.5f));
            for (int i = 0; i < order.Count; i++)
            {
                var r = order[i];
                var row = UIKit.Image(table.transform, "Row", r.isPlayer ? new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.25f) : new Color(1, 1, 1, i % 2 == 0 ? 0.04f : 0f), UIKit.RoundedSmall);
                UIKit.Anchor(row.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -24 - i * 68), new Vector2(-40, 60), new Vector2(0.5f, 1));
                var p = UIKit.Label(row.transform, (i + 1).ToString(), 36, i == 0 ? UIKit.Gold : UIKit.White, TextAnchor.MiddleLeft, UIKit.TitleFont);
                UIKit.Anchor(p.rectTransform, new Vector2(0, 0), new Vector2(0, 1), new Vector2(24, 0), new Vector2(80, 0), new Vector2(0, 0.5f));
                var swatch = UIKit.Image(row.transform, "Color", r.isPlayer ? UIKit.Accent : r.color, UIKit.RoundedSmall);
                UIKit.Anchor(swatch.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(100, 0), new Vector2(8, 34), new Vector2(0, 0.5f));
                var n = UIKit.Label(row.transform, r.name + "   <size=22><color=#A0A8B8>" + r.car.Data.displayName.ToUpperInvariant() + "</color></size>", 32, UIKit.White, TextAnchor.MiddleLeft, UIKit.BoldFont);
                n.supportRichText = true;
                UIKit.Anchor(n.rectTransform, new Vector2(0, 0), new Vector2(1, 1), new Vector2(130, 0), new Vector2(-400, 0), new Vector2(0, 0.5f));
                var t = UIKit.Label(row.transform, (r.finished ? "" : "~") + UIKit.FormatTime(r.finishTime), 32, UIKit.White, TextAnchor.MiddleRight, UIKit.BoldFont);
                UIKit.Anchor(t.rectTransform, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-30, 0), new Vector2(300, 0), new Vector2(1, 0.5f));
            }

            // Rewards
            var rewards = UIKit.Image(root, "Rewards", UIKit.Panel, UIKit.Rounded);
            UIKit.Anchor(rewards.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-110, -40), new Vector2(620, 600), new Vector2(1, 0.5f));
            var rt = UIKit.Label(rewards.transform, "REWARDS", 30, UIKit.Accent, TextAnchor.UpperLeft, UIKit.BoldFont);
            UIKit.Anchor(rt.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -30), new Vector2(-80, 40), new Vector2(0, 1));
            var cr = UIKit.Label(rewards.transform, "+" + UIKit.Credits(reward.credits), 64, UIKit.Gold, TextAnchor.UpperLeft, UIKit.TitleFont);
            UIKit.Anchor(cr.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -80), new Vector2(-80, 80), new Vector2(0, 1));
            var lines = new List<string> { $"+{reward.xp} XP" };
            if (reward.levelsGained > 0) lines.Add($"LEVEL UP!  NOW LEVEL {GameManager.Instance.Profile.level}");
            lines.Add($"BEST LAP  {UIKit.FormatTime(player.bestLap)}");
            if (reward.newRecord) lines.Add("NEW PERSONAL RECORD!");
            foreach (var a in reward.achievements) lines.Add("ACHIEVEMENT: " + a + "  (+1,000 CR)");
            var info = UIKit.Wrapped(rewards.transform, string.Join("\n", lines), 32, UIKit.White);
            UIKit.Anchor(info.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -190), new Vector2(-80, 300), new Vector2(0, 1));
            info.font = UIKit.BoldFont;
            info.lineSpacing = 1.2f;

            var again = UIKit.Button(root, "RACE AGAIN", () => rm.Restart(), UIKit.ButtonStyle.Primary, 32);
            UIKit.Anchor((RectTransform)again.transform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-110, 60), new Vector2(360, 90), new Vector2(1, 0));
            var menu = UIKit.Button(root, "MAIN MENU", () => rm.QuitToMenu(), UIKit.ButtonStyle.Secondary, 32);
            UIKit.Anchor((RectTransform)menu.transform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-490, 60), new Vector2(340, 90), new Vector2(1, 0));

            AudioManager.Instance.Play(reward.levelsGained > 0 || pos == 1 ? Sfx.Purchase : Sfx.Notify);
            resultsScreen.Show(true);
        }
    }
}
