using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Effects.Audio;
using BeatLED_Remastered.Lighting;

namespace BeatLED_Remastered.Effects.Stardust
{
    /// <summary>Hi-hats and cymbals scatter twinkling stars over a deep bass nebula; beats set off a burst.</summary>
    public class StardustEffect : AudioEffect
    {
        public override string Name => "Stardust";
        public override string Description => "Treble scatters stars over a bass glow";

        /// <summary>Stars per second at full treble.</summary>
        [EffectParameter]
        public double Density { get { return field; } set { field = SetProperty(nameof(Density), value); } }
        /// <summary>Seconds until a star has burnt out.</summary>
        [EffectParameter]
        public double Lifetime { get { return field; } set { field = SetProperty(nameof(Lifetime), value); } }
        /// <summary>Brightness of the bass glow behind the stars.</summary>
        [EffectParameter]
        public double Nebula { get { return field; } set { field = SetProperty(nameof(Nebula), value); } }

        public override Type ConfigComponent => typeof(StardustConfig);
        public override Type EffectInstance => typeof(StardustInstance);
        protected override ColorSpectrumLine[] DefaultColors =>
            [new(0, new(40, 0, 160)), new(0.5f, new(0, 140, 255)), new(1, new(255, 220, 180))];

        public override void Initialize()
        {
            base.Initialize();
            Density = 40;
            Lifetime = 0.7;
            Nebula = 0.3;
        }
    }

    public class StardustInstance : AudioEffectInstance<StardustEffect>
    {
        private const int MaxStars = 150;
        private const int StarsPerBeat = 6;
        private const int StarsPerDrop = 60;

        private sealed record Star(double Position, double Drift, double Color)
        {
            public double Age { get; set; }
        }

        private readonly List<Star> stars = [];
        private double pendingStars;
        private double nebulaPhase;

        public StardustInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device) { }

        protected override void Animate(double deltaSeconds)
        {
            nebulaPhase += deltaSeconds * 0.5 * Drive;
            foreach (var star in stars)
                star.Age += deltaSeconds;
            stars.RemoveAll(star => star.Age >= Effect.Lifetime);

            pendingStars += Audio.Treble * Audio.Treble * Effect.Density * Drive * Drive * deltaSeconds;
            if (Audio.IsBeat)
                pendingStars += StarsPerBeat * Drive;
            if (IsDrop)
                pendingStars += StarsPerDrop;
            for (; pendingStars >= 1; pendingStars--)
            {
                if (stars.Count < MaxStars)
                    stars.Add(new Star(Random.Shared.NextDouble(), (Random.Shared.NextDouble() - 0.5) * 0.06, 0.4 + 0.6 * Random.Shared.NextDouble()));
            }
        }

        protected override RGB? GetColor(double position, int ledIndex)
        {
            double cloud = 0.6 + 0.4 * Math.Sin(position * 9 + nebulaPhase) * Math.Sin(position * 4 - nebulaPhase * 0.7);
            RGB color = GetSpectrumColor(0.3 * cloud, Effect.Nebula * cloud * Audio.Bass);

            double radius = Math.Max(0.012, LedSpacing); // never so small that a star falls between two LEDs
            foreach (var star in stars)
            {
                double glow = Glow(position - star.Position - star.Drift * star.Age, radius);
                if (glow <= 0)
                    continue;
                double life = 1 - star.Age / Math.Max(Effect.Lifetime, 0.01);
                color += GetSpectrumColor(star.Color, glow * life * life);
            }
            return color;
        }
    }
}
