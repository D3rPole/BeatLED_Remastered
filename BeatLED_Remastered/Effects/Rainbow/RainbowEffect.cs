using BeatLED_Remastered.Lighting;
using static BeatLED_Remastered.Connectivity.WLED.WLED;

namespace BeatLED_Remastered.Effects.Rainbow
{
    public class RainbowEffect : BaseEffect
    {
        public override string Name => "Rainbow";

        public override string Description => "Sliding Rainbow";

        public override string Type => "Light";

        public float Size = 1.0f;
        public float Speed = 1.0f;

        public override Type ConfigComponent => typeof(RainbowConfig);

        public RainbowEffect() : base()
        {

        }

        public override byte[] Render(Segment segment)
        {
            byte[] rgbs = new byte[segment.Length * 3];
            for(int i = 0; i < segment.Length; i++)
            {
                rgbs[i * 3] = 0;
                rgbs[i * 3 + 1] = 0;
                rgbs[i * 3 + 2] = 0;
            }
            return rgbs;
        }

        public override IEffect Clone()
        {
            return new RainbowEffect() {Size = this.Size, Speed = this.Speed };
        }
    }
}
