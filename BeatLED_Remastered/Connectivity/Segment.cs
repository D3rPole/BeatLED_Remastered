using BeatLED_Remastered.Effects;
using System.Text.Json.Serialization;

namespace BeatLED_Remastered.Connectivity
{
    public class Segment
    {
        public int Start { get; set; }
        public int Stop { get; set; }
        public bool Reverse { get; set; }
        public int Length { get => Stop - Start; }

        [JsonIgnore]
        public IEffectConfig? Effect
        {
            get;
            set;
        }
        [JsonIgnore]
        public IEffectInstance? EffectInstance
        {
            get;
            set
            {
                if (ReferenceEquals(field, value))
                    return;

                field?.Dispose();
                field = value;
            }
        }
    }
}
