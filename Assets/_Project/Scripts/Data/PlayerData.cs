using System;
using System.Collections.Generic;
using UnityEngine;

namespace VelocityX
{
    /// <summary>How one owned car is painted and upgraded.</summary>
    [Serializable]
    public class CarCustomization
    {
        public string carId;
        public Color paint = Color.red;
        public int finish = 1;              // 0 gloss, 1 metallic, 2 pearl, 3 matte, 4 chrome
        public int stripe = 0;              // 0 none, 1 twin centre, 2 single wide, 3 side
        public Color stripeColor = Color.white;
        public int rimStyle = 0;            // 0 five-spoke, 1 mesh, 2 turbine, 3 split
        public Color rimColor = new Color(0.06f, 0.062f, 0.068f);     // gloss gunmetal forged rims
        public Color caliperColor = new Color(1f, 0.74f, 0.02f);
        public int spoiler = -1;            // -1 = stock, otherwise 0..3
        [Range(0, 1)] public float tint = 0.6f;
        public int underglow = 0;           // 0 off, 1 on
        public Color underglowColor = new Color(0.1f, 0.8f, 1f);

        // Performance upgrade levels, 0..MaxLevel
        public int engine, turbo, transmission, brakes, tires, suspension;

        public const int MaxLevel = 3;

        public CarCustomization Clone() => (CarCustomization)MemberwiseClone();

        public static CarCustomization Default(VehicleData d) => new CarCustomization
        {
            carId = d.id,
            paint = d.defaultColor,
            rimStyle = d.defaultRimStyle,
            finish = d.defaultFinish,
            caliperColor = d.defaultCaliperColor,
            rimColor = d.defaultRimColor,
        };

        public int GetUpgrade(int i) => i switch { 0 => engine, 1 => turbo, 2 => transmission, 3 => brakes, 4 => tires, _ => suspension };
        public void SetUpgrade(int i, int v)
        {
            switch (i) { case 0: engine = v; break; case 1: turbo = v; break; case 2: transmission = v; break; case 3: brakes = v; break; case 4: tires = v; break; default: suspension = v; break; }
        }
        public static readonly string[] UpgradeNames = { "ENGINE", "TURBO", "TRANSMISSION", "BRAKES", "TIRES", "SUSPENSION" };
    }

    [Serializable]
    public class BestTime { public string key; public float seconds; }

    /// <summary>Everything saved about the player. Stored locally as JSON (offline-first).</summary>
    [Serializable]
    public class PlayerProfile
    {
        public int version = 3;
        public string playerName = "Driver";
        public int credits = 40000;
        public int xp = 0;
        public int level = 1;
        public const string StarterCar = "vx01_phantom";
        public const string HeroCar = "noctis_gt";      // featured in the intro (docs/CAR_AND_MODELS_LIST.md)
        public string selectedCar = HeroCar;
        public List<string> ownedCars = new List<string> { HeroCar, StarterCar, "aurora_gt" };
        public List<CarCustomization> cars = new List<CarCustomization>();
        public List<BestTime> bestTimes = new List<BestTime>();
        public List<string> achievements = new List<string>();
        public int races, wins, podiums;
        public float distanceKm, topSpeedKmh;
        public bool introSeen;

        public static int XpForLevel(int level) => 1000 + (level - 1) * 650;

        public bool Owns(string id) => ownedCars.Contains(id);

        public CarCustomization GetCustomization(VehicleData d)
        {
            foreach (var c in cars) if (c.carId == d.id) return c;
            var created = CarCustomization.Default(d);
            cars.Add(created);
            return created;
        }

        public float GetBest(string key)
        {
            foreach (var b in bestTimes) if (b.key == key) return b.seconds;
            return 0;
        }

        /// <returns>true if this is a new record.</returns>
        public bool SubmitBest(string key, float seconds)
        {
            foreach (var b in bestTimes)
                if (b.key == key)
                {
                    if (seconds < b.seconds) { b.seconds = seconds; return true; }
                    return false;
                }
            bestTimes.Add(new BestTime { key = key, seconds = seconds });
            return true;
        }

        /// <returns>number of levels gained</returns>
        public int AddXp(int amount)
        {
            xp += amount;
            int gained = 0;
            while (xp >= XpForLevel(level)) { xp -= XpForLevel(level); level++; gained++; }
            return gained;
        }

        public bool Unlock(string achievement)
        {
            if (achievements.Contains(achievement)) return false;
            achievements.Add(achievement);
            return true;
        }
    }

    public enum RaceMode { Circuit, TimeTrial, FreeRoam }
    public enum TimeOfDay { Day, Sunset, Night }
    public enum Weather { Clear, Rain, Fog }

    /// <summary>What the player picked on the race setup screen.</summary>
    [Serializable]
    public class RaceConfig
    {
        public RaceMode mode = RaceMode.Circuit;
        public string trackScene = "MountainHighway";
        public string trackName = "MOUNTAIN HIGHWAY";
        public bool reverse = false;
        public int laps = 2;
        public int opponents = 5;
        public int difficulty = 1;   // 0 easy, 1 medium, 2 hard
        public TimeOfDay timeOfDay = TimeOfDay.Day;
        public Weather weather = Weather.Clear;

        public string RecordKey => $"{trackScene}_{(reverse ? "R" : "F")}_{mode}";
        public static readonly string[] DifficultyNames = { "EASY", "MEDIUM", "HARD" };
    }
}
