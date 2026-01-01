using Microsoft.AspNetCore.Components;

namespace BeatLED_Remastered.Services
{
    public interface IAudioCaptureService
    {
        public bool IsCapturing { get; }
        public EventHandler<float[][]> AudioDataAvailable { get; set; }
        public void StartCapture();
        public void StopCapture();
    }
}
