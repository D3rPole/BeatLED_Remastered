namespace BeatLED_Remastered.Configuration
{
    public class AudioConfig
    {
        public int BufferSize { get; set; } = 1024;
        public string CaptureDeviceId { get; set; } = null;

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
