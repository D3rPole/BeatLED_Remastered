using BeatLED_Remastered.Configuration;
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
        public RGB Color { get { return field; } set { field = SetProperty(value); } }

        public override Type ConfigComponent => typeof(StaticConfig);

        public StaticEffect() : base()
        {

        }

        public override byte[] Render(Segment segment)
        {
            byte[] rgbs = new byte[segment.Length * 3];
            for (int i = 0; i < segment.Length; i++)
            {
                rgbs[i * 3] = Color.R;
                rgbs[i * 3 + 1] = Color.G;
                rgbs[i * 3 + 2] = Color.B;
            }
            return rgbs;
        }

        public override void Initialize()
        {
            Color = new RGB(255, 0, 0);
        }
    }
}
