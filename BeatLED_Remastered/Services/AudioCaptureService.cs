using Microsoft.AspNetCore.Components;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace BeatLED_Remastered.Services
{
    public class AudioCaptureService : IAudioCaptureService
    {
        public bool IsCapturing => captureCount > 0;

        public int captureCount;
        public EventHandler<float[][]> AudioDataAvailable { get ; set ; }

        private readonly IConfigService _configService;
        private WasapiCapture capture;
        public AudioCaptureService(IConfigService configService)
        {
            _configService = configService;
            StartCapture();
        }

        private void StartCapture()
        {

            var device = _configService.GetMMDevice();
            capture = new WasapiLoopbackCapture(device);
            var waveProvider = new BufferedWaveProvider(capture.WaveFormat);
            var sampleProvider = waveProvider.ToSampleProvider();

            capture.DataAvailable += (s, e) =>
            {
                // Add raw bytes to the buffer
                waveProvider.AddSamples(e.Buffer, 0, e.BytesRecorded);
                if(e.BytesRecorded == 0)
                    return;

                // Calculate sample counts
                int channels = capture.WaveFormat.Channels;
                int samplesAvailable = waveProvider.BufferedBytes / (capture.WaveFormat.BitsPerSample / 8);
                int samplesPerChannel = samplesAvailable / channels;

                // Create a temporary interleaved float buffer
                float[] interleavedBuffer = new float[samplesAvailable];
                int samplesRead = sampleProvider.Read(interleavedBuffer, 0, samplesAvailable);

                // 3. De-interleave into your per-channel arrays
                float[][] channelData = new float[channels][];
                for (int ch = 0; ch < channels; ch++)
                    channelData[ch] = new float[samplesRead / channels];

                for (int i = 0; i < samplesRead / channels; i++)
                {
                    for (int ch = 0; ch < channels; ch++)
                    {
                        channelData[ch][i] = interleavedBuffer[i * channels + ch];
                    }
                }
                AudioDataAvailable?.Invoke(this,channelData);
            };

            capture.StartRecording();

        }

        ~AudioCaptureService()
        {
            capture.StopRecording();
            capture.Dispose();
        }
    }
}
