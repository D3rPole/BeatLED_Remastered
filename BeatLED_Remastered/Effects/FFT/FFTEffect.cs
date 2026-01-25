using BeatLED_Remastered.Components.Elements.ConfigComponents;
using BeatLED_Remastered.Connectivity.WLED;
using BeatLED_Remastered.Services;
using Microsoft.AspNetCore.Components;
using NAudio.CoreAudioApi;
using NAudio.Dsp;
using NAudio.Wave;
using System.Collections;
using System.Reflection.Metadata;
using System.Runtime.InteropServices;

namespace BeatLED_Remastered.Effects.FFT
{
    public class FFTEffect : BaseEffect
    {
        public override string Name => "FFT";

        public override string Description => "FFT Based Effect";

        public override string Type => "Audio reactive";

        public override Type ConfigComponent => typeof(FFTConfig);

        private readonly object _arrayLock = new object();
        private float[] audio;
        public double Magnitude { get { return field; } set { field = SetProperty(value); } }
        public double Power { get { return field; } set { field = SetProperty(value); } }
        public double MaxValue { get { return field; } set { field = SetProperty(value); } }
        public double PeakRecovery { get { return field; } set { field = SetProperty(value); } }
        public Lighting.ColorSpectrum Spectrum { get { return field; } set { field = SetProperty(value); } }
        private double peakValue = 0;
        EventHandler<float[][]> handler = null;



        private IAudioCaptureService _audioCaptureService;
        public FFTEffect()
        {

        }

        ~FFTEffect()
        {
            if (_audioCaptureService == null)
                return;
            _audioCaptureService.AudioDataAvailable -= handler;
        }

        private void StartAudioCapture()
        {
            if (_audioCaptureService == null)
                return;
            if (_audioCaptureService.IsCapturing)
                return;

            handler = ((s, e) =>
            {
                lock (_arrayLock)
                {
                    var arr = e[0];
                    if (audio == null || audio.Length != arr.Length)
                    {
                        audio = new float[arr.Length];
                    }
                    Array.Copy(arr, audio, audio.Length);
                }
            });
            _audioCaptureService.AudioDataAvailable += handler;
        }

        public override byte[] Render(WLED.Segment segment)
        {
            byte[] rgbs = new byte[segment.Length * 3];
            int fftLength = 1024;

            float[] audioCopy;
            lock (_arrayLock)
            {
                if (audio == null) return rgbs;
                if (audio.Length < fftLength) return rgbs;
                audioCopy = new float[audio.Length];
                Array.Copy(audio, audioCopy, audio.Length);
            }

            int m = (int)Math.Log(fftLength, 2); // Exponent (2^10 = 1024)
            Complex[] fftBuffer = new Complex[fftLength];
            if (audioCopy.Length < fftLength)
            {
                return rgbs; // Not enough data
            }

            for (int i = 0; i < fftLength; i++)
            {
                // Real part = audio sample, Imaginary part = 0
                fftBuffer[i].X = audioCopy[i];
                fftBuffer[i].Y = 0;
            }

            FastFourierTransform.FFT(true, m, fftBuffer);

            for (int i = 0; i < rgbs.Length / 3; i += 1)
            {
                double magnitude = Math.Sqrt(fftBuffer[i].X * fftBuffer[i].X + fftBuffer[i].Y * fftBuffer[i].Y);
                double e = Math.Min(MaxValue * 10, Math.Max(0, (Math.Pow(magnitude * Magnitude, Power))));

                e = e * (1 - PeakRecovery);
                if (e > peakValue)
                    peakValue = e;
                e = MaxValue * e / peakValue;
                

                if (e > 200)
                {

                    if (e > 400)
                    {
                        rgbs[segment.Reverse ? (segment.Length - 1) * 3 - i * 3 : i * 3 + 2] = (byte)(e - 400);
                    }
                    else
                    {
                        rgbs[segment.Reverse ? (segment.Length - 1) * 3 - i * 3 : i * 3 + 1] = (byte)(e - 200);
                    }
                }
                else
                {
                    rgbs[segment.Reverse ? (segment.Length - 1) * 3 - i * 3 : i * 3] = (byte)(e);
                }
            }
            return rgbs;
        }

        public override void Initialize()
        {
            Magnitude = 10000;
            Power = 2;
            MaxValue = 10000;
            PeakRecovery = 0.01;
            Spectrum = new();
            Spectrum.Colors.Add(new(0, new(255,0,0)));
            Spectrum.Colors.Add(new(0.5f, new(0, 255, 0)));
            Spectrum.Colors.Add(new(1, new(0, 0, 255)));
            _audioCaptureService = Program.Services.GetService<IAudioCaptureService>();
            StartAudioCapture();
        }
    }
}
