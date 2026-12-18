using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace VelocityX
{
    /// <summary>
    /// Main menu scene: intro film, title screen, main menu, race setup,
    /// garage (car select, paint, wheels, body, upgrades), profile and settings.
    /// </summary>
    public class MenuController : MonoBehaviour
    {
        public Showroom showroom;

        GameManager gm;
        Canvas canvas;
        UIScreen title, main, setup, garage, profile;
        SettingsPanel settings;
        Text creditsText, levelText, carNameText, carInfoText;
        RectTransform topBar;
        IntroCinematic intro;
        bool inTitle;

        // Garage state
        int garageIndex;
        int garageTab;
        RectTransform garageTabContent;
        Text gName, gMaker, gPrice;
        Button gAction;
        StatBar[] gStats;
        readonly List<ButtonFx> gTabButtons = new List<ButtonFx>();

        // Race setup
        RaceConfig config;
        readonly List<ButtonFx> modeButtons = new List<ButtonFx>();
        RectTransform setupOptions;
        Text setupReward;

        static readonly Color[] Paints =
        {
            new Color(0.78f, 0.03f, 0.02f), new Color(1f, 0.35f, 0.02f), new Color(1f, 0.78f, 0.05f), new Color(0.55f, 0.85f, 0.1f),
            new Color(0.05f, 0.55f, 0.25f), new Color(0.02f, 0.6f, 0.75f), new Color(0.05f, 0.22f, 0.75f), new Color(0.02f, 0.06f, 0.25f),
            new Color(0.45f, 0.08f, 0.7f), new Color(0.9f, 0.2f, 0.55f), new Color(0.95f, 0.95f, 0.96f), new Color(0.62f, 0.64f, 0.67f),
            new Color(0.25f, 0.26f, 0.28f), new Color(0.03f, 0.03f, 0.035f), new Color(0.45f, 0.3f, 0.15f), new Color(0.75f, 0.68f, 0.5f),
        };
        static readonly Color[] RimColors =
        {
            new Color(0.78f, 0.79f, 0.82f), new Color(0.05f, 0.05f, 0.06f), new Color(0.3f, 0.31f, 0.33f), new Color(0.85f, 0.65f, 0.25f),
            new Color(0.95f, 0.95f, 0.97f), new Color(0.75f, 0.08f, 0.05f), new Color(0.1f, 0.45f, 0.85f), new Color(0.15f, 0.45f, 0.2f),
        };
        static readonly Color[] Neon =
        {
            new Color(0.1f, 0.8f, 1f), new Color(1f, 0.1f, 0.5f), new Color(0.6f, 0.2f, 1f), new Color(0.2f, 1f, 0.4f), new Color(1f, 0.5f, 0.1f), new Color(1f, 1f, 1f),
        };

        void Awake()
        {
            gm = GameManager.Ensure();
        }

        IEnumerator Start()
        {
            config = gm.PendingRace ?? new RaceConfig();
            SettingsManager.ApplyToCamera(showroom.cam, false);
            SettingsManager.ApplyToVolume(showroom.volume.profile);
            SettingsManager.Changed += OnSettingsChanged;

            showroom.ShowCar(gm.SelectedVehicle, gm.SelectedCustomization);
            BuildUI();

            bool playIntro = !gm.IntroPlayedThisSession && (SettingsManager.Current.playIntro || !gm.Profile.introSeen);
            gm.IntroPlayedThisSession = true;
            if (playIntro)
            {
                topBar.gameObject.SetActive(false);
                // The intro always features the hero car (docs/CAR_AND_MODELS_LIST.md), whichever car is selected.
                var hero = gm.Catalog.Get(PlayerProfile.HeroCar);
                if (hero != null && hero.id == PlayerProfile.HeroCar && hero != gm.SelectedVehicle)
                    showroom.ShowCar(hero, gm.Profile.GetCustomization(hero));
                intro = IntroCinematic.Create(showroom);
                yield return intro.Play();
                gm.Profile.introSeen = true;
                gm.SaveProfile();
                ShowTitle();
            }
            else
            {
                showroom.RefreshReflections();
                AudioManager.Instance.PlayMusic("menu");
                Go(main);
            }
        }

        void OnDestroy() => SettingsManager.Changed -= OnSettingsChanged;

        void OnSettingsChanged()
        {
            SettingsManager.ApplyToCamera(showroom.cam, false);
            SettingsManager.ApplyToVolume(showroom.volume.profile);
        }

        void Update()
        {
            if (inTitle && AnyPress())
            {
                inTitle = false;
                AudioManager.Ui(Sfx.Confirm);
                StartCoroutine(LeaveTitle());
            }
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame && !inTitle && intro == null)
            {
                if (settings.Visible) settings.Show(false);
                else if (!main.Visible) Go(main);
            }
            creditsText.text = UIKit.Credits(gm.Profile.credits);
            levelText.text = $"LVL {gm.Profile.level}";
        }

        static bool AnyPress()
        {
            if (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame) return true;
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) return true;
            if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame) return true;
            if (Gamepad.current != null && Gamepad.current.buttonSouth.wasPressedThisFrame) return true;
            return false;
        }

        void ShowTitle()
        {
            inTitle = true;
            title.Show(true);
        }

        IEnumerator LeaveTitle()
        {
            title.Show(false);
            if (intro != null) { yield return intro.HideLogo(); intro = null; }
            Go(main);
        }

        // ================================================================ navigation

        void Go(UIScreen screen)
        {
            foreach (var s in new[] { main, setup, garage, profile }) if (s != screen && s.Visible) s.Show(false);
            topBar.gameObject.SetActive(true);
            screen.Show(true);
            if (screen != garage && showroom.Rig != null && showroom.Rig.data != gm.SelectedVehicle) { showroom.ShowCar(gm.SelectedVehicle, gm.SelectedCustomization); }
            if (screen == main) { CamPreset(35, 8, 7.6f, 0.62f, new Vector3(-1.6f, 0)); showroom.autoRotate = true; RefreshMainCarInfo(); }
            if (screen == garage) { CamPreset(40, 10, 7.6f, 0.6f, new Vector3(-2.3f, 0)); garageIndex = gm.Catalog.IndexOf(gm.Profile.selectedCar); garageTab = 0; RefreshGarage(); }
            if (screen == setup) { CamPreset(-30, 6, 8.4f, 0.6f, new Vector3(-2.4f, 0)); RefreshSetup(); }
            if (screen == profile) CamPreset(160, 14, 8.5f, 0.6f, new Vector3(-2.4f, 0));
        }

        void CamPreset(float yaw, float pitch, float dist, float h, Vector3 offset)
        {
            showroom.yaw = yaw; showroom.pitch = pitch; showroom.distance = dist; showroom.targetHeight = h; showroom.lookOffset = offset;
        }

        // ================================================================ UI

        void BuildUI()
        {
            canvas = UIKit.CreateCanvas("MenuCanvas", 5, transform);
            var drag = UIKit.Image(canvas.transform, "OrbitArea", new Color(0, 0, 0, 0));
            UIKit.Stretch(drag.rectTransform);
            drag.raycastTarget = true;
            drag.gameObject.AddComponent<OrbitDrag>().showroom = showroom;

            // Soft gradient on the left so menu text reads well over the car
            var shade = UIKit.Image(canvas.transform, "Shade", new Color(0.01f, 0.012f, 0.02f, 0.85f), UIKit.GradientH);
            UIKit.Anchor(shade.rectTransform, new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(1100, 0), new Vector2(0, 0.5f));
            shade.rectTransform.localScale = new Vector3(-1, 1, 1);
            shade.rectTransform.pivot = new Vector2(1, 0.5f);

            BuildTopBar();
            title = BuildTitle();
            main = BuildMain();
            setup = BuildSetup();
            garage = BuildGarage();
            profile = BuildProfile();
            settings = SettingsPanel.Create(canvas.transform, null);
        }

        void BuildTopBar()
        {
            topBar = UIKit.Rect(canvas.transform, "TopBar");
            UIKit.Anchor(topBar, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-40, -36), new Vector2(560, 70), new Vector2(1, 1));
            var chip = UIKit.Image(topBar, "Credits", UIKit.Panel, UIKit.Rounded);
            UIKit.Anchor(chip.rectTransform, new Vector2(1, 0), new Vector2(1, 1), Vector2.zero, new Vector2(320, 0), new Vector2(1, 0.5f));
            creditsText = UIKit.Label(chip.transform, "", 32, UIKit.Gold, TextAnchor.MiddleCenter, UIKit.BoldFont);
            UIKit.Stretch(creditsText.rectTransform);
            var lvl = UIKit.Image(topBar, "Level", UIKit.Panel, UIKit.Rounded);
            UIKit.Anchor(lvl.rectTransform, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-335, 0), new Vector2(200, 0), new Vector2(1, 0.5f));
            levelText = UIKit.Label(lvl.transform, "", 32, UIKit.Accent2, TextAnchor.MiddleCenter, UIKit.BoldFont);
            UIKit.Stretch(levelText.rectTransform);
        }

        UIScreen BuildTitle()
        {
            var s = UIScreen.Create(canvas.transform, "Title");
            s.slide = Vector2.zero;
            var press = UIKit.Label(s.transform, "TAP TO START", 40, UIKit.White, TextAnchor.MiddleCenter, UIKit.BoldFont);
            UIKit.Place(press.rectTransform, new Vector2(0.5f, 0.16f), new Vector2(800, 60));
            press.gameObject.AddComponent<Pulse>();
            var ver = UIKit.Label(s.transform, "OFFLINE READY  ·  v" + Application.version, 22, UIKit.Muted, TextAnchor.MiddleRight, UIKit.BodyFont);
            UIKit.Anchor(ver.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-40, 30), new Vector2(600, 30), new Vector2(1, 0));
            return s;
        }

        UIScreen BuildMain()
        {
            var s = UIScreen.Create(canvas.transform, "Main");
            var logo = UIKit.Label(s.transform, "VELOCITY X", 96, UIKit.White, TextAnchor.MiddleLeft, UIKit.TitleFont);
            UIKit.Anchor(logo.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(110, -90), new Vector2(1000, 120), new Vector2(0, 0.5f));
            UIKit.AddShadow(logo, 0.5f, 4);
            var sub = UIKit.Label(s.transform, "ULTIMATE SUPERCAR  ·  OPEN WORLD", 28, UIKit.Accent, TextAnchor.MiddleLeft, UIKit.BoldFont);
            UIKit.Anchor(sub.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(116, -160), new Vector2(1000, 40), new Vector2(0, 0.5f));

            string[] labels = { "RACE", "FREE ROAM", "GARAGE", "PROFILE", "SETTINGS" };
            System.Action[] actions =
            {
                () => { config.mode = config.mode == RaceMode.FreeRoam ? RaceMode.Circuit : config.mode; Go(setup); },
                () => { config.mode = RaceMode.FreeRoam; Go(setup); },
                () => Go(garage),
                () => { Go(profile); RefreshProfile(); },
                () => settings.Show(true),
            };
            for (int i = 0; i < labels.Length; i++)
            {
                var b = UIKit.Button(s.transform, labels[i], actions[i], i == 0 ? UIKit.ButtonStyle.Primary : UIKit.ButtonStyle.Secondary, 38);
                UIKit.Anchor((RectTransform)b.transform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(110, 150 - i * 104), new Vector2(480, 88), new Vector2(0, 0.5f));
                UIKit.ButtonLabel(b).alignment = TextAnchor.MiddleLeft;
                UIKit.ButtonLabel(b).rectTransform.offsetMin = new Vector2(36, 0);
            }

            var info = UIKit.Rect(s.transform, "CarInfo");
            UIKit.Anchor(info, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-60, 60), new Vector2(800, 150), new Vector2(1, 0));
            carNameText = UIKit.Label(info, "", 64, UIKit.White, TextAnchor.LowerRight, UIKit.TitleFont);
            UIKit.Anchor(carNameText.rectTransform, new Vector2(0, 0.4f), new Vector2(1, 1), Vector2.zero, Vector2.zero, new Vector2(1, 0));
            UIKit.AddShadow(carNameText);
            carInfoText = UIKit.Label(info, "", 28, UIKit.Accent2, TextAnchor.UpperRight, UIKit.BoldFont);
            UIKit.Anchor(carInfoText.rectTransform, new Vector2(0, 0), new Vector2(1, 0.4f), Vector2.zero, Vector2.zero, new Vector2(1, 1));
            UIKit.AddShadow(carInfoText);
            return s;
        }

        void RefreshMainCarInfo()
        {
            var d = gm.SelectedVehicle;
            carNameText.text = d.displayName.ToUpperInvariant();
            carInfoText.text = $"{d.maker.ToUpperInvariant()}  ·  {d.carClass.ToString().ToUpperInvariant()}  ·  {d.topSpeedKmh:0} KM/H  ·  0-100 {d.zeroTo100:0.0}S";
        }

        Transform LeftPanel(UIScreen s, string heading, float width = 820)
        {
            var panel = UIKit.Image(s.transform, "Panel", UIKit.Panel, UIKit.Rounded);
            UIKit.Anchor(panel.rectTransform, new Vector2(0, 0), new Vector2(0, 1), new Vector2(40, 0), new Vector2(width, -80), new Vector2(0, 0.5f));
            var h = UIKit.Label(panel.transform, heading, 54, UIKit.White, TextAnchor.MiddleLeft, UIKit.TitleFont);
            UIKit.Anchor(h.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(50, -60), new Vector2(-100, 70), new Vector2(0, 0.5f));
            var bar = UIKit.Image(panel.transform, "Accent", UIKit.Accent, UIKit.RoundedSmall);
            UIKit.Anchor(bar.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(26, -60), new Vector2(8, 50), new Vector2(0, 0.5f));
            var back = UIKit.Button(s.transform, "BACK", () => { AudioManager.Ui(Sfx.Back); Go(main); }, UIKit.ButtonStyle.Secondary, 28);
            UIKit.Anchor((RectTransform)back.transform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-60, 50), new Vector2(220, 76), new Vector2(1, 0));
            return panel.transform;
        }

        // ================================================================ race setup

        UIScreen BuildSetup()
        {
            var s = UIScreen.Create(canvas.transform, "Setup");
            var panel = LeftPanel(s, "RACE SETUP", 900);
            string[] modes = { "CIRCUIT RACE", "TIME TRIAL", "FREE ROAM" };
            for (int i = 0; i < 3; i++)
            {
                int m = i;
                var b = UIKit.Button(panel, modes[i], () => { config.mode = (RaceMode)m; RefreshSetup(); }, UIKit.ButtonStyle.Secondary, 28);
                UIKit.Anchor((RectTransform)b.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(50 + i * 270, -130), new Vector2(260, 80), new Vector2(0, 1));
                modeButtons.Add(b.GetComponent<ButtonFx>());
            }
            var area = UIKit.Rect(panel, "Options");
            UIKit.Anchor(area, new Vector2(0, 0), new Vector2(1, 1), new Vector2(0, -20), new Vector2(-100, -320), new Vector2(0.5f, 0.5f));
            setupOptions = UIKit.ScrollList(area, out _);

            var start = UIKit.Button(s.transform, "START", StartRace, UIKit.ButtonStyle.Primary, 44);
            UIKit.Anchor((RectTransform)start.transform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-300, 50), new Vector2(380, 110), new Vector2(1, 0));
            setupReward = UIKit.Label(s.transform, "", 28, UIKit.Gold, TextAnchor.MiddleRight, UIKit.BoldFont);
            UIKit.Anchor(setupReward.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-60, 180), new Vector2(900, 40), new Vector2(1, 0));
            return s;
        }

        void RefreshSetup()
        {
            for (int i = 0; i < modeButtons.Count; i++) modeButtons[i].SetSelected(i == (int)config.mode);
            for (int i = setupOptions.childCount - 1; i >= 0; i--) Destroy(setupOptions.GetChild(i).gameObject);
            float w = 760;
            UIKit.SectionHeader(setupOptions, "TRACK");
            var names = new string[TrackCatalog.Tracks.Length];
            for (int k = 0; k < names.Length; k++) names[k] = TrackCatalog.Tracks[k].name.ToUpperInvariant();
            UIKit.Selector(setupOptions, "Track", names, TrackCatalog.IndexOf(config.trackScene), i =>
            {
                config.trackScene = TrackCatalog.Tracks[i].scene;
                config.trackName = TrackCatalog.Tracks[i].name.ToUpperInvariant();
                RefreshReward();
            }, w);
            UIKit.Selector(setupOptions, "Direction", new[] { "FORWARD", "REVERSE" }, config.reverse ? 1 : 0, i => { config.reverse = i == 1; RefreshReward(); }, w);
            if (config.mode != RaceMode.FreeRoam)
            {
                UIKit.Selector(setupOptions, "Laps", new[] { "1", "2", "3", "4", "5" }, config.laps - 1, i => { config.laps = i + 1; RefreshReward(); }, w);
                if (config.mode == RaceMode.Circuit)
                {
                    UIKit.Selector(setupOptions, "Opponents", new[] { "1", "2", "3", "4", "5", "6", "7" }, Mathf.Clamp(config.opponents, 1, 7) - 1, i => { config.opponents = i + 1; RefreshReward(); }, w);
                    UIKit.Selector(setupOptions, "Difficulty", RaceConfig.DifficultyNames, config.difficulty, i => { config.difficulty = i; RefreshReward(); }, w);
                }
            }
            UIKit.SectionHeader(setupOptions, "CONDITIONS");
            UIKit.Selector(setupOptions, "Time of day", new[] { "DAY", "SUNSET", "NIGHT" }, (int)config.timeOfDay, i => config.timeOfDay = (TimeOfDay)i, w);
            UIKit.Selector(setupOptions, "Weather", new[] { "CLEAR", "RAIN", "FOG" }, (int)config.weather, i => config.weather = (Weather)i, w);
            string desc = config.mode switch
            {
                RaceMode.Circuit => $"Race against AI rivals. {TrackCatalog.Tracks[TrackCatalog.IndexOf(config.trackScene)].region}.",
                RaceMode.TimeTrial => "Beat the clock. Gold, silver and bronze medals for fast times.",
                _ => "No rules. Explore the open world with civilian traffic.",
            };
            UIKit.Wrapped(setupOptions, desc, 26, UIKit.Muted).gameObject.AddComponent<LayoutElement>().preferredHeight = 80;
            RefreshReward();
        }

        void RefreshReward()
        {
            if (setupReward == null) return;
            string rec = "";
            float best = gm.Profile.GetBest(config.RecordKey + (config.mode == RaceMode.Circuit ? "_lap" : ""));
            if (best > 0) rec = $"RECORD {UIKit.FormatTime(best)}   ·   ";
            if (config.mode == RaceMode.Circuit)
            {
                float diff = 0.8f + 0.35f * config.difficulty, lapMul = 0.7f + 0.3f * config.laps;
                float fieldMul = Mathf.Lerp(0.5f, 1f, config.opponents / 7f);
                setupReward.text = rec + $"WIN UP TO {UIKit.Credits((int)(5000 * diff * lapMul * fieldMul))}";
            }
            else if (config.mode == RaceMode.TimeTrial) setupReward.text = rec + $"GOLD MEDAL {UIKit.Credits((int)(6000 * (0.7f + 0.3f * config.laps)))}";
            else setupReward.text = "EARN 120 CR PER KM DRIVEN";
        }

        void StartRace()
        {
            var entry = TrackCatalog.Tracks[TrackCatalog.IndexOf(config.trackScene)];
            config.trackScene = entry.scene;
            config.trackName = entry.name.ToUpperInvariant();
            gm.SaveProfile();
            gm.StartRace(config);
        }

        // ================================================================ garage

        UIScreen BuildGarage()
        {
            var s = UIScreen.Create(canvas.transform, "Garage");
            var panel = LeftPanel(s, "GARAGE", 860);
            var prev = UIKit.Button(panel, "<", () => StepCar(-1), UIKit.ButtonStyle.Icon, 40);
            UIKit.Anchor((RectTransform)prev.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(50, -130), new Vector2(80, 110), new Vector2(0, 1));
            var next = UIKit.Button(panel, ">", () => StepCar(1), UIKit.ButtonStyle.Icon, 40);
            UIKit.Anchor((RectTransform)next.transform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-50, -130), new Vector2(80, 110), new Vector2(1, 1));
            gName = UIKit.Label(panel, "", 50, UIKit.White, TextAnchor.MiddleCenter, UIKit.TitleFont);
            UIKit.Anchor(gName.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -150), new Vector2(-280, 60), new Vector2(0.5f, 0.5f));
            gMaker = UIKit.Label(panel, "", 26, UIKit.Accent2, TextAnchor.MiddleCenter, UIKit.BoldFont);
            UIKit.Anchor(gMaker.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -205), new Vector2(-280, 40), new Vector2(0.5f, 0.5f));

            string[] tabs = { "STATS", "PAINT", "WHEELS", "BODY", "TUNE" };
            for (int i = 0; i < tabs.Length; i++)
            {
                int t = i;
                var b = UIKit.Button(panel, tabs[i], () => { garageTab = t; RefreshGarage(); }, UIKit.ButtonStyle.Secondary, 26);
                UIKit.Anchor((RectTransform)b.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(50 + i * 152, -260), new Vector2(144, 66), new Vector2(0, 1));
                gTabButtons.Add(b.GetComponent<ButtonFx>());
            }
            var area = UIKit.Rect(panel, "TabArea");
            UIKit.Anchor(area, new Vector2(0, 0), new Vector2(1, 1), new Vector2(0, -115), new Vector2(-100, -470), new Vector2(0.5f, 0.5f));
            garageTabContent = UIKit.ScrollList(area, out _, 12);

            gPrice = UIKit.Label(s.transform, "", 34, UIKit.Gold, TextAnchor.MiddleRight, UIKit.BoldFont);
            UIKit.Anchor(gPrice.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-60, 180), new Vector2(700, 50), new Vector2(1, 0));
            gAction = UIKit.Button(s.transform, "SELECT", GarageAction, UIKit.ButtonStyle.Primary, 38);
            UIKit.Anchor((RectTransform)gAction.transform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-300, 50), new Vector2(380, 110), new Vector2(1, 0));
            return s;
        }

        VehicleData GarageCar => gm.Catalog.vehicles[garageIndex];
        CarCustomization GarageCustom => gm.Profile.GetCustomization(GarageCar);

        void StepCar(int dir)
        {
            int n = gm.Catalog.vehicles.Count;
            garageIndex = (garageIndex + dir + n) % n;
            showroom.ShowCar(GarageCar, GarageCustom);
            AudioManager.Instance.Play(Sfx.Whoosh, 0.4f, 1.4f);
            RefreshGarage();
        }

        void RefreshGarage()
        {
            var d = GarageCar;
            bool owned = gm.Profile.Owns(d.id);
            if (showroom.Rig == null || showroom.Rig.data != d) showroom.ShowCar(d, GarageCustom);
            gName.text = d.displayName.ToUpperInvariant();
            gMaker.text = $"{d.maker.ToUpperInvariant()}  ·  {d.carClass.ToString().ToUpperInvariant()} CLASS  ·  {d.drivetrain}";
            bool selected = gm.Profile.selectedCar == d.id;
            UIKit.ButtonLabel(gAction).text = !owned ? "BUY" : selected ? "SELECTED" : "SELECT";
            gAction.interactable = !(owned && selected);
            gPrice.text = owned ? (selected ? "IN USE" : "OWNED") : UIKit.Credits(d.price);
            gPrice.color = !owned && gm.Profile.credits < d.price ? new Color(1, 0.35f, 0.3f) : UIKit.Gold;
            for (int i = 0; i < gTabButtons.Count; i++) gTabButtons[i].SetSelected(i == garageTab);

            for (int i = garageTabContent.childCount - 1; i >= 0; i--) Destroy(garageTabContent.GetChild(i).gameObject);
            if (!owned && garageTab > 0) garageTab = 0;
            var c = GarageCustom;
            float w = 740;
            switch (garageTab)
            {
                case 0:
                    BuildStats(d, c, c);
                    UIKit.Wrapped(garageTabContent, d.description, 26, UIKit.Muted).gameObject.AddComponent<LayoutElement>().preferredHeight = 110;
                    if (!owned) UIKit.Wrapped(garageTabContent, "Buy this car to customise and upgrade it.", 24, UIKit.Accent2).gameObject.AddComponent<LayoutElement>().preferredHeight = 40;
                    break;
                case 1:
                    UIKit.SectionHeader(garageTabContent, "PAINT COLOUR");
                    Swatches(Paints, col => { c.paint = col; Apply(); });
                    UIKit.Selector(garageTabContent, "Finish", new[] { "GLOSS", "METALLIC", "PEARL", "MATTE", "CHROME" }, c.finish, i => { c.finish = i; Apply(); }, w);
                    UIKit.SectionHeader(garageTabContent, "RACING STRIPES");
                    UIKit.Selector(garageTabContent, "Stripes", new[] { "NONE", "TWIN", "WIDE", "SIDE" }, c.stripe, i => { c.stripe = i; Rebuild(); }, w);
                    Swatches(Paints, col => { c.stripeColor = col; Apply(); });
                    break;
                case 2:
                    UIKit.Selector(garageTabContent, "Rim design", new[] { "TWIN 5-SPOKE", "MESH", "TURBINE", "SPLIT 7" }, c.rimStyle, i => { c.rimStyle = i; Rebuild(); }, w);
                    UIKit.SectionHeader(garageTabContent, "RIM COLOUR");
                    Swatches(RimColors, col => { c.rimColor = col; Apply(); });
                    UIKit.SectionHeader(garageTabContent, "BRAKE CALIPERS");
                    Swatches(RimColors, col => { c.caliperColor = col; Apply(); });
                    break;
                case 3:
                    UIKit.Selector(garageTabContent, "Rear spoiler", new[] { "STOCK", "NONE", "LIP", "WING", "BIG WING" }, c.spoiler + 1, i => { c.spoiler = i - 1; Rebuild(); }, w);
                    UIKit.Slider(garageTabContent, "Window tint", 0, 1, c.tint, v => $"{v * 100:0}%", v => { c.tint = v; Apply(false); }, w);
                    UIKit.Selector(garageTabContent, "Neon underglow", new[] { "OFF", "ON" }, c.underglow, i => { c.underglow = i; Apply(); }, w);
                    Swatches(Neon, col => { c.underglowColor = col; c.underglow = 1; Apply(); });
                    break;
                default:
                    BuildUpgrades(d, c);
                    break;
            }
        }

        void BuildStats(VehicleData d, CarCustomization now, CarCustomization preview)
        {
            gStats = new StatBar[4];
            string[] names = { "SPEED", "ACCEL", "HANDLING", "BRAKING" };
            for (int i = 0; i < 4; i++) gStats[i] = UIKit.StatBar(garageTabContent, names[i]);
            SetStats(d, now, preview);
            var spec = UIKit.Label(garageTabContent, $"{d.topSpeedKmh:0} KM/H   ·   0-100 IN {d.zeroTo100:0.0}S   ·   {d.powerKW * 1.341f:0} HP   ·   {d.massKg:0} KG", 26, UIKit.White, TextAnchor.MiddleLeft, UIKit.BoldFont);
            spec.gameObject.AddComponent<LayoutElement>().preferredHeight = 50;
        }

        static float[] Stats(VehicleData d, CarCustomization c)
        {
            float pm = 1f + 0.07f * c.engine + 0.05f * c.turbo;
            return new[]
            {
                d.StatSpeed * Mathf.Pow(pm, 1f / 3f),
                d.StatAccel + (c.engine + c.turbo + c.transmission) * 0.22f,
                d.StatHandling + (c.tires + c.suspension) * 0.3f,
                d.StatBraking + c.brakes * 0.45f,
            };
        }

        void SetStats(VehicleData d, CarCustomization now, CarCustomization preview)
        {
            var a = Stats(d, now); var b = Stats(d, preview);
            for (int i = 0; i < 4; i++) gStats[i].Set(a[i], b[i]);
        }

        int UpgradeCost(VehicleData d, int level) => (d.carClass == CarClass.Hyper ? 12000 : d.carClass == CarClass.Super ? 7000 : 4000) * (level + 1);

        void BuildUpgrades(VehicleData d, CarCustomization c)
        {
            BuildStats(d, c, c);
            for (int u = 0; u < 6; u++)
            {
                int idx = u;
                int level = c.GetUpgrade(u);
                var row = UIKit.Image(garageTabContent, "Upgrade", UIKit.PanelLight, UIKit.Rounded);
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 84;
                var n = UIKit.Label(row.transform, CarCustomization.UpgradeNames[u], 28, UIKit.White, TextAnchor.MiddleLeft, UIKit.BoldFont);
                UIKit.Anchor(n.rectTransform, new Vector2(0, 0), new Vector2(0, 1), new Vector2(28, 0), new Vector2(240, 0), new Vector2(0, 0.5f));
                for (int p = 0; p < CarCustomization.MaxLevel; p++)
                {
                    var pip = UIKit.Image(row.transform, "Pip", p < level ? UIKit.Accent : new Color(1, 1, 1, 0.15f), UIKit.RoundedSmall);
                    UIKit.Anchor(pip.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(270 + p * 56, 0), new Vector2(48, 12), new Vector2(0, 0.5f));
                }
                bool maxed = level >= CarCustomization.MaxLevel;
                int cost = UpgradeCost(d, level);
                var b = UIKit.Button(row.transform, maxed ? "MAX" : UIKit.Credits(cost), () =>
                {
                    if (maxed) return;
                    if (gm.Profile.credits < cost) { AudioManager.Ui(Sfx.Error); return; }
                    gm.Profile.credits -= cost;
                    c.SetUpgrade(idx, level + 1);
                    if (gm.Profile.Unlock("TUNER")) { }
                    gm.SaveProfile();
                    AudioManager.Ui(Sfx.Purchase);
                    RefreshGarage();
                }, maxed ? UIKit.ButtonStyle.Ghost : UIKit.ButtonStyle.Secondary, 24);
                UIKit.Anchor((RectTransform)b.transform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-14, 0), new Vector2(220, 62), new Vector2(1, 0.5f));
                if (!maxed)
                {
                    var trig = b.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
                    var enter = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter };
                    enter.callback.AddListener(_ => { var pv = c.Clone(); pv.SetUpgrade(idx, level + 1); SetStats(d, c, pv); });
                    var exit = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerExit };
                    exit.callback.AddListener(_ => SetStats(d, c, c));
                    trig.triggers.Add(enter); trig.triggers.Add(exit);
                }
            }
        }

        void Swatches(Color[] colors, System.Action<Color> pick)
        {
            var grid = UIKit.Rect(garageTabContent, "Swatches");
            int rows = Mathf.CeilToInt(colors.Length / 8f);
            grid.gameObject.AddComponent<LayoutElement>().preferredHeight = rows * 86;
            var gl = grid.gameObject.AddComponent<GridLayoutGroup>();
            gl.cellSize = new Vector2(76, 76);
            gl.spacing = new Vector2(12, 10);
            foreach (var col in colors)
            {
                var c = col;
                var b = UIKit.Button(grid, "", () => pick(c), UIKit.ButtonStyle.Secondary);
                var img = b.GetComponent<Image>();
                img.color = c;
                b.GetComponent<ButtonFx>().baseColor = c;
                img.sprite = UIKit.Circle;
                img.type = Image.Type.Simple;
                b.gameObject.AddComponent<Outline>().effectColor = new Color(1, 1, 1, 0.35f);
            }
        }

        void Apply(bool save = true)
        {
            showroom.ApplyCustomization(GarageCustom);
            if (save) gm.SaveProfile();
        }

        void Rebuild()
        {
            showroom.ShowCar(GarageCar, GarageCustom);
            gm.SaveProfile();
        }

        void GarageAction()
        {
            var d = GarageCar;
            if (!gm.Profile.Owns(d.id))
            {
                if (gm.Profile.credits < d.price) { AudioManager.Ui(Sfx.Error); return; }
                gm.Profile.credits -= d.price;
                gm.Profile.ownedCars.Add(d.id);
                if (gm.Profile.ownedCars.Count >= 3) gm.Profile.Unlock("COLLECTOR");
                AudioManager.Ui(Sfx.Purchase);
            }
            gm.Profile.selectedCar = d.id;
            gm.SaveProfile();
            RefreshGarage();
        }

        // ================================================================ profile

        Transform profileContent;

        UIScreen BuildProfile()
        {
            var s = UIScreen.Create(canvas.transform, "Profile");
            var panel = LeftPanel(s, "PROFILE", 860);
            var area = UIKit.Rect(panel, "Area");
            UIKit.Anchor(area, new Vector2(0, 0), new Vector2(1, 1), new Vector2(0, -40), new Vector2(-100, -240), new Vector2(0.5f, 0.5f));
            profileContent = UIKit.ScrollList(area, out _);
            return s;
        }

        void RefreshProfile()
        {
            for (int i = profileContent.childCount - 1; i >= 0; i--) Destroy(profileContent.GetChild(i).gameObject);
            var p = gm.Profile;
            UIKit.SectionHeader(profileContent, "DRIVER NAME");
            var fieldBg = UIKit.Image(profileContent, "Name", UIKit.PanelLight, UIKit.Rounded);
            fieldBg.raycastTarget = true;
            fieldBg.gameObject.AddComponent<LayoutElement>().preferredHeight = 80;
            var txt = UIKit.Label(fieldBg.transform, "", 36, UIKit.White, TextAnchor.MiddleLeft, UIKit.BoldFont);
            UIKit.Stretch(txt.rectTransform, 24);
            var input = fieldBg.gameObject.AddComponent<InputField>();
            input.textComponent = txt;
            input.characterLimit = 14;
            input.text = p.playerName;
            input.onEndEdit.AddListener(v => { p.playerName = string.IsNullOrWhiteSpace(v) ? "Driver" : v.Trim(); gm.SaveProfile(); });

            UIKit.SectionHeader(profileContent, $"LEVEL {p.level}");
            var xpBg = UIKit.Image(profileContent, "Xp", new Color(1, 1, 1, 0.1f), UIKit.RoundedSmall);
            xpBg.gameObject.AddComponent<LayoutElement>().preferredHeight = 16;
            var xp = UIKit.Image(xpBg.transform, "Fill", UIKit.Accent, UIKit.RoundedSmall);
            UIKit.Stretch(xp.rectTransform);
            xp.rectTransform.anchorMax = new Vector2(p.xp / (float)PlayerProfile.XpForLevel(p.level), 1);
            UIKit.Label(profileContent, $"{p.xp} / {PlayerProfile.XpForLevel(p.level)} XP", 24, UIKit.Muted, TextAnchor.MiddleLeft, UIKit.BoldFont).gameObject.AddComponent<LayoutElement>().preferredHeight = 36;

            UIKit.SectionHeader(profileContent, "CAREER");
            string[] stats =
            {
                $"RACES  {p.races}", $"WINS  {p.wins}", $"PODIUMS  {p.podiums}",
                $"DISTANCE  {p.distanceKm:0.0} KM", $"TOP SPEED  {p.topSpeedKmh:0} KM/H", $"CARS OWNED  {p.ownedCars.Count}/{gm.Catalog.vehicles.Count}",
            };
            foreach (var st in stats) UIKit.Label(profileContent, st, 30, UIKit.White, TextAnchor.MiddleLeft, UIKit.BoldFont).gameObject.AddComponent<LayoutElement>().preferredHeight = 44;

            UIKit.SectionHeader(profileContent, $"ACHIEVEMENTS  {p.achievements.Count}/9");
            string[] all = { "FIRST VICTORY", "PODIUM FINISH", "HAT TRICK", "300 CLUB", "NIGHT RIDER", "STORM CHASER", "PRO DRIVER", "COLLECTOR", "TUNER" };
            foreach (var a in all)
            {
                bool got = p.achievements.Contains(a);
                UIKit.Label(profileContent, a + (got ? "" : "   ·   LOCKED"), 28, got ? UIKit.Gold : UIKit.Muted, TextAnchor.MiddleLeft, UIKit.BoldFont).gameObject.AddComponent<LayoutElement>().preferredHeight = 40;
            }
        }
    }

    /// <summary>Gently pulses a graphic's alpha (used for "TAP TO START").</summary>
    public class Pulse : MonoBehaviour
    {
        Graphic g;
        void Awake() => g = GetComponent<Graphic>();
        void Update()
        {
            var c = g.color;
            c.a = 0.45f + 0.55f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3f));
            g.color = c;
        }
    }
}
