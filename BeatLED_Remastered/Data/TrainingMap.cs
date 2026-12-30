namespace BeatLED_Remastered.Data
{
    public enum TrainingChoice { Include, Exclude }

    public enum TrainingMarkerKind { BuildUp, Drop }

    public enum MarkerOrigin
    {
        /// <summary>Found by the app. The user took the map for the training and left them as they were.</summary>
        Detection,
        /// <summary>Set or corrected by the user, also if none are left.</summary>
        User
    }

    /// <summary>What the user decided about a map in BeatmapTinder, for training the lightshow models.</summary>
    public class TrainingMap
    {
        /// <summary>Name of the map's folder without its path, so it stays valid if the library moves.</summary>
        public string Folder { get; set; } = "";
        public string Title { get; set; } = "";
        /// <summary>Null if only markers were set so far.</summary>
        public TrainingChoice? Choice { get; set; }
        /// <summary>Null if nobody has looked for build-ups and drops, so having no markers means nothing.</summary>
        public MarkerOrigin? MarkersFrom { get; set; }
        public DateTime ChangedAt { get; set; }
        public List<TrainingMarker> Markers { get; set; } = [];
    }

    /// <summary>A part of a song. Times are milliseconds from the start of the song file.</summary>
    public class TrainingMarker
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public TrainingMarkerKind Kind { get; set; }
        public long StartMs { get; set; }
        /// <summary>Null if the end was not marked.</summary>
        public long? EndMs { get; set; }
    }
}
