using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Effects.Audio;
using BeatLED_Remastered.Lighting;

namespace BeatLED_Remastered.Effects.Soundstream
{
    /// <summary>
    /// The sound of this moment becomes a color (its tone) and a brightness (its loudness) that flows down
    /// the segment, so the strip shows the last moments of the song like a tape.
    /// </summary>
    public class SoundstreamEffect : AudioEffect
    {
        public override string Name => "Soundstream";
        public override string Description => "The music flows along the strip as color";

        /// <summary>Segment lengths per second.</summary>
        [EffectParameter]
        public double Speed { get { return field; } set { field = SetProperty(nameof(Speed), value); } }
        /// <summary>How much the stream fades on its way, 0 to 1.</summary>
        [EffectParameter]
        public double Fade { get { return field; } set { field = SetProperty(nameof(Fade), value); } }
        /// <summary>Flow from the center to both ends instead of from the start.</summary>
        [EffectParameter]
        public bool Centered { get { return field; } set { field = SetProperty(nameof(Centered), value); } }

        public override Type ConfigComponent => typeof(SoundstreamConfig);
        public override Type EffectInstance => typeof(SoundstreamInstance);
        protected override ColorSpectrumLine[] DefaultColors =>
            [new(0, new(255, 0, 40)), new(0.35f, new(255, 120, 0)), new(0.65f, new(0, 220, 120)), new(1, new(60, 60, 255))];

        public override void Initialize()
        {
            base.Initialize();
            Speed = 0.7;
            Fade = 0.6;
            Centered = true;
        }
    }

    public class SoundstreamInstance : AudioEffectInstance<SoundstreamEffect>
    {
        private const int CellCount = 256;

        // Ring buffer of the past; head is the newest cell.
        private readonly (double Tone, double Intensity)[] tape = new (double, double)[CellCount];
        private int head;
        private double offset; // part of a cell the tape has moved since the last push

        public SoundstreamInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device) { }

        protected override void Animate(double deltaSeconds)
        {
            Audio.ReleaseSeconds = 0.08; // short, so single notes stay visible as separate blobs
            double intensity = Audio.IsBeat ? 1 : Audio.Level;

            offset += deltaSeconds * Effect.Speed * Drive * CellCount;
            for (; offset >= 1; offset--)
            {
                head = (head + CellCount - 1) % CellCount;
                tape[head] = (Audio.Tone, intensity);
            }
        }

        protected override RGB? GetColor(double position, int ledIndex)
        {
            double distance = Effect.Centered ? FromCenter(position) : position;
            double cell = Math.Clamp(distance * (CellCount - 1) - offset, 0, CellCount - 1);
            int lower = (int)cell;
            var a = tape[(head + lower) % CellCount];
            var b = tape[(head + Math.Min(lower + 1, CellCount - 1)) % CellCount];
            double blend = cell - lower;

            double intensity = a.Intensity + (b.Intensity - a.Intensity) * blend;
            return GetSpectrumColor(a.Tone + (b.Tone - a.Tone) * blend, intensity * (1 - Effect.Fade * distance));
        }
    }
}
