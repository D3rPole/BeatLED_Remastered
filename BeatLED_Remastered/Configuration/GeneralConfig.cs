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
    }
}
