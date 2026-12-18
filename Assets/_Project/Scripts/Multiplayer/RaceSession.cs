using System.Collections.Generic;
using UnityEngine;

namespace VelocityX
{
    /// <summary>One car on the starting grid: the local player, an AI driver or (later) a remote player.</summary>
    public class RaceParticipant
    {
        public string id;
        public string displayName;
        public VehicleData vehicle;
        public CarCustomization customization;
        public bool isLocalPlayer;
        public bool isAI;
        public bool isRemote;          // online only: driven by another client
        public int gridSlot;           // 0 = pole position
        public Color color;
        public float aiSkill;
    }

    /// <summary>
    /// Who races and where they start. RaceManager spawns whatever the session provides,
    /// so offline AI racing and online multiplayer stay separate systems
    /// (see docs/MULTIPLAYER_ARCHITECTURE.md).
    /// </summary>
    public interface IRaceSession
    {
        bool IsOnline { get; }
        IReadOnlyList<RaceParticipant> Participants { get; }
    }

    /// <summary>Single-player race: the local player plus AI opponents. No network.</summary>
    public class OfflineRaceSession : IRaceSession
    {
        static readonly string[] AiNames = { "ROSSI", "VEGA", "NOVA", "KAITO", "IVANA", "MARLOW", "OKAFOR", "LINDQVIST" };
        static readonly Color[] AiColors =
        {
            new Color(0.75f, 0.03f, 0.03f), new Color(0.1f, 0.35f, 0.9f), new Color(0.92f, 0.92f, 0.95f), new Color(0.1f, 0.1f, 0.12f),
            new Color(0.2f, 0.75f, 0.3f), new Color(0.6f, 0.1f, 0.75f), new Color(0.95f, 0.45f, 0.05f), new Color(0.55f, 0.58f, 0.62f),
        };

        readonly List<RaceParticipant> participants = new List<RaceParticipant>();
        public bool IsOnline => false;
        public IReadOnlyList<RaceParticipant> Participants => participants;

        public OfflineRaceSession(GameManager gm, RaceConfig config)
        {
            var playerData = gm.SelectedVehicle;
            int opponents = config.mode == RaceMode.Circuit ? Mathf.Clamp(config.opponents, 0, 7) : 0;

            // Opponents: closest classes first, every opponent in a different car while possible.
            var pool = new List<VehicleData>(gm.Catalog.vehicles);
            pool.Remove(playerData);
            pool.Sort((a, b) => Mathf.Abs(a.carClass - playerData.carClass).CompareTo(Mathf.Abs(b.carClass - playerData.carClass)));
            // Cars with a full 3D model (Blender or licensed) look far better than generated bodies:
            // when the player drives one, the whole field uses detailed models in different liveries.
            if (playerData.modelPrefab != null)
            {
                var detailed = gm.Catalog.vehicles.FindAll(v => v.modelPrefab != null);
                if (detailed.Count > 0) pool = detailed;
            }
            float[] skills = { 0.8f, 0.9f, 0.97f };
            for (int i = 0; i < opponents; i++)
            {
                var d = pool.Count > 0 ? pool[i % pool.Count] : playerData;
                var c = CarCustomization.Default(d);
                c.paint = AiColors[i % AiColors.Length];
                c.finish = i % 3;
                c.rimStyle = i % 4;
                c.engine = c.turbo = config.difficulty;
                c.tires = config.difficulty + 1;
                participants.Add(new RaceParticipant
                {
                    id = "ai" + i, displayName = AiNames[i % AiNames.Length], vehicle = d, customization = c,
                    isAI = true, gridSlot = i, color = AiColors[i % AiColors.Length],
                    aiSkill = skills[Mathf.Clamp(config.difficulty, 0, 2)] - i * 0.006f,
                });
            }
            // The player starts from the back of the field and fights forward.
            participants.Insert(0, new RaceParticipant
            {
                id = "local", displayName = gm.Profile.playerName.ToUpperInvariant(), vehicle = playerData,
                customization = gm.SelectedCustomization, isLocalPlayer = true, gridSlot = opponents, color = UIKit.Accent,
            });
        }
    }
}
