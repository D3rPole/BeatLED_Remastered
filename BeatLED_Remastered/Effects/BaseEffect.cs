using BeatLED_Remastered.Lighting;
using static BeatLED_Remastered.Connectivity.WLED.WLED;

namespace BeatLED_Remastered.Effects
{
    public abstract class BaseEffect : IEffect
    {
        public abstract string Name { get; }

        public abstract string Description { get; }

        public abstract string Type { get; }

        public int Length
        {
            get => ledArray.GetLength();
            protected set
            {
                if (value <= 0) throw new Exception("Length must be greater than 0");
                ledArray = new((uint)value);
            }
        }
        protected LEDArray ledArray;

        public abstract Type ConfigComponent { get; }

        // only to be used by service
        protected BaseEffect()
        {
            Length = 1;
        }

        protected BaseEffect(Segment segment)
        {
            Length = segment.Stop - segment.Start;
        }

        public abstract LEDArray Render();
    }
}
