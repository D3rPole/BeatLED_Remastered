using BeatLED_Remastered.Lighting;
using static BeatLED_Remastered.Connectivity.WLED.WLED;

namespace BeatLED_Remastered.Effects.Static
{
    public class StaticEffect : BaseEffect
    {
        public override string Name => "Static";

        public override string Description => "Static Light";

        public override string Type => "Light";

        public RGB Color = new(255,0,0);

        public override Type ConfigComponent => typeof(StaticConfig);

        public StaticEffect(Segment segment) : base(segment)
        {
            
        }

        // only to be used by service
        public StaticEffect() : base()
        {

        }

        public override LEDArray Render()
        {
            ledArray.FillRange(0, Length - 1, Color);
            return ledArray;
        }
    }
}
