using BeatLED_Remastered.Connectivity.WLED;
using BeatLED_Remastered.Services;
using Microsoft.AspNetCore.Components;
using NAudio.CoreAudioApi;
using NAudio.Dsp;
using NAudio.Wave;
using System.Collections;
using System.Runtime.InteropServices;

namespace BeatLED_Remastered.Effects.FFT
{
    public class FFTEffect : BaseEffect
    {
        public override string Name => "FFT";

        public override string Description => "FFT Based Effect";

        public override string Type => "Audio reactive";

        public override Type ConfigComponent => typeof(FFTConfig);

        private float[] audio;
        private byte[] rightChannel;
        private WasapiCapture capture;

        IAudioCaptureService _audioCaptureService;
        public FFTEffect()
        {
            _audioCaptureService = Program.Services.GetService<IAudioCaptureService>();
            StartAudioCapture();
        }

        ~FFTEffect()
        {
            Dispose();
        }

        private void StartAudioCapture()
        {
            if(_audioCaptureService == null)
                return;
            if(_audioCaptureService.IsCapturing)
                return;

            _audioCaptureService.AudioDataAvailable += ((s, e) =>
            {
                // Assuming you want to use the first channel for FFT
                audio = e[0];
            });
            _audioCaptureService.StartCapture();
        }

        private void Dispose()
        {
            if(_audioCaptureService == null)
                return;
            if(_audioCaptureService.IsCapturing)
                _audioCaptureService.StopCapture();
        }

        public override IEffect Clone()
        {
            return new FFTEffect();
        }

        public override byte[] Render(WLED.Segment segment)
        {
            byte[] rgbs = new byte[segment.Length * 3];
            if (audio == null) return rgbs;

            // 1. Prepare your data (must be a power of 2)
            int fftLength = 1024;
            int m = (int)Math.Log(fftLength, 2); // Exponent (2^10 = 1024)
            Complex[] fftBuffer = new Complex[fftLength];
            if(audio.Length < fftLength)
            {
                return rgbs; // Not enough data
            }

            // 2. Fill the buffer with your audio samples
            for (int i = 0; i < fftLength; i++)
            {
                // Real part = audio sample, Imaginary part = 0
                fftBuffer[i].X = audio[i];
                fftBuffer[i].Y = 0;
            }

            // 3. Execute the FFT (true = forward transform)
            FastFourierTransform.FFT(true, m, fftBuffer);

            // 4. The 'fftBuffer' now contains the frequency data
            // To get the magnitude of a frequency bin:

            for (int i = 0; i < rgbs.Length / 3; i += 1)
            {
                double magnitude = Math.Sqrt(fftBuffer[i].X * fftBuffer[i].X + fftBuffer[i].Y * fftBuffer[i].Y);

                rgbs[segment.Reverse ? (segment.Length - 1) * 3 - i * 3 : i * 3] = (byte)(magnitude * magnitude * 100000);
            }
            return rgbs;
        }
    }
}
