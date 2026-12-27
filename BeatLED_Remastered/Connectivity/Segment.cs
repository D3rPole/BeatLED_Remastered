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
        /// <summary>Mirror the output at the segment center, for effects and fixture mappings.</summary>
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
                // The render loop and the UI can replace the instance at the same time. The exchange hands each old
                // instance to exactly one of them, so it is disposed once and none is left listening to the audio.
                var previous = Interlocked.Exchange(ref field, value);
                if (!ReferenceEquals(previous, value))
                    previous?.Dispose();
            }
        }
    }
}
