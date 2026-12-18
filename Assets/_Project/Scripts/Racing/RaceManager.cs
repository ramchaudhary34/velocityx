using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace VelocityX
{
    public enum RaceState { Cinematic, Countdown, Racing, Finished, FreeRoam }

    public class Racer
    {
        public string name;
        public CarController car;
        public AIDriver ai;
        public bool isPlayer;
        public Color color;
        public int hint = -1;
        public float lastD;
        public int laps = -1;          // completed start-line crossings - 1
        public float progress;         // total metres driven along the track
        public float lapStart, bestLap, lastLap;
        public bool finished;
        public float finishTime;
        public int position;
        public int checkpoint;         // index of the next checkpoint this lap
        public float lateral;
    }

    /// <summary>
    /// Runs a race (or free roam) in the track scene: spawns cars, plays the
    /// pre-race cinematic and countdown, tracks laps and positions, and pays rewards.
    /// </summary>
    public class RaceManager : MonoBehaviour
    {
        public static RaceManager Instance { get; private set; }

        [Header("Scene references (set by the builder)")]
        public RaceTrack track;
        public CarCamera carCamera;
        public EnvironmentController environment;
        public Volume volume;

        public RaceConfig Config { get; private set; }
        public RaceState State { get; private set; } = RaceState.Cinematic;
        public TrackPath Path { get; private set; }
        public readonly List<Racer> racers = new List<Racer>();
        public Racer Player { get; private set; }
        public float RaceTime => State == RaceState.Racing || State == RaceState.Finished ? (finishedAt > 0 ? finishedAt : Time.time) - startTime : 0;
        public bool Paused { get; private set; }
        public int TotalLaps => Config.laps;

        RaceHUD hud;
        float startTime, finishedAt, wrongWayTimer;
        float distanceDriven;
        float[] checkpoints = new float[0];
        readonly List<CarController> traffic = new List<CarController>();

        static readonly string[] AiNames = { "VEGA", "KAITO", "NOVA", "ROSSI", "IVANA", "DRAKE", "SOLENNE", "MAREK", "ZURI", "TEO" };
        static readonly Color[] AiColors =
        {
            new Color(0.95f, 0.75f, 0.1f), new Color(0.1f, 0.35f, 0.9f), new Color(0.92f, 0.92f, 0.95f), new Color(0.1f, 0.1f, 0.12f),
            new Color(0.2f, 0.75f, 0.3f), new Color(0.6f, 0.1f, 0.75f), new Color(0.95f, 0.45f, 0.05f), new Color(0.55f, 0.58f, 0.62f),
        };

        void Awake()
        {
            Instance = this;
            var gm = GameManager.Ensure();
            Config = gm.PendingRace ?? new RaceConfig();
            Path = track.GetPath(Config.reverse);
            checkpoints = track.GetCheckpoints(Config.reverse);
            SettingsManager.Changed += OnSettingsChanged;
        }

        void OnDestroy()
        {
            SettingsManager.Changed -= OnSettingsChanged;
            Time.timeScale = 1f;
            if (AudioManager.Instance != null) AudioManager.Instance.Duck(1f);
        }

        IEnumerator Start()
        {
            var gm = GameManager.Instance;
            environment.Apply(Config.timeOfDay, Config.weather);
            var cam = carCamera.GetComponent<Camera>();
            SettingsManager.ApplyToCamera(cam);
            SettingsManager.ApplyToVolume(volume.profile);

            SpawnCars(gm);
            carCamera.target = Player.car;
            carCamera.path = Path;
            carCamera.SetMode((CameraMode)SettingsManager.Current.defaultCamera);
            carCamera.Snap();

            hud = gameObject.AddComponent<RaceHUD>();
            hud.Init(this);
            AudioManager.Instance.PlayMusic("race");
            AudioManager.Instance.Duck(0.55f);

            foreach (var r in racers) r.car.locked = true;

            // --- pre-race cinematic; the countdown runs during its last camera
            State = RaceState.Cinematic;
            bool free = Config.mode == RaceMode.FreeRoam;
            countdownDone = false;
            if (SettingsManager.Current.raceCinematic && !free)
            {
                var cine = gameObject.AddComponent<RaceCinematic>();
                yield return cine.Play(this, carCamera, hud, Countdown, countdownFrom * secondsPerNumber);
                while (!countdownDone) yield return null;
            }
            else if (!free)
            {
                carCamera.Snap();
                SetCountdownState();
                yield return Countdown();
            }

            if (free)
            {
                foreach (var r in racers) r.car.locked = false;
                State = RaceState.FreeRoam;
                AudioManager.Instance.Duck(1f);
                hud.Notify("FREE ROAM", track.displayName, 3.5f);
                yield break;
            }

            foreach (var r in racers) r.car.locked = false;
            startTime = Time.time;
            foreach (var r in racers) r.lapStart = startTime;
            State = RaceState.Racing;
            AudioManager.Instance.Duck(1f);
        }

        [Header("Countdown")]
        [Tooltip("Number the countdown starts from (3 gives 3-2-1-GO).")]
        public int countdownFrom = 3;
        [Tooltip("Seconds each number stays on screen.")]
        public float secondsPerNumber = 1f;
        bool countdownDone;

        /// <summary>Called when the countdown starts (by the cinematic or directly).</summary>
        public void SetCountdownState() => State = RaceState.Countdown;

        IEnumerator Countdown()
        {
            SetStartLights(0, false);
            int n = Mathf.Max(1, countdownFrom);
            for (int i = 0; i < n; i++)
            {
                // Start lights fill up as the numbers fall.
                SetStartLights(Mathf.CeilToInt(5f * (i + 1) / n), false);
                hud.ShowCountdown((n - i).ToString(), UIKit.White);
                AudioManager.Instance.Play(Sfx.Beep);
                // Engines rev on the line
                foreach (var r in racers) if (!r.isPlayer && r.car != null) r.car.RevOnGrid = 0.25f + 0.2f * i;
                yield return new WaitForSeconds(secondsPerNumber);
            }
            foreach (var r in racers) if (r.car != null) r.car.RevOnGrid = 0f;
            SetStartLights(5, true);
            hud.ShowCountdown("GO!", UIKit.Good);
            AudioManager.Instance.Play(Sfx.Go);
            countdownDone = true;
            StartCoroutine(LightsOffLater());
        }

        IEnumerator LightsOffLater()
        {
            yield return new WaitForSeconds(3f);
            SetStartLights(0, false);
        }

        void SetStartLights(int count, bool green)
        {
            if (track.startLights == null) return;
            for (int i = 0; i < track.startLights.Length; i++)
            {
                var r = track.startLights[i];
                if (r == null) continue;
                Color c = green ? new Color(0.1f, 1f, 0.3f) * 9f : i < count ? new Color(1f, 0.05f, 0.02f) * 9f : Color.black;
                var mpb = new MaterialPropertyBlock();
                mpb.SetColor("_EmissionColor", c);
                mpb.SetColor("_BaseColor", green || i < count ? Color.white : new Color(0.08f, 0.08f, 0.08f));
                r.SetPropertyBlock(mpb);
            }
        }

        // ------------------------------------------------------------ spawning

        /// <summary>The race's participants. Offline today; an online session plugs in here later.</summary>
        public IRaceSession Session { get; private set; }

        void SpawnCars(GameManager gm)
        {
            var catalog = gm.Catalog;
            Session = new OfflineRaceSession(gm, Config);
            GameObject playerGo = null;
            foreach (var p in Session.Participants)
            {
                if (!p.isLocalPlayer) continue;
                var pose = track.GridSlot(Path, Config.mode == RaceMode.FreeRoam ? 0 : p.gridSlot);
                playerGo = CarBuilder.Build(p.vehicle, p.customization, CarRole.Player);
                playerGo.GetComponent<CarController>().Place(pose.position, pose.rotation);
                playerGo.AddComponent<PlayerCarInput>();
                Player = new Racer { name = p.displayName, car = playerGo.GetComponent<CarController>(), isPlayer = true, color = p.color };
                racers.Add(Player);
            }
            foreach (var p in Session.Participants)
            {
                if (p.isLocalPlayer) continue;
                var go = CarBuilder.Build(p.vehicle, p.customization, CarRole.AI);
                var pose = track.GridSlot(Path, p.gridSlot);
                go.GetComponent<CarController>().Place(pose.position, pose.rotation);
                var ai = go.AddComponent<AIDriver>();
                ai.path = Path;
                ai.skill = p.aiSkill;
                ai.laneOffset = (p.gridSlot % 2 == 0 ? -1f : 1f) * Random.Range(0.5f, 2.5f);
                ai.rubberBandTarget = playerGo.transform;
                racers.Add(new Racer { name = p.displayName, car = go.GetComponent<CarController>(), ai = ai, color = p.color });
            }

            // Civilian traffic in free roam
            if (Config.mode == RaceMode.FreeRoam)
            {
                for (int i = 0; i < 7; i++)
                {
                    var d = catalog.vehicles[Random.Range(0, catalog.vehicles.Count)];
                    var c = CarCustomization.Default(d);
                    c.paint = AiColors[(i + 3) % AiColors.Length];
                    var go = CarBuilder.Build(d, c, CarRole.Traffic);
                    float dist = 250f + i * Path.length / 8f;
                    float lane = (i % 2 == 0 ? 1f : -1f) * 3.2f;
                    go.GetComponent<CarController>().Place(Path.PointAt(dist) + Path.RightAt(dist) * lane + Vector3.up * 0.3f, Quaternion.LookRotation(Path.TangentAt(dist)));
                    var ai = go.AddComponent<AIDriver>();
                    ai.path = Path; ai.traffic = true; ai.laneOffset = 3.2f; ai.skill = 0.7f;
                    ai.trafficSpeed = Random.Range(16f, 26f);
                    var car = go.GetComponent<CarController>();
                    car.locked = false;
                    traffic.Add(car);
                }
            }

            foreach (var r in racers)
            {
                r.lastD = Path.Project(r.car.transform.position, ref r.hint, out _);
                r.laps = r.lastD > Path.length * 0.5f ? -1 : 0;
                r.progress = r.laps * Path.length + r.lastD;
            }
        }

        // ------------------------------------------------------------ race loop

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame) TogglePause();
                if (kb.cKey.wasPressedThisFrame) CycleCamera();
                if (kb.rKey.wasPressedThisFrame) ResetPlayer();
            }
            if (Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame) TogglePause();
            if (Player == null || Paused) return;

            // Player stats for the profile
            float kmh = Player.car.SpeedKmh;
            var profile = GameManager.Instance.Profile;
            if (kmh > profile.topSpeedKmh) profile.topSpeedKmh = kmh;
            distanceDriven += kmh / 3.6f * Time.deltaTime;

            if (State == RaceState.FreeRoam || State == RaceState.Cinematic || State == RaceState.Countdown) return;

            foreach (var r in racers) UpdateProgress(r);

            // Positions
            var order = new List<Racer>(racers);
            order.Sort((a, b) =>
            {
                if (a.finished && b.finished) return a.finishTime.CompareTo(b.finishTime);
                if (a.finished) return -1;
                if (b.finished) return 1;
                return b.progress.CompareTo(a.progress);
            });
            for (int i = 0; i < order.Count; i++) order[i].position = i + 1;

            // Wrong way warning
            if (State == RaceState.Racing)
            {
                Vector3 tangent = Path.TangentAt(Player.lastD);
                bool wrong = Vector3.Dot(Player.car.Body.linearVelocity, tangent) < -3f && Vector3.Dot(Player.car.transform.forward, tangent) < -0.3f;
                wrongWayTimer = wrong ? wrongWayTimer + Time.deltaTime : 0;
                hud.SetWrongWay(wrongWayTimer > 1.2f);
            }
        }

        void UpdateProgress(Racer r)
        {
            if (r.finished) return;
            float nd = Path.Project(r.car.transform.position, ref r.hint, out r.lateral);
            float delta = nd - r.lastD;
            // Checkpoints passed in order (only while moving forward within the lap).
            if (checkpoints.Length > 0 && delta > 0 && delta < 60f && r.checkpoint < checkpoints.Length)
            {
                float cp = checkpoints[r.checkpoint];
                if (r.lastD < cp && nd >= cp)
                {
                    r.checkpoint++;
                    if (r.isPlayer && State == RaceState.Racing && r.laps >= 0)
                        hud.Notify($"CHECKPOINT {r.checkpoint}/{checkpoints.Length}", UIKit.FormatTime(Time.time - r.lapStart), 1.1f);
                }
            }
            if (delta < -Path.length * 0.5f) OnCrossLine(r, +1);
            else if (delta > Path.length * 0.5f) r.laps--;
            r.lastD = nd;
            r.progress = r.laps * Path.length + nd;
        }

        void OnCrossLine(Racer r, int dir)
        {
            // A lap counts only when every checkpoint was passed (the first crossing from the grid is free).
            if (dir > 0 && r.laps >= 0 && checkpoints.Length > 0 && r.checkpoint < checkpoints.Length - 1)
            {
                if (r.isPlayer && State == RaceState.Racing) hud.Notify("MISSED CHECKPOINT", "Lap not counted", 2f);
                r.checkpoint = 0;      // the lap is not counted and has to be driven again
                return;
            }
            r.checkpoint = 0;
            r.laps += dir;
            if (State != RaceState.Racing) return;
            if (r.laps <= 0) { r.lapStart = startTime; return; }
            float now = Time.time;
            float lap = now - r.lapStart;
            r.lapStart = now;
            r.lastLap = lap;
            bool best = r.bestLap <= 0 || lap < r.bestLap;
            if (best) r.bestLap = lap;
            if (r.isPlayer)
            {
                if (r.laps < Config.laps)
                {
                    hud.Notify(r.laps == Config.laps - 1 ? "FINAL LAP" : $"LAP {r.laps + 1}", $"Lap time {UIKit.FormatTime(lap)}{(best ? "  ·  BEST" : "")}", 2.5f);
                    AudioManager.Instance.Play(Sfx.Notify);
                }
            }
            if (r.laps >= Config.laps)
            {
                r.finished = true;
                r.finishTime = now - startTime;
                if (r.isPlayer) StartCoroutine(PlayerFinished());
            }
        }

        IEnumerator PlayerFinished()
        {
            finishedAt = Time.time;
            State = RaceState.Finished;
            // Hand the player's car to the AI for a victory lap.
            var pc = Player.car;
            Destroy(pc.GetComponent<PlayerCarInput>());
            var ai = pc.gameObject.AddComponent<AIDriver>();
            ai.path = Path; ai.skill = 0.55f;
            carCamera.SetMode(CameraMode.Cinematic);
            hud.ShowFinish(Player.position);
            AudioManager.Instance.Play(Sfx.Boom, 0.7f);

            // Estimate finishing times for cars still racing.
            float now = Time.time - startTime;
            foreach (var r in racers)
            {
                if (r.finished) continue;
                float avg = Mathf.Max(5f, r.progress / Mathf.Max(1f, now));
                float remaining = Config.laps * Path.length - r.progress;
                r.finishTime = now + remaining / avg;
            }
            var results = new List<Racer>(racers);
            results.Sort((a, b) => a.finishTime.CompareTo(b.finishTime));
            int pos = results.IndexOf(Player) + 1;

            var reward = GrantRewards(pos);
            yield return new WaitForSeconds(3.2f);
            hud.ShowResults(results, Player, reward);
        }

        public class Reward { public int credits, xp, levelsGained; public bool newRecord; public string medal; public List<string> achievements = new List<string>(); }

        Reward GrantRewards(int position)
        {
            var gm = GameManager.Instance;
            var p = gm.Profile;
            var reward = new Reward();
            float diff = 0.8f + 0.35f * Config.difficulty;
            float lapMul = 0.7f + 0.3f * Config.laps;
            p.races++;
            if (Config.mode == RaceMode.TimeTrial)
            {
                float t = Player.finishTime;
                float gold = Path.length * Config.laps / 47f, silver = gold * 1.08f, bronze = gold * 1.18f;
                reward.medal = t <= gold ? "GOLD" : t <= silver ? "SILVER" : t <= bronze ? "BRONZE" : "";
                reward.credits = (int)((reward.medal == "GOLD" ? 6000 : reward.medal == "SILVER" ? 3500 : reward.medal == "BRONZE" ? 2000 : 600) * lapMul);
                reward.newRecord = p.SubmitBest(Config.RecordKey, t);
            }
            else
            {
                int[] table = { 5000, 3500, 2500, 1600, 1100, 800, 600, 500 };
                int field = racers.Count;
                float fieldMul = Mathf.Lerp(0.5f, 1f, (field - 1) / 7f);
                reward.credits = (int)(table[Mathf.Clamp(position - 1, 0, 7)] * diff * lapMul * fieldMul);
                if (position == 1) { p.wins++; if (p.Unlock("FIRST VICTORY")) reward.achievements.Add("FIRST VICTORY"); }
                if (position <= 3) { p.podiums++; if (p.Unlock("PODIUM FINISH")) reward.achievements.Add("PODIUM FINISH"); }
                if (p.wins >= 3 && p.Unlock("HAT TRICK")) reward.achievements.Add("HAT TRICK");
                if (position == 1 && Config.timeOfDay == TimeOfDay.Night && p.Unlock("NIGHT RIDER")) reward.achievements.Add("NIGHT RIDER");
                if (position == 1 && Config.weather == Weather.Rain && p.Unlock("STORM CHASER")) reward.achievements.Add("STORM CHASER");
                if (position == 1 && Config.difficulty == 2 && p.Unlock("PRO DRIVER")) reward.achievements.Add("PRO DRIVER");
                reward.newRecord = Player.bestLap > 0 && p.SubmitBest(Config.RecordKey + "_lap", Player.bestLap);
            }
            if (p.topSpeedKmh >= 300 && p.Unlock("300 CLUB")) reward.achievements.Add("300 CLUB");
            reward.credits += reward.achievements.Count * 1000;
            reward.xp = reward.credits / 5 + 150;
            p.credits += reward.credits;
            reward.levelsGained = p.AddXp(reward.xp);
            p.distanceKm += distanceDriven / 1000f;
            distanceDriven = 0;
            gm.SaveProfile();
            return reward;
        }

        // ------------------------------------------------------------ actions

        public void TogglePause()
        {
            if (State == RaceState.Finished || State == RaceState.Cinematic) return;
            Paused = !Paused;
            Time.timeScale = Paused ? 0f : 1f;
            hud.ShowPause(Paused);
        }

        public void CycleCamera()
        {
            if (State == RaceState.Cinematic || State == RaceState.Finished) return;
            carCamera.NextMode();
            hud.Notify(CarCamera.ModeNames[(int)carCamera.mode], null, 1.2f);
        }

        public void ResetPlayer()
        {
            if (Player == null || State == RaceState.Cinematic || State == RaceState.Countdown || State == RaceState.Finished) return;
            int hint = -1;
            float d = Path.Project(Player.car.transform.position, ref hint, out _);
            Player.car.Respawn(Path.PointAt(d) + Vector3.up * 0.3f, Quaternion.LookRotation(Path.TangentAt(d)));
            carCamera.Snap();
        }

        public void Restart()
        {
            Time.timeScale = 1f;
            GameManager.Instance.StartRace(Config);
        }

        public void QuitToMenu()
        {
            Time.timeScale = 1f;
            if (State == RaceState.FreeRoam || State == RaceState.Racing || State == RaceState.Countdown)
            {
                // Pay a little for distance driven in free roam.
                var p = GameManager.Instance.Profile;
                int cr = Config.mode == RaceMode.FreeRoam ? (int)(distanceDriven / 1000f * 120f) : 0;
                p.credits += cr;
                p.distanceKm += distanceDriven / 1000f;
                distanceDriven = 0;
            }
            GameManager.Instance.LoadScene(GameManager.MenuScene);
        }

        void OnSettingsChanged()
        {
            SettingsManager.ApplyToCamera(carCamera.GetComponent<Camera>());
            SettingsManager.ApplyToVolume(volume.profile);
            environment.ApplyQuality();
            if (hud != null) hud.RebuildControls();
        }
    }
}
