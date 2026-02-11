using BeatLED_Remastered.Effects;

namespace BeatLED_Remastered.Connectivity
{
    public class Segment
    {
        public int Start { get; set; }
        public int Stop { get; set; }
        public bool Reverse { get; set; }
        public int Length { get => Stop - Start; }
        public IEffectConfig? Effect
        {
            get;
            set;
        }
        public IEffectInstance? EffectInstance { get; set; }
    }
}
