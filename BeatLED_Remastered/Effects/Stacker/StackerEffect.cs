using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Effects.Beat;
using BeatLED_Remastered.Lighting;

namespace BeatLED_Remastered.Effects.Stacker
{
    /// <summary>Drops a block per beat. It lands on the next beat; a full stack blows up.</summary>
    public class StackerEffect : BeatEffect
    {
        public override string Name => "Stacker";
        public override string Description => "Stacks a block per beat until the tower bursts";

        /// <summary>Blocks, and so beats, until the stack is full.</summary>
        [EffectParameter]
        public int Blocks { get { return field; } set { field = SetProperty(nameof(Blocks), value); } }

        /// <summary>Segment lengths a block falls per beat in usual parts.</summary>
        internal const double UsualSpeed = 1.25;
        /// <summary>At least 1, so that a block can cross the whole segment within its beat.</summary>
        internal const double SlowestSpeed = 1;
        /// <summary>Blocks fall faster from here on.</summary>
        protected override IEnumerable<double> DriveMarks => [SlowestSpeed / UsualSpeed];

        public override Type ConfigComponent => typeof(StackerConfig);
        public override Type EffectInstance => typeof(StackerInstance);
        protected override ColorSpectrumLine[] DefaultColors =>
            [new(0, new(120, 0, 255)), new(0.5f, new(255, 0, 120)), new(1, new(255, 170, 0))];

        public override void Initialize()
        {
            base.Initialize();
            Blocks = 16;
        }
    }

    public class StackerInstance : BeatEffectInstance<StackerEffect>
    {
        // Same for every height of the stack.
        private double speed = StackerEffect.UsualSpeed;

        public StackerInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device) { }

        protected override void Animate(double deltaSeconds)
        {
            // Once per beat, or a falling block would jump when the energy changes.
            if (Clock.IsBeat)
                speed = Math.Max(StackerEffect.UsualSpeed * Drive, StackerEffect.SlowestSpeed);
        }

        protected override RGB? GetColor(double position, int ledIndex)
        {
            // A block needs at least one LED.
            int blocks = Math.Clamp(Effect.Blocks, 1, (int)Math.Round(1 / LedSpacing) + 1);
            int landed = Mod(Clock.Beat, blocks);
            double phase = Clock.Phase;
            double size = 1.0 / blocks;
            int slot = Math.Min((int)(position * blocks), blocks - 1);
            RGB color = new();

            if (slot < landed)
            {
                // The newest block flashes, and the hit runs down through the ones below.
                double shock = Math.Exp(-phase * 6 - (landed - 1 - slot) * 0.7);
                color = GetSpectrumColor(Hue(slot), (0.45 + 0.9 * Drive * shock) * Clock.Presence * Edge());
            }
            else if (landed == 0)
            {
                // The full stack of the last round bursts: a flash, then the pieces go out one by one.
                double left = Hash((int)Math.Round(position * 2000), Clock.Beat) - phase * 1.1;
                if (left > 0)
                    color = GetSpectrumColor(Hue(slot), (0.4 + 1.6 * Clock.Pulse(7)) * Clock.Presence);
            }

            // Lands exactly on the next beat. The higher the stack, the later the block appears at the top.
            double bottom = landed * size + (1 - phase) * speed;
            double covered = Math.Min(position + LedSpacing / 2, bottom + size) - Math.Max(position - LedSpacing / 2, bottom);
            if (covered > 0)
                color += GetSpectrumColor(Hue(landed), Math.Min(covered / LedSpacing, 1) * Clock.Presence);
            return color;

            double Hue(int block) => blocks > 1 ? block / (double)(blocks - 1) : 0;

            // Dark joints between the blocks, if there are enough LEDs to show them.
            double Edge() => size > 4 * LedSpacing && position * blocks - slot < LedSpacing * blocks ? 0.25 : 1;
        }
    }
}
