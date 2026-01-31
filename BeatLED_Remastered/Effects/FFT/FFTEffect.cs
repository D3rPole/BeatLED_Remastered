using BeatLED_Remastered.Components.Elements.ConfigComponents;
using BeatLED_Remastered.Configuration;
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

        [EffectParameter]
        public double Power { get { return field; } set { field = SetProperty(value); } }
        [EffectParameter]
        public double PeakRecovery { get { return field; } set { field = SetProperty(value); } }
        [EffectParameter]
        public double Brightness { get { return field; } set { field = SetProperty(value); } }
        [EffectParameter]
        public double ValueMultiplier { get { return field; } set { field = SetProperty(value); } }
        [EffectParameter]
        public bool EnableLog { get { return field; } set { field = SetProperty(value); } }
        [EffectParameter]
        public Lighting.ColorSpectrum Spectrum { get { return field; } set { field = SetProperty(value); } }


        public double peakValue = 0;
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
            ValueMultiplier = 10;
            EnableLog = true;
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
                double p = (double)i / fftLength;
                double mul = 0.5 * (1 - Math.Cos(p * Math.PI));
                // Real part = audio sample, Imaginary part = 0
                fftBuffer[i].X = (float)(audioCopy[i] * mul);
                fftBuffer[i].Y = 0;
            }

            FastFourierTransform.FFT(true, m, fftBuffer);

            //double peak = 1.5;

            double[] correctedMagnitude = new double[fftBuffer.Length];
            int index = 0;
            foreach (Complex value in fftBuffer)
            {
                double magnitude = Math.Sqrt(value.X * value.X + value.Y * value.Y);
                double e = Math.Pow(magnitude, Power) * ValueMultiplier * ValueMultiplier;
                if(EnableLog)
                    e *= Math.Log(index + 1);
                correctedMagnitude[index] = e;
                index++;
            }

            for (int i = 0; i < rgbs.Length / 3; i += 1)
            {
                float e = (float)(correctedMagnitude[i]);

                var color = Spectrum.GetColorAtPosition((float)e);
                rgbs[segment.Reverse ? (segment.Length - 1) * 3 - i * 3 : i * 3] = (byte)(Math.Min(255,e * color.R * Brightness));
                rgbs[segment.Reverse ? (segment.Length - 1) * 3 - i * 3 + 1 : i * 3 + 1] = (byte)(Math.Min(255, e * color.G * Brightness));
                rgbs[segment.Reverse ? (segment.Length - 1) * 3 - i * 3 + 2 : i * 3 + 2] = (byte)(Math.Min(255, e * color.B * Brightness));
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
