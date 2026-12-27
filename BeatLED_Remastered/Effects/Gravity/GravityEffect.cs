using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Effects.Audio;
using BeatLED_Remastered.Lighting;

namespace BeatLED_Remastered.Effects.Gravity
{
    /// <summary>A level meter that throws a ball: the bar kicks it up, gravity pulls it back down.</summary>
    public class GravityEffect : AudioEffect
    {
        public override string Name => "Gravity";
        public override string Description => "Level meter with a ball bouncing on top";

        /// <summary>Acceleration of the ball in segment lengths per second squared.</summary>
        [EffectParameter]
        public double Pull { get { return field; } set { field = SetProperty(nameof(Pull), value); } }
        /// <summary>How hard a rising bar throws the ball.</summary>
        [EffectParameter]
        public double Bounce { get { return field; } set { field = SetProperty(nameof(Bounce), value); } }
        /// <summary>Grow from the center to both ends instead of from the start.</summary>
        [EffectParameter]
        public bool Centered { get { return field; } set { field = SetProperty(nameof(Centered), value); } }

        public override Type ConfigComponent => typeof(GravityConfig);
        public override Type EffectInstance => typeof(GravityInstance);
        protected override ColorSpectrumLine[] DefaultColors =>
            [new(0, new(0, 255, 60)), new(0.6f, new(255, 200, 0)), new(1, new(255, 0, 0))];

        public override void Initialize()
        {
            base.Initialize();
            Pull = 1.5;
            Bounce = 0.5;
            Centered = true;
        }
    }

    public class GravityInstance : AudioEffectInstance<GravityEffect>
    {
        private double bar;
        private double ball;
        private double ballVelocity;

        public GravityInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device) { }

        protected override void Animate(double deltaSeconds)
        {
            bar = Math.Min(Audio.Level * (0.4 + 0.5 * Drive), 1) * 0.9; // leaves the ball some room to fly

            ballVelocity -= Effect.Pull * Drive * deltaSeconds;
            ball += ballVelocity * deltaSeconds;
            if (ball <= bar)
            {
                double push = bar - ball;
                ball = bar;
                ballVelocity = Math.Min(push * 8, 1.2) * Effect.Bounce * Drive;
            }
            if (ball > 1)
            {
                ball = 1;
                ballVelocity = Math.Min(ballVelocity, 0);
            }
        }

        protected override RGB? GetColor(double position, int ledIndex)
        {
            double height = Effect.Centered ? FromCenter(position) : position;
            double spacing = Effect.Centered ? 2 * LedSpacing : LedSpacing; // folding doubles the distance

            // The LED at the tip fades in, so the bar moves smoothly even on short strips.
            double fill = Math.Clamp((bar - height) / spacing, 0, 1);
            RGB color = GetSpectrumColor(height, fill * (0.35 + 0.65 * Audio.Level));

            if (ball > 0.01)
            {
                double glow = Glow(height - ball, Math.Max(0.03, spacing * 1.5));
                color += new RGB(255, 255, 255) * (glow * Math.Min(Effect.Brightness, 1) * (1 - 0.6 * Idle));
            }
            return color;
        }
    }
}
