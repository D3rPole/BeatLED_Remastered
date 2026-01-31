using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Lighting;
using static BeatLED_Remastered.Connectivity.WLED.WLED;

namespace BeatLED_Remastered.Effects.Rainbow
{
    public class RainbowEffect : BaseEffect
    {
        public override string Name => "Rainbow";

        public override string Description => "Sliding Rainbow";

        public override string Type => "Light";

        [EffectParameter]
        public float Size { get { return field; } set { field = SetProperty(value); } }
        [EffectParameter]
        public float Speed { get { return field; } set { field = SetProperty(value); } }

        public override Type ConfigComponent => typeof(RainbowConfig);

        public RainbowEffect() : base()
        {

        }

        public override byte[] Render(Segment segment)
        {
            byte[] rgbs = new byte[segment.Length * 3];
            for (int i = 0; i < segment.Length; i++)
            {
                Color.FillRGBfromHSV(i / ((float)segment.Length * Size / 10) * 360 + (((DateTime.Now.Ticks / TimeSpan.TicksPerMillisecond * (int)Speed) % 360000) / 100f), 1.0f, 1.0f, rgbs, segment.Reverse ? (segment.Length - i - 1) * 3 : i * 3);
            }
            return rgbs;
        }

        public override void Initialize()
        {
            Size = 10.0f;
            Speed = 20.0f;
        }
    }
}
