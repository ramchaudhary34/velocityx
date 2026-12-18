using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace VelocityX
{
    /// <summary>
    /// Lives for the whole session (DontDestroyOnLoad). Owns the player profile,
    /// the vehicle catalog and scene changes. Works fully offline: no login,
    /// no network calls are needed to start or play the game.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        public VehicleCatalog Catalog { get; private set; }
        public PlayerProfile Profile { get; private set; }
        public RaceConfig PendingRace { get; set; } = new RaceConfig();
        public bool IntroPlayedThisSession { get; set; }

        public const string MenuScene = "MainMenu";

        public static GameManager Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("GameManager");
            return go.AddComponent<GameManager>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            Time.fixedDeltaTime = 1f / 60f;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            SettingsManager.Init();
            Catalog = Resources.Load<VehicleCatalog>("VehicleCatalog");
            Profile = SaveSystem.Load<PlayerProfile>("profile");
            if (Catalog != null)
            {
                // Version 2 saves: the Blender-built VX-01 Phantom is everyone's starter car.
                if (Profile.version < 2)
                {
                    Profile.version = 2;
                    if (Catalog.Get(PlayerProfile.StarterCar)?.id == PlayerProfile.StarterCar)
                    {
                        if (!Profile.Owns(PlayerProfile.StarterCar)) Profile.ownedCars.Insert(0, PlayerProfile.StarterCar);
                        Profile.selectedCar = PlayerProfile.StarterCar;
                    }
                    SaveSystem.Save("profile", Profile);
                }
                // Version 3 saves: the matte-black Noctis GT is the hero car and is given to everyone.
                if (Profile.version < 3)
                {
                    Profile.version = 3;
                    if (Catalog.Get(PlayerProfile.HeroCar)?.id == PlayerProfile.HeroCar)
                    {
                        if (!Profile.Owns(PlayerProfile.HeroCar)) Profile.ownedCars.Insert(0, PlayerProfile.HeroCar);
                        Profile.selectedCar = PlayerProfile.HeroCar;
                    }
                    SaveSystem.Save("profile", Profile);
                }
                // Make sure the selected car exists and is owned (e.g. after a catalog change).
                if (!Profile.Owns(Profile.selectedCar) || Catalog.Get(Profile.selectedCar).id != Profile.selectedCar)
                {
                    Profile.selectedCar = Catalog.vehicles[0].id;
                    if (!Profile.Owns(Profile.selectedCar)) Profile.ownedCars.Add(Profile.selectedCar);
                }
            }
            gameObject.AddComponent<AudioManager>();
            gameObject.AddComponent<ScreenFader>();
            gameObject.AddComponent<FpsCounter>();
        }

        public VehicleData SelectedVehicle => Catalog.Get(Profile.selectedCar);
        public CarCustomization SelectedCustomization => Profile.GetCustomization(SelectedVehicle);

        public void SaveProfile() => SaveSystem.Save("profile", Profile);

        void OnApplicationPause(bool paused) { if (paused) SaveProfile(); }
        void OnApplicationQuit() => SaveProfile();

        public void StartRace(RaceConfig config)
        {
            PendingRace = config;
            LoadScene(config.trackScene);
        }

        public void LoadScene(string scene) => StartCoroutine(LoadRoutine(scene));

        IEnumerator LoadRoutine(string scene)
        {
            SaveProfile();
            var fader = ScreenFader.Instance;
            yield return fader.FadeOut(0.45f);
            fader.ShowLoading(true, LoadingTips[Random.Range(0, LoadingTips.Length)]);
            Time.timeScale = 1f;
            var op = SceneManager.LoadSceneAsync(scene);
            while (!op.isDone)
            {
                fader.SetProgress(op.progress / 0.9f);
                yield return null;
            }
            fader.SetProgress(1f);
            yield return new WaitForSecondsRealtime(0.25f);
            fader.ShowLoading(false, null);
            yield return fader.FadeIn(0.6f);
        }

        static readonly string[] LoadingTips =
        {
            "Brake before the corner, accelerate out of it.",
            "Hold the handbrake briefly to start a drift.",
            "Nitro refills while you drift and drive at high speed.",
            "Upgrade your tires for more grip in the rain.",
            "Change controls, graphics and camera in Settings at any time.",
            "Every race works offline. No internet needed.",
            "Tap the camera button to try the cockpit view.",
        };
    }
}
