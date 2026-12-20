using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Lighting;
using static BeatLED_Remastered.Connectivity.WLED.WLED;

namespace BeatLED_Remastered.Effects.Static
{
    public class StaticEffect : BaseEffect
    {
        public override string Name => "Static";

        public override string Description => "Static Light";

        public override string Type => "Light";

        [EffectParameter]
        public RGB Color { get { return field; } set { field = SetProperty(nameof(Color), value); } }

        public override Type ConfigComponent => typeof(StaticConfig);

        public override Type EffectInstance => typeof(StaticEffectInstance);

        public StaticEffect() : base()
        {

        }

        public override void Initialize()
        {
            Color = new RGB(255,0,0);
        }
    }

    public class StaticEffectInstance : BaseEffectInstance
    {
        public StaticEffectInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device)
        {
        }

        StaticEffect staticEffect
        {
            get
            {
                if (field == null)
                {
                    if (EffectConfig is StaticEffect)
                        field = (StaticEffect)EffectConfig;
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
            for (int i = 0; i < segment.Length; i++)
            {
                buffer[segment.Start * 3 + i * 3] = staticEffect.Color.R;
                buffer[segment.Start * 3 + i * 3 + 1] = staticEffect.Color.G;
                buffer[segment.Start * 3 + i * 3 + 2] = staticEffect.Color.B;
            }
        }
    }
}
