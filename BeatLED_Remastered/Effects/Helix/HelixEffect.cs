using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Effects.Beat;
using BeatLED_Remastered.Lighting;

namespace BeatLED_Remastered.Effects.Helix
{
    /// <summary>Twisted strands of light that turn one notch further on every beat.</summary>
    public class HelixEffect : BeatEffect
    {
        public override string Name => "Helix";
        public override string Description => "A twisted strand that glides in calm parts and flicks with the beat in intense ones";

        /// <summary>Number of strands wound around each other.</summary>
        [EffectParameter]
        public int Strands { get { return field; } set { field = SetProperty(nameof(Strands), value); } }
        /// <summary>Turns of the strands along the segment.</summary>
        [EffectParameter]
        public double Twists { get { return field; } set { field = SetProperty(nameof(Twists), value); } }
        /// <summary>
        /// How hard it turns in intense parts: 0 evenly, 1 jerks on the beat and then rests. Calm parts turn more evenly,
        /// depending on <see cref="SpectrumEffect.EnergyAmount"/>.
        /// </summary>
        [EffectParameter]
        public double Snap { get { return field; } set { field = SetProperty(nameof(Snap), value); } }

        public override Type ConfigComponent => typeof(HelixConfig);
        public override Type EffectInstance => typeof(HelixInstance);
        protected override ColorSpectrumLine[] DefaultColors =>
            [new(0, new(0, 255, 170)), new(0.5f, new(0, 60, 255)), new(1, new(255, 0, 200))];

        public override void Initialize()
        {
            base.Initialize();
            Strands = 2;
            Twists = 1.5;
            Snap = 0.7;
        }
    }

    public class HelixInstance : BeatEffectInstance<HelixEffect>
    {
        private double turn;
        // Share of the Snap setting the current step is played with: near 0 in calm parts, 1 in intense ones.
        private double flick;
        private bool isStarted;

        public HelixInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device) { }

        protected override void Animate(double deltaSeconds)
        {
            // Only between two steps: a change in the middle of one would make the strands jump or run backwards.
            if (Clock.IsBeat || !isStarted)
            {
                flick = GetFlick();
                isStarted = true;
            }

            // There is one step per beat at any energy, only the way it is played changes.
            double eased = 1 - Math.Pow(1 - Clock.Phase, 4);
            double phase = Clock.Phase + (eased - Clock.Phase) * Effect.Snap * flick;
            // One notch is the gap between two strands, so on every beat they stand in the same places.
            turn = (Clock.Beat + phase) / Math.Max(Effect.Strands, 1);
        }

        private double GetFlick()
        {
            const double CalmDrive = 0.4;
            const double IntenseDrive = 1.7;
            double level = Math.Clamp((Drive - CalmDrive) / (IntenseDrive - CalmDrive), 0, 1);
            // Squared, so that usual parts still glide and only intense ones flick.
            return 1 + Math.Clamp(Effect.EnergyAmount, 0, 1) * (level * level - 1);
        }

        protected override RGB? GetColor(double position, int ledIndex)
        {
            int strands = Math.Max(Effect.Strands, 1);
            RGB color = new();
            for (int strand = 0; strand < strands; strand++)
            {
                double angle = 2 * Math.PI * (Effect.Twists * position - turn + strand / (double)strands);
                double depth = 0.5 + 0.5 * Math.Cos(angle); // 1 in front, 0 behind
                // The more energy, the thicker the strands.
                double light = Math.Pow(depth, 3 / Math.Max(Drive, 0.4)) * (0.55 + 0.6 * Clock.Pulse());
                color += GetSpectrumColor(strands > 1 ? strand / (double)(strands - 1) : 0, light * Clock.Presence);
            }
            return color;
        }
    }
}
