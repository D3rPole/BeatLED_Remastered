using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Effects.Beat;
using BeatLED_Remastered.Lighting;

namespace BeatLED_Remastered.Effects.Dancefloor
{
    /// <summary>A disco floor: the tiles change on every beat and the choreography every 8 beats.</summary>
    public class DancefloorEffect : BeatEffect
    {
        public override string Name => "Dancefloor";
        public override string Description => "Disco tiles that change step on every beat";

        /// <summary>Number of tiles along the segment.</summary>
        [EffectParameter]
        public int Tiles { get { return field; } set { field = SetProperty(nameof(Tiles), value); } }
        /// <summary>Brightness a tile keeps until the next beat, 0..1.</summary>
        [EffectParameter]
        public double Afterglow { get { return field; } set { field = SetProperty(nameof(Afterglow), value); } }

        public override Type ConfigComponent => typeof(DancefloorConfig);
        public override Type EffectInstance => typeof(DancefloorInstance);
        protected override ColorSpectrumLine[] DefaultColors =>
            [new(0, new(255, 0, 60)), new(0.33f, new(255, 160, 0)), new(0.66f, new(0, 220, 120)), new(1, new(60, 60, 255))];

        public override void Initialize()
        {
            base.Initialize();
            Tiles = 8;
            Afterglow = 0.25;
        }
    }

    public class DancefloorInstance : BeatEffectInstance<DancefloorEffect>
    {
        private const int BeatsPerDance = 8;

        /// <summary>Share of dark tiles. Only changes on a beat, or tiles would switch between the beats.</summary>
        private double darkShare = 0.35;

        public DancefloorInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device) { }

        protected override void Animate(double deltaSeconds)
        {
            if (Clock.IsBeat)
                darkShare = 0.35 / Math.Max(Drive, 0.45);
        }

        protected override RGB? GetColor(double position, int ledIndex)
        {
            int tiles = Math.Max(Effect.Tiles, 1);
            int tile = Math.Min((int)(position * tiles), tiles - 1);
            int beat = Clock.Beat;
            int dance = (int)Math.Floor(beat / (double)BeatsPerDance);
            double shift = Hash(dance, 7); // every dance has its own colors
            var (hue, isLit) = Mod(dance, 4) switch
            {
                // everyone on their own
                0 => (Hash(tile, beat), Hash(beat, tile + 100) > darkShare),
                // left foot, right foot
                1 => (shift + 0.5 * Mod(tile + beat, 2), true),
                // a wave runs through
                2 => (shift + tile / (double)tiles, Mod(tile - beat, 4) < 2),
                // from the middle outwards
                _ => (shift + 0.2 * (beat - (int)Math.Abs(tile - (tiles - 1) / 2.0)), Mod((int)Math.Abs(tile - (tiles - 1) / 2.0) - beat, 3) != 0),
            };
            hue -= Math.Floor(hue);

            double light = Effect.Afterglow + (1 - Effect.Afterglow) * Clock.Pulse(3.5);
            return GetSpectrumColor(hue, (isLit ? light : 0.1 * light) * Clock.Presence);
        }
    }
}
