using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Effects.Static;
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
        public float Size { get { return field; } set { field = SetProperty(nameof(Size), value); } }
        [EffectParameter]
        public float Speed { get { return field; } set { field = SetProperty(nameof(Speed), value); } }

        public override Type ConfigComponent => typeof(RainbowConfig);

        public override Type EffectInstance => typeof(RainbowInstance);

        public RainbowEffect() : base()
        {

        }

        public override void Initialize()
        {
            Size = 10.0f;
            Speed = 20.0f;
        }
    }

    public class RainbowInstance : BaseEffectInstance
    {
        public RainbowInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device)
        {
        }

        RainbowEffect? rainbowEffect
        {
            get
            {
                if (field == null)
                {
                    if (EffectConfig is RainbowEffect effect)
                        field = effect;
                }
                return field;

            }
        }

        public override void Initialize()
        {
            
        }

        public override void Render(byte[] buffer)
        {
            if (segment is null)
                return;
            float size = rainbowEffect?.Size ?? 10.0f;
            float speed = rainbowEffect?.Speed ?? 1.0f;
            for (int i = 0; i < segment.Length; i++)
            {
                Color.FillRGBfromHSV(
                    i / ((float)segment.Length * size / 10) * 360 +
                    (((DateTime.Now.Ticks / TimeSpan.TicksPerMillisecond * (int)speed) % 360000) / 100f),
                    1.0f,
                    1.0f,
                    buffer,
                    segment.Start * 3 + (segment.Reverse ? (segment.Length - i - 1) * 3 : i * 3)
                );
            }
        }
    }
}
