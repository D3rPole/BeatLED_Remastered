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

    public class StrobeInstance : BaseEffectInstance
    {
        public StrobeInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device)
        {
        }

        StrobeEffect? strobeEffect
        {
            get
            {
                if (field == null)
                {
                    if (EffectConfig is StrobeEffect effect)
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
            byte[] rgbs = new byte[segment.Length * 3];
            float speed = strobeEffect?.Speed ?? 7f;
            float dutyCycle = strobeEffect?.DutyCycle ?? 0.25f;
            byte[] color = strobeEffect?.color ?? [255, 255, 255]; 
            for (int i = 0; i < segment.Length; i++)
            {
                try
                {
                    float duty = ((DateTime.Now.Ticks / TimeSpan.TicksPerMillisecond * (int)(speed)) % 1000) / 1000.0f;
                    if (duty > dutyCycle)
                    {
                        buffer[segment.Start * 3 + i * 3] = 0;
                        buffer[segment.Start * 3 + i * 3 + 1] = 0;
                        buffer[segment.Start * 3 + i * 3 + 2] = 0;
                    }
                    else
                    {
                        buffer[segment.Start * 3 + i * 3] = color[0];
                        buffer[segment.Start * 3 + i * 3 + 1] = color[1];
                        buffer[segment.Start * 3 + i * 3 + 2] = color[2];
                    }
                }
                catch
                {
                    return;
                }
            }
        }
    }
}
