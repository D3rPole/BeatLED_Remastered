using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Services;

namespace BeatLED_Remastered.Effects.Audio
{
    /// <summary>
    /// Base of the audio reactive effects: brightness, sensitivity and a color spectrum.
    /// Abstract, so the effect registry does not list it.
    /// </summary>
    public abstract class AudioEffect : SpectrumEffect
    {
        public override string Type => "Audio reactive";
        public override bool UsesFFT => true;

        /// <summary>How strongly the effect reacts to the audio, 1 is neutral.</summary>
        [EffectParameter]
        public double Sensitivity { get { return field; } set { field = SetProperty(nameof(Sensitivity), value); } }

        public override void Initialize()
        {
            base.Initialize();
            Sensitivity = 1;
        }
    }

    /// <summary>
    /// Instance of an audio reactive effect. <see cref="Audio"/> is up to date when <see cref="Animate"/> runs.
    /// </summary>
    public abstract class AudioEffectInstance<TEffect> : SpectrumEffectInstance<TEffect> where TEffect : AudioEffect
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
    }
}
