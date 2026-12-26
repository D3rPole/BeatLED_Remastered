namespace BeatmapPlayer.Beatsaber;

/// <summary>What is only known after parsing all difficulties of a map. The counts are those of the difficulty with the most lights.</summary>
public sealed record BeatmapMetadata
{
    /// <summary>A difficulty uses or requires Chroma or Noodle.</summary>
    public bool IsChroma { get; init; }
    /// <summary>Events that switch a light on. Turning lights off, moving lasers and rings and the like do not count.</summary>
    public int LightEvents { get; init; }
    /// <summary>All basic events of the lightshow, also those without light.</summary>
    public int TotalEvents { get; init; }
    /// <summary>Color events for light groups, the system of the newer environments. They are counted, but not played.</summary>
    public int GroupLightEvents { get; init; }
    /// <summary>Length of the song. Null if the audio file cannot be read.</summary>
    public double? SongSeconds { get; init; }

    public bool HasLights => LightEvents > 0;

    /// <summary>Null if the length of the song is unknown.</summary>
    public double? LightsPerMinute => SongSeconds is > 0 and { } seconds ? LightEvents * 60 / seconds : null;

    /// <summary>Has no lights, or fewer per minute than given. A map with lights but unknown length is never boring.</summary>
    public bool IsBoring(int minLightsPerMinute) => !HasLights || LightsPerMinute < minLightsPerMinute;
}
