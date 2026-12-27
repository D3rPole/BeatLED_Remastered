using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Effects.Audio;
using BeatLED_Remastered.Lighting;

namespace BeatLED_Remastered.Effects.Shockwave
{
    /// <summary>Every beat sends a ring of light outwards over a faint bass glow.</summary>
    public class ShockwaveEffect : AudioEffect
    {
        public override string Name => "Shockwave";
        public override string Description => "Every beat sends out a ring of light";

        /// <summary>Segment lengths per second.</summary>
        [EffectParameter]
        public double Speed { get { return field; } set { field = SetProperty(nameof(Speed), value); } }
        /// <summary>Radius of the ring's glow, as a part of the segment.</summary>
        [EffectParameter]
        public double Width { get { return field; } set { field = SetProperty(nameof(Width), value); } }
        /// <summary>Start each wave at a random position instead of the center.</summary>
        [EffectParameter]
        public bool RandomOrigin { get { return field; } set { field = SetProperty(nameof(RandomOrigin), value); } }

        public override Type ConfigComponent => typeof(ShockwaveConfig);
        public override Type EffectInstance => typeof(ShockwaveInstance);
        protected override ColorSpectrumLine[] DefaultColors =>
            [new(0, new(0, 200, 255)), new(0.5f, new(140, 0, 255)), new(1, new(255, 0, 90))];

        public override void Initialize()
        {
            base.Initialize();
            Speed = 0.9;
            Width = 0.1;
            RandomOrigin = false;
        }
    }

    public class ShockwaveInstance : AudioEffectInstance<ShockwaveEffect>
    {
        private sealed record Wave(double Origin, double Color)
        {
            public double Radius { get; set; }
        }

        private const double IdleWaveSeconds = 2;

        private readonly List<Wave> waves = [];
        private double nextColor;
        private double sinceWave;

        public ShockwaveInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device) { }

        protected override void Animate(double deltaSeconds)
        {
            foreach (var wave in waves)
                wave.Radius += deltaSeconds * Effect.Speed * Drive;
            waves.RemoveAll(wave => wave.Radius >= 1);

            if (IsDrop)
            {
                // Three waves right after each other; a negative radius is a head start for the ones before.
                for (int i = 0; i < 3; i++)
                    waves.Add(new Wave(0.5, i / 2.0) { Radius = -0.15 * i });
            }

            // Without music there are no beats, so calm waves come by themselves.
            sinceWave += deltaSeconds;
            if (Audio.IsBeat || Idle >= 1 && sinceWave >= IdleWaveSeconds)
            {
                sinceWave = 0;
                waves.Add(new Wave(Effect.RandomOrigin ? Random.Shared.NextDouble() : 0.5, nextColor));
                nextColor = (nextColor + 0.381966) % 1; // golden ratio: neighbouring waves always differ clearly
            }
        }

        protected override RGB? GetColor(double position, int ledIndex)
        {
            // Faster waves are gone sooner; being wider makes up for it.
            double width = Math.Max(Effect.Width * Drive, LedSpacing);
            double background = nextColor + (Audio.Tone - nextColor) * Idle; // drifts instead of switching
            RGB color = GetSpectrumColor(background, (0.12 + 0.2 * Idle) * Audio.Bass);
            foreach (var wave in waves)
            {
                double glow = Glow(Math.Abs(position - wave.Origin) - wave.Radius, width);
                if (glow > 0)
                    color += GetSpectrumColor(wave.Color, glow * Math.Min(1 - wave.Radius, 1));
            }
            return color;
        }
    }
}
