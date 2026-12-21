using BeatLED_Remastered.Effects;
using System.Text.Json.Serialization;

namespace BeatLED_Remastered.Connectivity
{
    public class Segment
    {
        /// <summary>Stable identity so fixture mappings can stay linked to this segment while it is edited.</summary>
        public Guid Id { get; set; } = Guid.NewGuid();
        public int Start { get; set; }
        public int Stop { get; set; }
        public bool Reverse { get; set; }
        /// <summary>Mirror the output at the segment center. Currently only used by fixture mappings.</summary>
        public bool Mirror { get; set; }
        public int Length { get => Stop - Start; }

        [Newtonsoft.Json.JsonIgnore]
        public string Description
        {
            get
            {
                var parts = new List<string> { $"LEDs {Start} - {Stop}" };
                if (Reverse)
                    parts.Add("reversed");
                if (Mirror)
                    parts.Add("mirrored");
                return string.Join(" · ", parts);
            }
        }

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
