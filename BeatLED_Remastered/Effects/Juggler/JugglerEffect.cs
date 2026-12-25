using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Effects.Beat;
using BeatLED_Remastered.Lighting;

namespace BeatLED_Remastered.Effects.Juggler
{
    /// <summary>Juggles glowing balls. One of them hits the ground on every beat.</summary>
    public class JugglerEffect : BeatEffect
    {
        public override string Name => "Juggler";
        public override string Description => "Juggles balls that land exactly on the beat";

        /// <summary>Balls in the air. Each one stays up for as many beats.</summary>
        [EffectParameter]
        public int Balls { get { return field; } set { field = SetProperty(nameof(Balls), value); } }
        /// <summary>Radius of a ball, as a part of the segment.</summary>
        [EffectParameter]
        public double Size { get { return field; } set { field = SetProperty(nameof(Size), value); } }

        public override Type ConfigComponent => typeof(JugglerConfig);
        public override Type EffectInstance => typeof(JugglerInstance);
        protected override ColorSpectrumLine[] DefaultColors =>
            [new(0, new(255, 40, 0)), new(0.5f, new(255, 200, 0)), new(1, new(0, 180, 255))];

        public override void Initialize()
        {
            base.Initialize();
            Balls = 3;
            Size = 0.05;
        }
    }

    public class JugglerInstance : BeatEffectInstance<JugglerEffect>
    {
        private const int TrailLength = 6;

        // Refreshed every frame: where the balls and their trails are.
        private readonly List<(double Height, double Color, double Intensity)> dots = [];
        private double landingColor;

        public JugglerInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device) { }

        protected override void Animate(double deltaSeconds)
        {
            dots.Clear();
            int balls = Math.Max(Effect.Balls, 1);
            for (int ball = 0; ball < balls; ball++)
            {
                double color = balls > 1 ? ball / (double)(balls - 1) : 0.5;
                if (Mod(Clock.Beat + ball, balls) == 0)
                    landingColor = color;
                for (int step = 0; step < TrailLength; step++)
                {
                    double flight = (Clock.Position - step * 0.03 + ball) / balls;
                    double way = flight - Math.Floor(flight);
                    double top = 0.65 + 0.35 * Hash((int)Math.Floor(flight), ball); // no throw is like the last
                    dots.Add((4 * way * (1 - way) * Math.Min(top * (0.4 + 0.6 * Drive), 1), color, Math.Pow(0.5, step)));
                }
            }
        }

        protected override RGB? GetColor(double position, int ledIndex)
        {
            double radius = Math.Max(Effect.Size, LedSpacing);
            RGB color = GetSpectrumColor(landingColor, 0.8 * Glow(position, 4 * radius) * Clock.Pulse(5) * Clock.Presence);
            foreach (var (height, ballColor, intensity) in dots)
            {
                double glow = Glow(position - radius / 2 - height * (1 - radius), radius);
                if (glow > 0)
                    color += GetSpectrumColor(ballColor, glow * intensity * Clock.Presence);
            }
            return color;
        }
    }
}
