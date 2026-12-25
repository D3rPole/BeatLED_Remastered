using BeatLED_Remastered.Connectivity;

namespace BeatLED_Remastered.Effects.Beat
{
    /// <summary>Base of the effects that move with the detected beat. Abstract, so the effect registry does not list it.</summary>
    public abstract class BeatEffect : SpectrumEffect
    {
        public override string Type => "Audio reactive";
        public override bool UsesBeatDetection => true;
    }

    /// <summary>Instance of a beat effect. <see cref="Clock"/> is up to date when <see cref="Animate"/> runs.</summary>
    public abstract class BeatEffectInstance<TEffect> : SpectrumEffectInstance<TEffect> where TEffect : BeatEffect
    {
        protected BeatClock Clock { get; } = new();

        protected BeatEffectInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device) { }

        protected sealed override void BeginFrame(double deltaSeconds)
        {
            Clock.Update(deltaSeconds);
            Animate(deltaSeconds);
        }

        /// <summary>Advances the animation by one frame.</summary>
        protected virtual void Animate(double deltaSeconds) { }

        /// <summary>
        /// Random looking number 0..1 that is always the same for the same input. Use it with the beat number
        /// instead of a random generator, and all segments show the same.
        /// </summary>
        protected static double Hash(int a, int b = 0)
        {
            uint value = (uint)a * 0x9E3779B1u ^ (uint)b * 0x85EBCA77u;
            value = (value ^ value >> 15) * 0x2C1B3C6Du;
            value = (value ^ value >> 12) * 0x297A2D39u;
            return (value ^ value >> 15) / (double)uint.MaxValue;
        }

        /// <summary>Remainder that is never negative.</summary>
        protected static int Mod(int value, int divisor) => (value % divisor + divisor) % divisor;
    }
}
