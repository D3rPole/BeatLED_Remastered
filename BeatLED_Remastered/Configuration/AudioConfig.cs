namespace BeatLED_Remastered.Configuration
{
    public class AudioConfig
    {
        public int BufferSize { get; set; } = 1024;
        public string CaptureDeviceId { get; set; } = null;

        public const double DefaultLookAheadSeconds = 1.5, MinLookAheadSeconds = 0.5, MaxLookAheadSeconds = 10;

        /// <summary>
        /// Listen to a virtual audio cable and play its sound on the speakers later, so effects can know the music
        /// before it is heard. Off: listen live to <see cref="CaptureDeviceId"/>.
        /// </summary>
        public bool LookAhead { get; set; }
        /// <summary>Output device of the virtual cable, into which the music player plays.</summary>
        public string? CableDeviceId { get; set; }
        /// <summary>Speakers for the delayed sound. Null: <see cref="CaptureDeviceId"/>.</summary>
        public string? PlaybackDeviceId { get; set; }
        public double LookAheadSeconds { get; set; } = DefaultLookAheadSeconds;

        public AudioConfig() {
            if(CaptureDeviceId == null)
            {
                var enumerator = new NAudio.CoreAudioApi.MMDeviceEnumerator();
                var defaultDevice = enumerator.GetDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Render, NAudio.CoreAudioApi.Role.Multimedia);
                CaptureDeviceId = defaultDevice.ID;
            }
        }
    }
}
