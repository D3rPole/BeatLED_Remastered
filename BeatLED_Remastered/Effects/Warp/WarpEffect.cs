using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Effects.Beat;
using BeatLED_Remastered.Lighting;
using BeatLED_Remastered.Services;

namespace BeatLED_Remastered.Effects.Warp
{
    /// <summary>Flight through the stars: every beat is a jump, louder music brings more stars and its tone colors them.</summary>
    public class WarpEffect : BeatEffect
    {
        public override string Name => "Warp";
        public override string Description => "Jumps to light speed on every beat";
        public override bool UsesFFT => true;

        /// <summary>Speed of the flight, 1 is normal.</summary>
        [EffectParameter]
        public double Speed { get { return field; } set { field = SetProperty(nameof(Speed), value); } }
        /// <summary>Number of stars, 1 is normal.</summary>
        [EffectParameter]
        public double Stars { get { return field; } set { field = SetProperty(nameof(Stars), value); } }

        public override Type ConfigComponent => typeof(WarpConfig);
        public override Type EffectInstance => typeof(WarpInstance);
        protected override ColorSpectrumLine[] DefaultColors =>
            [new(0, new(40, 60, 255)), new(0.5f, new(0, 210, 255)), new(1, new(255, 255, 255))];

        public override void Initialize()
        {
            base.Initialize();
            Speed = 1;
            Stars = 1;
        }
    }

    public class WarpInstance : BeatEffectInstance<WarpEffect>
    {
        private const int MaxStars = 80;

        private sealed record Star(int Side, double Color)
        {
            public double Distance { get; set; }
        }

        private readonly List<Star> stars = [];
        private double nextStar;
        private double speed;

        private readonly AudioAnalyzer audio = new AudioAnalyzer().Start();

        public WarpInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device) { }

        public override void Dispose() => audio.Dispose();

        protected override void Animate(double deltaSeconds)
        {
            audio.Idle = Idle;
            audio.Update(deltaSeconds);
            speed = Effect.Speed * Drive * (0.5 + 5 * Clock.Pulse(5) * Clock.Presence);

            // Things close by pass faster: the distance from the center grows exponentially.
            foreach (var star in stars)
                star.Distance *= Math.Exp(speed * deltaSeconds);
            stars.RemoveAll(star => Tail(star) > 1);

            nextStar += deltaSeconds * Effect.Stars * audio.Level * Drive * (4 + 5 * speed) * Clock.Presence;
            if (IsDrop)
                nextStar += 30;
            for (; nextStar >= 1; nextStar--)
            {
                if (stars.Count < MaxStars)
                    stars.Add(new Star(Random.Shared.Next(2) * 2 - 1, audio.Tone + 0.3 * (Random.Shared.NextDouble() - 0.5))
                    {
                        Distance = 0.03 + 0.12 * Random.Shared.NextDouble(),
                    });
            }
        }

        /// <summary>The faster, the longer the streak behind a star.</summary>
        private double Tail(Star star) => star.Distance * Math.Exp(-0.09 * speed);

        protected override RGB? GetColor(double position, int ledIndex)
        {
            int side = position < 0.5 ? -1 : 1;
            double distance = FromCenter(position);
            double radius = Math.Max(0.02, 2 * LedSpacing); // folding doubles the distance between LEDs
            RGB color = GetSpectrumColor(0.5, 0.7 * Glow(distance, 0.2) * Clock.Pulse(5) * Clock.Presence);
            foreach (var star in stars)
            {
                if (star.Side != side)
                    continue;
                double tail = Tail(star);
                double away = distance > star.Distance ? distance - star.Distance : Math.Max(tail - distance, 0);
                double glow = Glow(away, radius);
                if (glow <= 0)
                    continue;
                double along = star.Distance > tail ? Math.Clamp((distance - tail) / (star.Distance - tail), 0.25, 1) : 1;
                color += GetSpectrumColor(star.Color, glow * along * Math.Min(0.15 + star.Distance * 1.5, 1) * Clock.Presence);
            }
            return color;
        }
    }
}
