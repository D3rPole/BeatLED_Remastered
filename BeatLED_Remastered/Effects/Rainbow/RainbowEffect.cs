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

    public class RainbowInstance : BaseEffectInstance<RainbowEffect>
    {
        private double hueOffset;

        public RainbowInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device)
        {
        }

        protected override void BeginFrame(double deltaSeconds)
        {
            // Wall clock, so all segments and devices slide in sync.
            hueOffset = DateTime.Now.Ticks / TimeSpan.TicksPerMillisecond * (int)Effect.Speed % 360000 / 100.0;
        }

        protected override RGB? GetColor(double position, int ledIndex)
        {
            double hue = position / (Effect.Size / 10) * 360 + hueOffset;
            return RGB.FromHsv(hue % 360, 1, 1);
        }
    }
}
