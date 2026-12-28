using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Lighting;
using System.Security.Cryptography.X509Certificates;

namespace BeatLED_Remastered.Effects
{
    public class EffectParameterChangedEventArgs : EventArgs
    {
        public string Field { get; }
        public object? Value { get; }
        public EffectParameterChangedEventArgs(string field, object? value)
        {
            Field = field;
            Value = value;
        }
    }

    /// <summary>
    /// Effect metadata class
    /// One instance can apply to multiple segments
    /// </summary>
    public interface IEffectConfig
    {
        public bool Selectable { get; }
        public bool Visible { get; }
        // Effect Name
        public string Name { get; }
        // Effect Description
        public string Description { get; }
        // Effect Type or Category
        public string Type { get; }
        /// <summary>Reacts to the frequencies or loudness of the audio (icon in the effect list).</summary>
        public bool UsesFFT { get; }
        /// <summary>Follows the beat found by BpmService (icon in the effect list).</summary>
        public bool UsesBeatDetection { get; }
        /// <summary>Gets stronger in intense parts of a song, see EnergyService (icon in the effect list).</summary>
        public bool UsesEnergy { get; }
        /// <summary>Uses the sound before it is heard. Only while such an effect runs is the music delayed, see LookAheadControl.</summary>
        public bool UsesLookAhead { get; }
        // Configuration Component type
        public Type ConfigComponent { get; }
        // Instance type
        public Type EffectInstance { get; }

        /// <summary>The preset last applied to this effect (shown as selected on Home), if any.</summary>
        public Guid? PresetId { get; set; }

        public event Action<EffectParameterChangedEventArgs> OnChanged;
        public IEffectConfig Clone();
        public void Initialize();
        public IEffectInstance CreateInstance(Segment segment, IDevice device);
    }

    /// <summary>
    /// Effect instance class
    /// Each segments gets their own unique instance allowing data for each segment to act on its own
    /// </summary>
    public interface IEffectInstance : IDisposable
    {
        public IEffectConfig EffectConfig { get; }
        /// <summary>Draws one frame of the segment into the device's RGB buffer (3 bytes per LED).</summary>
        public void Render(byte[] buffer);
        public void Initialize();
    }
}
