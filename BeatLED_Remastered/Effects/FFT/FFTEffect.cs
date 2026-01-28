using BeatLED_Remastered.Components.Elements.ConfigComponents;
using BeatLED_Remastered.Connectivity.WLED;
using BeatLED_Remastered.Services;
using Microsoft.AspNetCore.Components;
using NAudio.CoreAudioApi;
using NAudio.Dsp;
using NAudio.Wave;
using Newtonsoft.Json.Linq;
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
        public double Power { get { return field; } set { field = SetProperty(value); } }
        public double PeakRecovery { get { return field; } set { field = SetProperty(value); } }
        public double Brightness { get { return field; } set { field = SetProperty(value); } }
        public Lighting.ColorSpectrum Spectrum { get { return field; } set { field = SetProperty(value); } }
        private double peakValue = 0;
        EventHandler<float[][]> handler = null;

        private IAudioCaptureService _audioCaptureService;

        ~FFTEffect()
        {
            if (_audioCaptureService == null)
                return;
            _audioCaptureService.AudioDataAvailable -= handler;
        }

        public override void Initialize()
        {
            Brightness = 1;
            Power = 1;
            PeakRecovery = 0.01;
            if (Spectrum is null)
            {
                Spectrum = new();
                Spectrum.Colors.Add(new(0, new(255, 0, 0)));
                Spectrum.Colors.Add(new(1, new(0, 0, 255)));
            }
            Spectrum.OnColorsChanged += (object? sender, EventArgs e) => { TriggerChange(); };
            _audioCaptureService = Program.Services.GetService<IAudioCaptureService>();
            StartAudioCapture();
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

            peakValue *= (1 - PeakRecovery);

            foreach (Complex value in fftBuffer)
            {
                double magnitude = Math.Sqrt(value.X * value.X + value.Y * value.Y);
                double e = Math.Pow(magnitude, Power);
                if (e > peakValue)
                {
                    peakValue = magnitude;
                }
            }
            
            for (int i = 0; i < rgbs.Length / 3; i += 1)
            {
                double magnitude = Math.Sqrt(fftBuffer[i].X * fftBuffer[i].X + fftBuffer[i].Y * fftBuffer[i].Y);
                double e = Math.Pow(magnitude, Power);

                e = e / peakValue;

                var color = Spectrum.GetColorAtPosition((float)e);
                rgbs[segment.Reverse ? (segment.Length - 1) * 3 - i * 3 : i * 3] = (byte)(Math.Min(255,e * color.R * Brightness));
                rgbs[segment.Reverse ? (segment.Length - 1) * 3 - i * 3 : i * 3 + 1] = (byte)(Math.Min(255, e * color.G * Brightness));
                rgbs[segment.Reverse ? (segment.Length - 1) * 3 - i * 3 : i * 3 + 2] = (byte)(Math.Min(255, e * color.B * Brightness));
            }
            return rgbs;
        }

        public override IEffect Clone()
        {
            FFTEffect clone = (FFTEffect)base.Clone();
            clone.Spectrum = this.Spectrum.Clone();
            clone.Initialize();
            return clone;
        }
    }
}
