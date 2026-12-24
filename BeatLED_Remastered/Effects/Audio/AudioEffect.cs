using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Lighting;
using BeatLED_Remastered.Services;

namespace BeatLED_Remastered.Effects.Audio
{
    /// <summary>
    /// Base of the audio reactive effects: brightness, sensitivity and a color spectrum.
    /// Abstract, so the effect registry does not list it.
    /// </summary>
    public abstract class AudioEffect : BaseEffect
    {
        public override string Type => "Audio reactive";

        [EffectParameter]
        public double Brightness { get { return field; } set { field = SetProperty(nameof(Brightness), value); } }

        /// <summary>How strongly the effect reacts to the audio, 1 is neutral.</summary>
        [EffectParameter]
        public double Sensitivity { get { return field; } set { field = SetProperty(nameof(Sensitivity), value); } }

        [EffectParameter]
        public ColorSpectrum Spectrum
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

        /// <summary>The color stops a new effect starts with.</summary>
        protected abstract ColorSpectrumLine[] DefaultColors { get; }

        /// <summary>Sets the defaults. Overrides call the base first, then set their own parameters.</summary>
        public override void Initialize()
        {
            Brightness = 1;
            Sensitivity = 1;
            if (Spectrum is null)
            {
                var spectrum = new ColorSpectrum();
                foreach (var stop in DefaultColors)
                    spectrum.Colors.Add(stop);
                Spectrum = spectrum;
            }
        }

        private void Spectrum_OnColorsChanged(object? sender, EventArgs args)
        {
            TriggerChange();
        }

        public override IEffectConfig Clone()
        {
            var clone = (AudioEffect)base.Clone();
            clone.Spectrum = Spectrum.Clone(); // otherwise both would edit the same colors
            return clone;
        }
    }

    /// <summary>
    /// Instance of an audio reactive effect. <see cref="Audio"/> is up to date when <see cref="Animate"/> runs.
    /// </summary>
    public abstract class AudioEffectInstance<TEffect> : BaseEffectInstance<TEffect> where TEffect : AudioEffect
    {
        protected AudioAnalyzer Audio { get; private set; } = null!;

        protected AudioEffectInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device) { }

        public override void Initialize()
        {
            Audio = new AudioAnalyzer().Start();
        }

        public override void Dispose()
        {
            Audio.Dispose();
        }

        protected sealed override void BeginFrame(double deltaSeconds)
        {
            Audio.Sensitivity = Effect.Sensitivity;
            Audio.Update(deltaSeconds);
            Animate(deltaSeconds);
        }

        /// <summary>Advances the animation by one frame.</summary>
        protected abstract void Animate(double deltaSeconds);

        /// <summary>Color of the effect's spectrum at 0..1, dimmed by <paramref name="intensity"/> and the brightness.</summary>
        protected RGB GetSpectrumColor(double spectrumPosition, double intensity) =>
            Effect.Spectrum.GetColorAtPosition((float)Math.Clamp(spectrumPosition, 0, 1)) * (Math.Max(intensity, 0) * Effect.Brightness);

        /// <summary>Folds the segment at its center: 0 in the middle, 1 at both ends.</summary>
        protected static double FromCenter(double position) => Math.Abs(2 * position - 1);

        /// <summary>Soft dot: 1 at the center, 0 from <paramref name="radius"/> on.</summary>
        protected static double Glow(double distance, double radius)
        {
            double value = Math.Max(0, 1 - Math.Abs(distance) / radius);
            return value * value * (3 - 2 * value);
        }
    }
}
