namespace BeatLED_Remastered.Configuration
{
    public class GeneralConfig
    {
        public string BeatmapDirectory { get; set; }

        /// <summary>
        /// Switch all devices to the beatmap effect while a beatmap plays, and go back to the previous
        /// effects (and loop state) when playback stops or pauses.
        /// </summary>
        public bool AutoBeatmapEffect { get; set; } = true;

        public bool EnableOneClickDownloads { get; set; } = true;

        /// <summary>Show a popup on the Beatmaps page if the library has the same map in several folders.</summary>
        public bool WarnAboutDuplicates { get; set; } = true;

        public const int DefaultMinLightsPerMinute = 20;

        /// <summary>Beatmaps with fewer light events per minute of the song count as boring. Most have more than 200.</summary>
        public int MinLightsPerMinute { get; set; } = DefaultMinLightsPerMinute;
    }
}
