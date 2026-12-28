namespace BeatLED_Remastered.Services
{
    public enum MusicSignalKind
    {
        Kick,
        Snare,
        HiHat,
        /// <summary>A note of a voice or an instrument without a drum.</summary>
        Melody,
        /// <summary>A note that belongs to a run of triplets.</summary>
        Triplet,
        /// <summary>Another part of the song starts.</summary>
        Section,
        /// <summary>Raised several times per second during a build-up. <see cref="MusicSignal.Value"/> is how much of it is over, 0..1.</summary>
        BuildUp,
        Drop,
    }

    /// <summary>Something that the <see cref="LightshowDirector"/> has detected in the music.</summary>
    /// <param name="Position">Sample at which it is.</param>
    public readonly record struct MusicSignal(long Position, MusicSignalKind Kind, double Value = 0);
}
