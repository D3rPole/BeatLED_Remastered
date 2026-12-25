using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Lighting;

namespace BeatLED_Remastered.Effects.FFT
{
    public class FFTEffect : BaseEffect
    {
        public override string Name => "FFT";

        public override string Description => "FFT Based Effect";

        public override string Type => "Audio reactive";
        public override bool UsesFFT => true;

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
        /// <summary>Frequency in Hz shown at the end of the segment (the start is 0 Hz).</summary>
        [EffectParameter]
        public double MaxFrequency { get { return field; } set { field = SetProperty(nameof(MaxFrequency), value); } }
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
            MaxFrequency = 5000;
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

    public class FFTInstance : BaseEffectInstance<FFTEffect>
    {
        // Set on the audio capture thread; every update is a new array, so swapping the reference is enough.
        private volatile double[]? fftData;
        private double[]? frameData;
        private double binsPerPosition;
        private Services.FFT? fft;

        public FFTInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device)
        {
        }

        public override void Initialize()
        {
            fft = new Services.FFT()
                .EnableHammingWindow(true)
                .EnableLog(Effect.EnableLog)
                .SetLength(1024)
                .SetPower(Effect.Power)
                .SetPeakRecovery(Effect.PeakRecovery);
            fft.OnFFTUpdate += FFT_OnFFTUpdate;
            fft.Start();
            Effect.OnChanged += FftEffect_OnChanged;
        }

        private void FFT_OnFFTUpdate(object? sender, double[] data)
        {
            fftData = data;
        }

        private void FftEffect_OnChanged(EffectParameterChangedEventArgs args)
        {
            switch (args.Field)
            {
                case nameof(FFTEffect.Power):
                    fft?.SetPower((double)args.Value!);
                    break;
                case nameof(FFTEffect.PeakRecovery):
                    fft?.SetPeakRecovery((double)args.Value!);
                    break;
                case nameof(FFTEffect.EnableLog):
                    fft?.EnableLog((bool)args.Value!);
                    break;
            }
        }

        public override void Dispose()
        {
            if (fft is null)
                return;

            fft.OnFFTUpdate -= FFT_OnFFTUpdate;
            Effect.OnChanged -= FftEffect_OnChanged;
            fft.Dispose();
            fft = null;
        }

        protected override void BeginFrame(double deltaSeconds)
        {
            frameData = fftData;
            var source = fft; // can be disposed from the UI thread meanwhile
            if (frameData is null || source is null)
                return;

            // Only the first half of the bins is usable, the second half mirrors it.
            double binWidth = (double)source.SampleRate / frameData.Length;
            binsPerPosition = Math.Min(Effect.MaxFrequency / binWidth, frameData.Length / 2 - 1);
        }

        protected override RGB? GetColor(double position, int ledIndex)
        {
            if (frameData is null)
                return null;

            double bin = position * binsPerPosition;
            int lower = (int)bin;
            double value = frameData[lower] + (frameData[lower + 1] - frameData[lower]) * (bin - lower);

            float e = (float)(value * Effect.ValueMultiplier);
            double brightness = e * Effect.Brightness;
            var color = Effect.Spectrum.GetColorAtPosition(e);
            return new RGB(
                (byte)Math.Min(255, color.R * brightness),
                (byte)Math.Min(255, color.G * brightness),
                (byte)Math.Min(255, color.B * brightness));
        }
    }
}
