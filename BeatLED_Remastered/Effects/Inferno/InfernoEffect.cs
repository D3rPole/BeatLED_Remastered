using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Effects.Audio;
using BeatLED_Remastered.Lighting;

namespace BeatLED_Remastered.Effects.Inferno
{
    /// <summary>A fire simulation fed by the music: bass is the fuel, a beat is a gust of it.</summary>
    public class InfernoEffect : AudioEffect
    {
        public override string Name => "Inferno";
        public override string Description => "Fire fuelled by the bass";

        /// <summary>How far the flames reach, 1 is about the whole segment at full bass.</summary>
        [EffectParameter]
        public double Height { get { return field; } set { field = SetProperty(nameof(Height), value); } }
        /// <summary>Burn from the center to both ends instead of from the start.</summary>
        [EffectParameter]
        public bool Centered { get { return field; } set { field = SetProperty(nameof(Centered), value); } }

        public override Type ConfigComponent => typeof(InfernoConfig);
        public override Type EffectInstance => typeof(InfernoInstance);
        protected override ColorSpectrumLine[] DefaultColors =>
            [new(0, new(120, 0, 0)), new(0.4f, new(255, 40, 0)), new(0.75f, new(255, 150, 0)), new(1, new(255, 240, 160))];

        public override void Initialize()
        {
            base.Initialize();
            Height = 1;
            Centered = false;
        }
    }

    public class InfernoInstance : AudioEffectInstance<InfernoEffect>
    {
        // The simulation has its own resolution and step rate, so the fire looks the same on every strip and at every FPS.
        private const int CellCount = 64;
        private const double StepSeconds = 1 / 60.0;

        private readonly double[] heat = new double[CellCount];
        private double pendingSeconds;

        public InfernoInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device) { }

        protected override void Animate(double deltaSeconds)
        {
            if (Audio.IsBeat || IsDrop)
            {
                for (int i = 0; i < 6; i++)
                    heat[i] = 1;
            }

            pendingSeconds += deltaSeconds * (0.3 + 0.7 * Drive); // the fire also flickers faster
            for (; pendingSeconds >= StepSeconds; pendingSeconds -= StepSeconds)
                Step();
        }

        private void Step()
        {
            double cooling = 0.045 / Math.Max(Effect.Height * Drive, 0.1);
            for (int i = 0; i < CellCount; i++)
                heat[i] = Math.Max(0, heat[i] - Random.Shared.NextDouble() * cooling);

            // Heat rises and spreads.
            for (int i = CellCount - 1; i >= 2; i--)
                heat[i] = (heat[i - 1] + 2 * heat[i - 2]) / 3;

            // Embers always glow a little, bass throws in the fuel.
            if (Random.Shared.NextDouble() < 0.3 + 0.7 * Audio.Bass)
            {
                int cell = Random.Shared.Next(5);
                double fuel = 0.12 + 0.88 * Audio.Bass * (0.5 + 0.5 * Random.Shared.NextDouble());
                heat[cell] = Math.Max(heat[cell], fuel);
            }
        }

        protected override RGB? GetColor(double position, int ledIndex)
        {
            double cell = (Effect.Centered ? FromCenter(position) : position) * (CellCount - 1);
            int lower = (int)cell;
            int upper = Math.Min(lower + 1, CellCount - 1);
            double value = heat[lower] + (heat[upper] - heat[lower]) * (cell - lower);
            return GetSpectrumColor(value, Math.Min(1, value * 1.6));
        }
    }
}
