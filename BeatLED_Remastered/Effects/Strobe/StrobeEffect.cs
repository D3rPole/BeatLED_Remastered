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

        public float DutyCycle = 0.25f;
        public float Speed = 7.0f;
        public byte[] color = new byte[] { 255, 255, 255 };

        public override Type ConfigComponent => typeof(StrobeConfig);

        public StrobeEffect() : base()
        {

        }

        public override byte[] Render(Segment segment)
        {
            byte[] rgbs = new byte[segment.Length * 3];
            for(int i = 0; i < segment.Length; i++)
            {
                float duty = ((DateTime.Now.Ticks / TimeSpan.TicksPerMillisecond * (int)(Speed))%1000) / 1000.0f;
                if(duty > DutyCycle)
                {
                    continue;
                }
                rgbs[i * 3] = color[0];
                rgbs[i * 3 + 1] = color[1];
                rgbs[i * 3 + 2] = color[2];
            }
            return rgbs;
        }

        public override IEffect Clone()
        {
            return new StrobeEffect() {DutyCycle = this.DutyCycle, Speed = this.Speed, color= new byte[] { this.color[0], this.color[1], this.color[2] } };
        }
    }
}
