namespace VelocityX
{
    /// <summary>Tracks available in race setup. Scene names must be in the build settings.</summary>
    public static class TrackCatalog
    {
        public struct Entry { public string scene, name, region; }

        public static readonly Entry[] Tracks =
        {
            new Entry { scene = "MountainHighway", name = "Mountain Highway", region = "Alpine valley, lake, tunnel and bridge" },
            new Entry { scene = "Coastline", name = "Coastline Circuit", region = "Coast road, city streets and forest" },
        };

        public static int IndexOf(string scene)
        {
            for (int i = 0; i < Tracks.Length; i++) if (Tracks[i].scene == scene) return i;
            return 0;
        }
    }
}
