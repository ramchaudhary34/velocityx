using System.Collections;
using System.IO;
using UnityEngine;

namespace VelocityX
{
    /// <summary>
    /// Test helper for checking graphics without playing: start the game with
    ///   -vxshots &lt;folder&gt; [-vxrace | -vxdrive]
    /// It saves screenshots of the menu/garage, or (with -vxrace) of a Mountain Highway race:
    /// the intro cinematic, the countdown and the first seconds of driving, then quits.
    /// -vxdrive skips the intro and drives the player car itself: hard braking on the road,
    /// then across the snow beside the road, to check skid marks, snow tracks, spray and shadows.
    /// Does nothing in a normal launch.
    /// </summary>
    public class AutoScreenshots : MonoBehaviour
    {
        string dir;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-vxshots")
                {
                    Application.runInBackground = true;   // keep going when the window is not focused
                    var go = new GameObject("AutoScreenshots");
                    DontDestroyOnLoad(go);
                    var a = go.AddComponent<AutoScreenshots>();
                    a.dir = args[i + 1];
                    Directory.CreateDirectory(a.dir);
                    bool race = System.Array.IndexOf(args, "-vxrace") >= 0;
                    bool drive = System.Array.IndexOf(args, "-vxdrive") >= 0;
                    a.StartCoroutine(drive ? a.Drive() : race ? a.Race() : a.Menu());
                    return;
                }
        }

        IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
            Debug.Log("[VX] screenshot " + name);
        }

        IEnumerator Menu()
        {
            float[] at = { 4f, 9f, 16f, 24f };
            float t0 = Time.realtimeSinceStartup;
            for (int i = 0; i < at.Length; i++)
            {
                while (Time.realtimeSinceStartup - t0 < at[i]) yield return null;
                yield return Shot("menu_" + i);
            }
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit();
        }

        IEnumerator Race()
        {
            yield return new WaitForSecondsRealtime(2f);
            var gm = GameManager.Instance;
            var cfg = gm.PendingRace ?? new RaceConfig();
            cfg.trackScene = "MountainHighway";
            cfg.trackName = "MOUNTAIN HIGHWAY";
            cfg.timeOfDay = TimeOfDay.Day;
            cfg.weather = Weather.Clear;
            gm.StartRace(cfg);
            float[] at = { 4f, 7.5f, 11f, 15f, 19f, 24f, 29f, 34f };
            float t0 = Time.realtimeSinceStartup;
            for (int i = 0; i < at.Length; i++)
            {
                while (Time.realtimeSinceStartup - t0 < at[i]) yield return null;
                yield return Shot("race_" + i);
            }
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit();
        }

        CarController player;
        CarInput drive;

        void Update()
        {
            if (player == null) return;
            var human = player.GetComponent<PlayerCarInput>();
            if (human != null && human.enabled) human.enabled = false;   // the race may re-enable it at GO
            if (!player.locked) player.input = drive;
        }

        IEnumerator Drive()
        {
            yield return new WaitForSecondsRealtime(2f);
            var cfg = GameManager.Instance.PendingRace ?? new RaceConfig();
            cfg.trackScene = "MountainHighway"; cfg.trackName = "MOUNTAIN HIGHWAY";
            cfg.timeOfDay = TimeOfDay.Day; cfg.weather = Weather.Clear;
            GameManager.Instance.StartRace(cfg);
            // Wait for the race scene and the player car, skip the intro, wait for GO
            float t0 = Time.realtimeSinceStartup;
            while (player == null && Time.realtimeSinceStartup - t0 < 30f)
            {
                foreach (var c in FindObjectsByType<CarController>(FindObjectsSortMode.None))
                    if (c.isPlayer) player = c;
                yield return null;
            }
            if (player == null) { Debug.LogWarning("[VX] drive test: no player car"); Application.Quit(); yield break; }
            var human = player.GetComponent<PlayerCarInput>();
            if (human != null) human.enabled = false;
            while (player.locked && Time.realtimeSinceStartup - t0 < 60f)
            {
                yield return null;
            }
            // 1) Full throttle, then a hard stop on the tarmac
            drive = new CarInput { throttle = 1f };
            yield return new WaitForSeconds(5f);
            yield return Shot("drive_0_fast");
            drive = new CarInput { brake = 1f };
            yield return new WaitForSeconds(0.9f);
            yield return Shot("drive_1_braking");
            yield return new WaitForSeconds(1.2f);
            yield return Shot("drive_2_brakemarks");
            // 2) Put the car on the snow beside the road, rolling at 90 km/h, and drive across it
            var track = FindFirstObjectByType<RaceTrack>();
            if (track != null && track.path != null)
            {
                float d = 400f;
                Vector3 p = track.path.PointAt(d) - track.path.RightAt(d) * 22f;
                Vector3 fwd = track.path.TangentAt(d); fwd.y = 0; fwd.Normalize();
                if (Physics.Raycast(p + Vector3.up * 80f, Vector3.down, out var hit, 200f)) p = hit.point;
                player.Place(p + Vector3.up * 0.6f, Quaternion.LookRotation(fwd));
                player.Body.linearVelocity = fwd * 25f;
            }
            drive = new CarInput { throttle = 0.8f, steer = 0.15f };
            yield return new WaitForSeconds(1.5f);
            yield return Shot("drive_3_snow");
            drive = new CarInput { throttle = 1f, steer = -0.5f };
            yield return new WaitForSeconds(1.6f);
            yield return Shot("drive_4_snow_turn");
            drive = new CarInput { brake = 1f };
            yield return new WaitForSeconds(0.7f);
            yield return Shot("drive_5_snow_brake");
            yield return new WaitForSeconds(1.5f);
            yield return Shot("drive_6_snow_tracks");
            Application.Quit();
        }
    }
}
