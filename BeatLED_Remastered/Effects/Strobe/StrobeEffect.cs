using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Effects.Static;
using BeatLED_Remastered.Effects.Strobe;
using BeatLED_Remastered.Lighting;
using static BeatLED_Remastered.Connectivity.WLED.WLED;

namespace BeatLED_Remastered.Effects.Strobe
{
    public class StrobeEffect : BaseEffect
    {
        public override string Name => "Strobe";

        public override string Description => "Strobe";

        public override string Type => "Light";

        [EffectParameter]
        public float DutyCycle { get { return field; } set { field = SetProperty(nameof(DutyCycle), value); } }

        [EffectParameter]
        public float Speed { get { return field; } set { field = SetProperty(nameof(Speed), value); } }

        [EffectParameter]
        public byte[] color { get { return field; } set { field = SetProperty(nameof(color), value); } }

        public override Type ConfigComponent => typeof(StrobeConfig);

        public override Type EffectInstance => typeof(StrobeInstance);

        public StrobeEffect() : base()
        {

        }

        public override void Initialize()
        {
            DutyCycle = 0.25f;
            Speed = 7.0f;
            color = new byte[] { 255, 255, 255 };
        }
    }

    public class StrobeInstance : BaseEffectInstance<StrobeEffect>
    {
        private RGB frameColor = new();

        public StrobeInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device)
        {
        }

        protected override void BeginFrame(double deltaSeconds)
        {
            // Wall clock, so all segments and devices flash together.
            float duty = DateTime.Now.Ticks / TimeSpan.TicksPerMillisecond * (int)Effect.Speed % 1000 / 1000.0f;
            byte[] color = Effect.color;
            frameColor = duty > Effect.DutyCycle ? new RGB() : new RGB(color[0], color[1], color[2]);
        }

        protected override RGB? GetColor(double position, int ledIndex) => frameColor;
    }
}
