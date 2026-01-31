using BeatLED_Remastered.Configuration;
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
        public float DutyCycle { get { return field; } set { field = SetProperty(value); } }

        [EffectParameter]
        public float Speed { get { return field; } set { field = SetProperty(value); } }

        [EffectParameter]
        public byte[] color { get { return field; } set { field = SetProperty(value); } }

        public override Type ConfigComponent => typeof(StrobeConfig);

        public StrobeEffect() : base()
        {

        }

        public override byte[] Render(Segment segment)
        {
            byte[] rgbs = new byte[segment.Length * 3];
            for (int i = 0; i < segment.Length; i++)
            {
                float duty = ((DateTime.Now.Ticks / TimeSpan.TicksPerMillisecond * (int)(Speed)) % 1000) / 1000.0f;
                if (duty > DutyCycle)
                {
                    continue;
                }
                rgbs[i * 3] = color[0];
                rgbs[i * 3 + 1] = color[1];
                rgbs[i * 3 + 2] = color[2];
            }
            return rgbs;
        }

        public override void Initialize()
        {
            DutyCycle = 0.25f;
            Speed = 7.0f;
            color = new byte[] { 255, 255, 255 };
        }
    }
}
