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

        [EffectParameter]
        public double Power { get { return field; } set { field = SetProperty(value);fft?.SetPower(value); } }
        [EffectParameter]
        public double PeakRecovery { get { return field; } set { field = SetProperty(value);fft?.SetPeakRecovery(value); } }
        [EffectParameter]
        public double Brightness { get { return field; } set { field = SetProperty(value); } }
        [EffectParameter]
        public double ValueMultiplier { get { return field; } set { field = SetProperty(value); } }
        [EffectParameter]
        public bool EnableLog { get { return field; } set { field = SetProperty(value); fft?.EnableLog(value); } }
        [EffectParameter]
        public Lighting.ColorSpectrum Spectrum { get { return field; } set { field = SetProperty(value); } }

        EventHandler<double[]> handler = null;
        private double[] fftData;
        private Services.FFT fft;


        ~FFTEffect()
        {
            fft?.OnFFTUpdate -= handler;
            return;
        }

        public override void Initialize()
        {
            Brightness = 1;
            Power = 1;
            PeakRecovery = 0.01;
            ValueMultiplier = 3;
            EnableLog = true;
            if (Spectrum is null)
            {
                Spectrum = new();
                Spectrum.Colors.Add(new(0, new(255, 0, 0)));
                Spectrum.Colors.Add(new(1, new(0, 0, 255)));
            }
            Spectrum.OnColorsChanged += (object? sender, EventArgs e) => { TriggerChange(); };

            fft = new Services.FFT()
                .EnableHammingWindow(true)
                .EnableLog(EnableLog)
                .SetLength(1024)
                .SetPower(Power)
                .SetPeakRecovery(PeakRecovery)
                .SetFallRate(0.3);

            handler = ((o, e) =>
            {
                fftData = e;
            });

            fft.OnFFTUpdate += handler;
            fft.Start();
        }

        public override byte[] Render(WLED.Segment segment)
        {
            byte[] rgbs = new byte[segment.Length * 3];
            if (fftData == null)
                return rgbs;
            
            for (int i = 0; i < rgbs.Length / 3; i += 1)
            {
                float e = (float)(fftData[i] * ValueMultiplier);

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
