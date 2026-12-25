using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Effects.Audio;
using BeatLED_Remastered.Lighting;

namespace BeatLED_Remastered.Effects.Aurora
{
    /// <summary>Slow drifting curtains of light: bass makes them swell, mids push them along, treble shimmers.</summary>
    public class AuroraEffect : AudioEffect
    {
        public override string Name => "Aurora";
        public override string Description => "Northern lights that breathe with the music";

        [EffectParameter]
        public double Speed { get { return field; } set { field = SetProperty(nameof(Speed), value); } }
        /// <summary>Number of curtains along the segment.</summary>
        [EffectParameter]
        public double Curtains { get { return field; } set { field = SetProperty(nameof(Curtains), value); } }
        /// <summary>Strength of the treble shimmer.</summary>
        [EffectParameter]
        public double Shimmer { get { return field; } set { field = SetProperty(nameof(Shimmer), value); } }

        public override Type ConfigComponent => typeof(AuroraConfig);
        public override Type EffectInstance => typeof(AuroraInstance);
        protected override ColorSpectrumLine[] DefaultColors =>
            [new(0, new(0, 255, 90)), new(0.55f, new(0, 160, 200)), new(1, new(150, 0, 255))];

        public override void Initialize()
        {
            base.Initialize();
            Speed = 1;
            Curtains = 3;
            Shimmer = 0.5;
        }
    }

    public class AuroraInstance : AudioEffectInstance<AuroraEffect>
    {
        private double drift = Random.Shared.NextDouble() * 100; // segments do not move in lockstep
        private double shimmerPhase;

        public AuroraInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device) { }

        protected override void Animate(double deltaSeconds)
        {
            Audio.ReleaseSeconds = 0.6; // swell and breathe instead of flicker
            drift += deltaSeconds * Effect.Speed * Drive * Drive * (0.25 + 1.5 * Audio.Mid);
            shimmerPhase += deltaSeconds * 14 * Drive;
        }

        protected override RGB? GetColor(double position, int ledIndex)
        {
            // Two sine layers that bend each other never visibly repeat.
            double x = position * Math.PI * 2 * Effect.Curtains;
            double curtain = 0.5 + 0.5 * Math.Sin(x + drift + 1.6 * Math.Sin(x * 0.37 - drift * 0.6));
            double hue = 0.5 + 0.5 * Math.Sin(x * 0.31 - drift * 0.45 + 1.2 * Math.Sin(x * 0.17 + drift * 0.3));

            double intensity = curtain * curtain * (0.15 + 0.85 * Audio.Bass);
            double sparkle = Math.Sin(position * 97 + shimmerPhase) * Math.Sin(position * 61 - shimmerPhase * 0.73);
            intensity += Math.Max(0, sparkle) * curtain * Audio.Treble * Effect.Shimmer * Drive;
            return GetSpectrumColor(hue, Math.Min(intensity, 1));
        }
    }
}
