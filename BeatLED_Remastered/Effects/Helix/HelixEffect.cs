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
        public override string Description => "A twisted strand that floats slowly in calm parts and flicks with the beat in intense ones";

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

        /// <summary>Up to this drive the strands float freely.</summary>
        internal const double FloatDrive = 0.7;
        /// <summary>From this drive on they move exactly with the beat.</summary>
        internal const double BeatDrive = 1;
        /// <summary>From this drive on they flick as hard as <see cref="Snap"/> allows.</summary>
        internal const double FlickDrive = 1.7;
        protected override IEnumerable<double> DriveMarks =>
            Snap > 0 ? [FloatDrive, BeatDrive, FlickDrive] : [FloatDrive, BeatDrive];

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
        /// <summary>Speed in the calmest parts, compared with one step per beat.</summary>
        private const double SlowestSpeed = 0.25;
        /// <summary>How far the speed may differ from the beat while the strands return to their places.</summary>
        private const double CatchUp = 0.2;

        private double turn;
        /// <summary>Steps turned so far. Only ever grows by small amounts, so nothing can make the strands jump.</summary>
        private double travelled;
        private double lastPlayed;
        private double lastPosition;
        /// <summary>Tempo in steps per second, smoothed: the clock itself is corrected all the time, which shows in slow movement.</summary>
        private double tempo;
        /// <summary>The drive without its quick changes.</summary>
        private double calmDrive;
        /// <summary>Share of the Snap setting the current step is played with: near 0 in calm parts, 1 in intense ones.</summary>
        private double flick;
        /// <summary>0 floats freely in calm parts, 1 moves exactly with the beat.</summary>
        private double grip;
        private bool isStarted;

        public HelixInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device) { }

        protected override void Animate(double deltaSeconds)
        {
            if (!isStarted)
                calmDrive = Drive;
            calmDrive += (Drive - calmDrive) * (1 - Math.Exp(-deltaSeconds / 0.8));
            grip = SmoothStep(HelixEffect.FloatDrive, HelixEffect.BeatDrive, calmDrive);

            // Only between two steps: a change in the middle of one would make the strands jerk.
            if (Clock.IsBeat || !isStarted)
                flick = GetFlick();

            double eased = 1 - Math.Pow(1 - Clock.Phase, 4);
            double played = Clock.Beat + Clock.Phase + (eased - Clock.Phase) * Effect.Snap * flick;
            int strands = Math.Max(Effect.Strands, 1);
            if (isStarted)
                Move(Math.Max(played - lastPlayed, 0), played, strands, deltaSeconds);
            else
                travelled = played;

            lastPlayed = played;
            lastPosition = Clock.Position;
            isStarted = true;
            // One notch is the gap between two strands, so with the beat they stand in the same places on each one.
            turn = travelled / strands;
        }

        private void Move(double beatStep, double played, int strands, double deltaSeconds)
        {
            if (deltaSeconds > 0)
            {
                double now = Math.Min((Clock.Position - lastPosition) / deltaSeconds, 8);
                tempo += (now - tempo) * (1 - Math.Exp(-deltaSeconds / 0.7));
            }
            double floating = tempo * deltaSeconds * (SlowestSpeed + (1 - SlowestSpeed) * SmoothStep(0.3, 0.8, calmDrive));

            // After a slow part the strands are between their places. They return bit by bit, by turning a little faster
            // or slower, so all segments show the same again.
            double behind = Math.IEEERemainder(played - (travelled + beatStep), strands);
            double onBeat = beatStep + Math.Clamp(behind, -CatchUp * beatStep, CatchUp * beatStep);

            travelled += floating + (onBeat - floating) * grip;
        }

        private double GetFlick()
        {
            const double CalmDrive = 0.4;
            double level = Math.Clamp((Drive - CalmDrive) / (HelixEffect.FlickDrive - CalmDrive), 0, 1);
            // Squared, so that usual parts still glide and only intense ones flick.
            return 1 + Math.Clamp(Effect.EnergyAmount, 0, 1) * (level * level - 1);
        }

        private static double SmoothStep(double from, double to, double value)
        {
            double x = Math.Clamp((value - from) / (to - from), 0, 1);
            return x * x * (3 - 2 * x);
        }

        protected override RGB? GetColor(double position, int ledIndex)
        {
            int strands = Math.Max(Effect.Strands, 1);
            RGB color = new();
            // Floating strands keep the average brightness of a beat, or they would seem to move in jerks.
            double pulse = 0.25 + (Clock.Pulse() - 0.25) * grip;
            for (int strand = 0; strand < strands; strand++)
            {
                double angle = 2 * Math.PI * (Effect.Twists * position - turn + strand / (double)strands);
                double depth = 0.5 + 0.5 * Math.Cos(angle); // 1 in front, 0 behind
                // The more energy, the thicker the strands.
                double light = Math.Pow(depth, 3 / Math.Max(Drive, 0.4)) * (0.55 + 0.6 * pulse);
                color += GetSpectrumColor(strands > 1 ? strand / (double)(strands - 1) : 0, light * Clock.Presence);
            }
            return color;
        }
    }
}
