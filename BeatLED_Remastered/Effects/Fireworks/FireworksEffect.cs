using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Effects.Beat;
using BeatLED_Remastered.Lighting;
using BeatLED_Remastered.Services;

namespace BeatLED_Remastered.Effects.Fireworks
{
    /// <summary>Rockets rise between the beats and burst on them. The bass sets the size, the treble makes them crackle.</summary>
    public class FireworksEffect : BeatEffect
    {
        public override string Name => "Fireworks";
        public override string Description => "Rockets that burst exactly on the beat";
        public override bool UsesFFT => true;

        /// <summary>Beats from one burst to the next.</summary>
        [EffectParameter]
        public int BeatsPerRocket { get { return field; } set { field = SetProperty(nameof(BeatsPerRocket), value); } }
        /// <summary>Reach of a burst with full bass, as a part of the segment.</summary>
        [EffectParameter]
        public double Size { get { return field; } set { field = SetProperty(nameof(Size), value); } }

        public override Type ConfigComponent => typeof(FireworksConfig);
        public override Type EffectInstance => typeof(FireworksInstance);
        protected override ColorSpectrumLine[] DefaultColors =>
            [new(0, new(255, 60, 20)), new(0.35f, new(255, 210, 60)), new(0.7f, new(60, 255, 160)), new(1, new(150, 80, 255))];

        public override void Initialize()
        {
            base.Initialize();
            BeatsPerRocket = 2;
            Size = 0.3;
        }
    }

    public class FireworksInstance : BeatEffectInstance<FireworksEffect>
    {
        private const int SparkCount = 14;
        private const double BurstSeconds = 1.6;
        /// <summary>Bursts without a rocket get numbers far from the rockets', so they look different.</summary>
        private const int ExtraNumbers = 100_000;

        private sealed record Burst(int Rocket, double Origin, double Color, double Reach)
        {
            public double Age { get; set; }
        }

        private readonly List<Burst> bursts = [];
        // Refreshed every frame.
        private readonly List<(double Position, double Color, double Intensity)> sparks = [];
        private double flash;

        private readonly AudioAnalyzer audio = new AudioAnalyzer().Start();

        public FireworksInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device) { }

        public override void Dispose() => audio.Dispose();

        protected override void Animate(double deltaSeconds)
        {
            audio.Update(deltaSeconds);
            foreach (var burst in bursts)
                burst.Age += deltaSeconds;
            bursts.RemoveAll(burst => burst.Age >= BurstSeconds);
            flash *= Math.Exp(-deltaSeconds / 0.06);

            int beats = Math.Max(Effect.BeatsPerRocket, 1);
            double flight = Clock.Position / beats;
            int rocket = (int)Math.Floor(flight); // number of the rocket that burst last
            if (Clock.IsBeat && Mod(Clock.Beat, beats) == 0)
            {
                Explode(rocket);
            }
            else if (Clock.IsBeat && Drive > 1.6)
            {
                Explode(Clock.Beat + ExtraNumbers); // very intense: something bursts on every step
            }
            if (IsDrop)
            {
                for (int i = 1; i <= 4; i++)
                    Explode(Clock.Beat + i * ExtraNumbers);
            }

            sparks.Clear();
            double way = flight - rocket;
            double height = Origin(rocket + 1) * (1 - (1 - way) * (1 - way)); // slows down towards the top
            sparks.Add((height, 0.35, 0.7 * Clock.Presence));
            for (int i = 1; i <= 3; i++)
                sparks.Add((height - i * 0.02 * (1 - way), 0, 0.35 / i * Clock.Presence));

            foreach (var burst in bursts)
            {
                double spread = burst.Reach * (1 - Math.Exp(-burst.Age * 4));
                double fade = Math.Pow(1 - burst.Age / BurstSeconds, 2);
                for (int i = 0; i < SparkCount; i++)
                {
                    double direction = 2 * (i + Hash(burst.Rocket, i + 10)) / SparkCount - 1;
                    double crackle = burst.Age < 0.3 ? 1 : 1 - (0.4 + 0.6 * audio.Treble) * Random.Shared.NextDouble();
                    sparks.Add((burst.Origin + direction * spread, burst.Color + 0.15 * direction, fade * crackle));
                }
            }

            void Explode(int number)
            {
                double reach = Effect.Size * (0.5 + 0.5 * audio.Bass) * (0.5 + 0.5 * Drive);
                bursts.Add(new Burst(number, Origin(number), Hash(number, 2), reach));
                flash = 1;
            }

            static double Origin(int number) => 0.3 + 0.6 * Hash(number, 1);
        }

        protected override RGB? GetColor(double position, int ledIndex)
        {
            double radius = Math.Max(0.012, LedSpacing);
            RGB color = new();
            foreach (var spark in sparks)
            {
                double glow = Glow(position - spark.Position, radius);
                if (glow > 0)
                    color += GetSpectrumColor(spark.Color, glow * spark.Intensity);
            }
            if (bursts.Count > 0 && flash > 0.01)
            {
                double light = 255 * flash * Glow(position - bursts[^1].Origin, Math.Max(0.12, 2 * LedSpacing)) * Math.Min(Effect.Brightness, 1);
                color += new RGB((byte)light, (byte)light, (byte)light);
            }
            return color;
        }
    }
}
