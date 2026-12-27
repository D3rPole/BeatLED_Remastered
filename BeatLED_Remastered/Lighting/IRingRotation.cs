namespace BeatLED_Remastered.Lighting
{
    /// <summary>
    /// Ring rotation events of a lightshow. They are not tied to one fixture, so ring mappings compare the counter to
    /// know when to kick.
    /// </summary>
    public interface IRingRotation
    {
        int RingRotationCount { get; }
        /// <summary>Direction of the last event if it has one (0 or 1).</summary>
        int? LastRingDirection { get; }
    }
}
