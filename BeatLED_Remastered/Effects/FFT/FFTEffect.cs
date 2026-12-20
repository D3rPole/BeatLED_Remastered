using BeatLED_Remastered.Components.Elements.ConfigComponents;
using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Connectivity.WLED;
using BeatLED_Remastered.Effects.Strobe;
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
        public double Power { get { return field; } set { field = SetProperty(nameof(Power), value); } }
        [EffectParameter]
        public double PeakRecovery { get { return field; } set { field = SetProperty(nameof(PeakRecovery), value); } }
        [EffectParameter]
        public double Brightness { get { return field; } set { field = SetProperty(nameof(Brightness), value); } }
        [EffectParameter]
        public double ValueMultiplier { get { return field; } set { field = SetProperty(nameof(ValueMultiplier), value); } }
        [EffectParameter]
        public bool EnableLog { get { return field; } set { field = SetProperty(nameof(EnableLog), value); } }
        [EffectParameter]
        public Lighting.ColorSpectrum Spectrum
        {
            get { return field; }
            set
            {
                if (ReferenceEquals(field, value))
                    return;

                if (field is not null)
                    field.OnColorsChanged -= Spectrum_OnColorsChanged;

                field = SetProperty(nameof(Spectrum), value);
                if (field is not null)
                    field.OnColorsChanged += Spectrum_OnColorsChanged;
            }
        }

        public override Type EffectInstance => typeof(FFTInstance);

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
        }

        private void Spectrum_OnColorsChanged(object? sender, EventArgs args)
        {
            TriggerChange();
        }

        public override IEffectConfig Clone()
        {
            FFTEffect clone = (FFTEffect)base.Clone();
            clone.Spectrum = this.Spectrum.Clone();
            clone.Initialize();
            return clone;
        }
    }

    public class FFTInstance : BaseEffectInstance
    {
        public double peakValue = 0;
        private double[] fftData;
        private Services.FFT? fft;

        public FFTInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device)
        {
        }

        FFTEffect? fftEffect
        {
            get
            {
                if (field == null)
                {
                    if (EffectConfig is FFTEffect effect)
                        field = effect;
                }
                return field;
            }
        }

        public override void Initialize()
        {
            fft = new Services.FFT().EnableHammingWindow(true).EnableLog(true).SetLength(1024).SetPower(1);
            fft.OnFFTUpdate += FFT_OnFFTUpdate;
            fft.Start();
            fftEffect?.OnChanged += FftEffect_OnChanged;
        }

        private void FFT_OnFFTUpdate(object? sender, double[] data)
        {
            fftData = data;
        }

        private void FftEffect_OnChanged(EffectParameterChangedEventArgs args)
        {
            switch(args.Field)
            {
                case nameof(FFTEffect.Power):
                    fft?.SetPower((double)args.Value);
                    break;
                case nameof(FFTEffect.PeakRecovery):
                    fft?.SetPeakRecovery((double)args.Value);
                    break;
                case nameof(FFTEffect.EnableLog):
                    fft?.EnableLog((bool)args.Value);
                    break;
            }
        }

        public override void Dispose()
        {
            if (fft is null)
                return;

            fft.OnFFTUpdate -= FFT_OnFFTUpdate;
            if (fftEffect is not null)
                fftEffect.OnChanged -= FftEffect_OnChanged;
            fft.Dispose();
            fft = null;
        }

        public override void Render(byte[] buffer)
        {
            double brightness = fftEffect?.Brightness ?? 1.0;
            double multiplier = fftEffect?.ValueMultiplier ?? 1.0f;
            if (fftData == null)
                return;

            for (int i = 0; i < segment.Length; i += 1)
            {
                float e = (float)(fftData[i] * multiplier);

                var color = fftEffect?.Spectrum.GetColorAtPosition((float)e);
                buffer[segment.Start * 3 + (segment.Reverse ? (segment.Length - 1) * 3 - i * 3 : i * 3)] = (byte)(Math.Min(255, e * color.R * brightness));
                buffer[segment.Start * 3 + (segment.Reverse ? (segment.Length - 1) * 3 - i * 3 + 1 : i * 3 + 1)] = (byte)(Math.Min(255, e * color.G * brightness));
                buffer[segment.Start * 3 + (segment.Reverse ? (segment.Length - 1) * 3 - i * 3 + 2 : i * 3 + 2)] = (byte)(Math.Min(255, e * color.B * brightness));
            }
        }
    }
}
