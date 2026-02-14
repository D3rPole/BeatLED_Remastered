using Microsoft.AspNetCore.Components;

namespace BeatLED_Remastered.Services
{
    public interface IAudioCaptureService
    {
        public bool IsCapturing { get; }
        public Action<float[][], double> AudioDataAvailable { get; set; }

        public void RestartAudioCapture();
    }
}
