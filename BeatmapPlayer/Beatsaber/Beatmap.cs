using BeatmapPlayer.Beatsaber.Parsing;
using System.Security.Cryptography;
using BeatmapPlayer.Extentions;

namespace BeatmapPlayer.Beatsaber;

public class BeatmapInfo
{
    public string Version = "";
    public string Key = "";
    public string Title = "";
    public string? Artist;
    public string? Mapper;
    public string? AudioDataFile;

    private string? hash;

    /// <summary>The <see cref="Hash"/> if it was calculated already. Use it wherever nobody can wait for the files.</summary>
    public string? KnownHash => hash;

    public string Hash
    {
        get
        {
            if (hash is null)
            {
                if (string.IsNullOrEmpty(Version))
                    return null;
                if (Version[0] == '2')
                {
                    hash = GenerateV2Hash();
                }
                else if (Version[0] == '4')
                {
                    hash = GenerateV4Hash();
                }
            }
            return hash;
        }
    }

    /// <summary>
    /// The folder is named like a download from BeatSaver, "1a2b3 (Title - Mapper)" or "1a2b3 Title", so <see cref="Key"/> is its id there.
    /// Any other folder also has a key, which is just the first word of its name.
    /// </summary>
    public bool HasBeatSaverId => System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(BeatmapPath), @"^([0-9a-fA-F]+( \(|$)|(?=[a-fA-F]*[0-9])[0-9a-fA-F]{4,6} )");

    /// <summary>Takes over a <see cref="Hash"/> that was calculated earlier, as calculating it reads all files of the map.</summary>
    public void SetHash(string hash) => this.hash = hash;

    private string GenerateV4Hash()
    {
        if (AudioDataFile is null)
            return null;
        using var sha1 = SHA1.Create();

        using (var stream = System.IO.File.OpenRead(Path.Combine(BeatmapPath, "Info.dat")))
            sha1.TransformStream(stream);
        using (var stream = System.IO.File.OpenRead(AudioDataFile))
            sha1.TransformStream(stream);

        foreach (Difficulty diff in Difficulties)
        {
            using (var stream = System.IO.File.OpenRead(diff.DifficultyPath))
                sha1.TransformStream(stream);
            if (diff.LightShowFilePath is null)
                return null;
            using (var stream = System.IO.File.OpenRead(diff.LightShowFilePath))
                sha1.TransformStream(stream);
        }

        sha1.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return ByteToHexBitFiddle(sha1.Hash).ToUpper();
    }

    private string GenerateV2Hash()
    {
        using var sha1 = SHA1.Create();

        using (var stream = System.IO.File.OpenRead(Path.Combine(BeatmapPath, "Info.dat")))
            sha1.TransformStream(stream);

        foreach (Difficulty diff in Difficulties)
        {
            using var stream = System.IO.File.OpenRead(diff.DifficultyPath);
            sha1.TransformStream(stream);
        }

        sha1.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return ByteToHexBitFiddle(sha1.Hash).ToUpper();
    }

    private string ByteToHexBitFiddle(byte[] bytes)
    {
        char[] c = new char[bytes.Length * 2];
        int b;
        for (int i = 0; i < bytes.Length; i++)
        {
            b = bytes[i] >> 4;
            c[i * 2] = (char)(55 + b + (((b - 10) >> 31) & -7));
            b = bytes[i] & 0xF;
            c[i * 2 + 1] = (char)(55 + b + (((b - 10) >> 31) & -7));
        }
        return new string(c);
    }

    public float BPM;
    public string AudioFilePath = "";
    public string BeatmapPath = "";
    public string ThumbnailPath = "";
    /// <summary>The files in the folder of the map. Null until something has listed them.</summary>
    public IReadOnlyList<BeatmapFile>? Files;
    /// <summary>When the folder was created, which is when the map was downloaded.</summary>
    public DateTime FolderCreated
    {
        get => field == default ? field = Directory.GetCreationTimeUtc(BeatmapPath) : field;
        set;
    }
    public bool NotDownloaded;
    /// <summary>Hash of the version a playlist asks for, while the map is not downloaded.</summary>
    public string MissingHash = "";

    public List<Difficulty>? Difficulties;
    public string EnvironmentName = "DefaultEnvironment";
    public long SongTimeOffset = 0;
    /// <summary>A difficulty names Chroma or Noodle in the info file, so nothing has to be parsed to know it.</summary>
    private bool HasFancyLightingRequirements => Difficulties?.Any(difficulty => difficulty.UsesFancyLightingRequirements) == true;

    /// <summary>
    /// The info file requires or suggests Chroma or Noodle. Only a hint, but a good one: of 1,457 Chroma maps 7 do not
    /// say so, and 138 of 4,215 other maps do.
    /// </summary>
    public bool MentionsFancyLighting => Difficulties?.Any(difficulty => difficulty.UsesFancyLightingRequirements || difficulty.Suggestions.Any(Difficulty.IsFancyLighting)) == true;

    /// <summary>Uses Chroma or Noodle. Null if not known yet.</summary>
    public bool? IsChroma => HasFancyLightingRequirements ? true : Metadata?.IsChroma;

    private readonly object metadataLock = new();
    private Task<BeatmapMetadata?>? metadataTask;
    /// <summary>Null until <see cref="ReadMetadataAsync"/> has run, and if a difficulty cannot be read.</summary>
    public BeatmapMetadata? Metadata { get; private set; }

    /// <summary>Takes over a result of <see cref="ReadMetadataAsync"/> that was stored earlier.</summary>
    public void SetMetadata(BeatmapMetadata metadata)
    {
        lock (metadataLock)
        {
            metadataTask = Task.FromResult<BeatmapMetadata?>(metadata);
            Metadata = metadata;
        }
    }

    /// <summary>Parses all difficulties once.</summary>
    public Task<BeatmapMetadata?> ReadMetadataAsync()
    {
        lock (metadataLock)
            return metadataTask ??= ReadMetadataCoreAsync();
    }

    private async Task<BeatmapMetadata?> ReadMetadataCoreAsync()
    {
        bool isChroma = false;
        int lights = 0, total = 0, groupLights = 0;
        foreach (var difficulty in Difficulties ?? [])
        {
            // A copy, so the events of the whole library do not stay in memory.
            var parsed = await new Difficulty
            {
                DifficultyPath = difficulty.DifficultyPath,
                LightShowFilePath = difficulty.LightShowFilePath,
                BeatmapInfo = this
            }.Parse();
            // Without this difficulty the map could look like one without lights.
            if (parsed is null)
                return null;

            isChroma |= parsed.IsChroma || difficulty.UsesFancyLightingRequirements;
            lights = Math.Max(lights, parsed.BeatmapLightEvents.Count(lightEvent => lightEvent.SwitchesLightOn));
            total = Math.Max(total, parsed.BeatmapLightEvents.Length);
            groupLights = Math.Max(groupLights, parsed.GroupLightEvents);
        }

        return Metadata = new BeatmapMetadata
        {
            IsChroma = isChroma,
            LightEvents = lights,
            TotalEvents = total,
            GroupLightEvents = groupLights,
            SongSeconds = OggLength.ReadSeconds(AudioFilePath)
        };
    }

    public event EventHandler BeatmapInfoUpdate;

    public Color Color0 = new Color(0.8f, 0, 0);
    public Color Color1 = new Color(0, 0, 0.8f);

    public Color Color0Boost = new Color(1, 0, 0);
    public Color Color1Boost = new Color(0, 0, 1);

    public override bool Equals(object? obj)
    {
        if (obj is not BeatmapInfo other)
            return false;

        if (string.IsNullOrEmpty(this.Key) || string.IsNullOrEmpty(other.Key))
            return false;

        return this.Key == other.Key;
    }

    public override int GetHashCode()
    {
        return string.IsNullOrEmpty(Key) ? 0 : Key.GetHashCode();
    }
}

public class Difficulty
{
    public BeatmapLightEvent[] BeatmapLightEvents;
    public string Name = "";
    public string DifficultyPath = "";
    public string? LightShowFilePath = "";
    public BeatmapInfo? BeatmapInfo;
    public bool IsChroma { get; set; }
    /// <summary>Color events for light groups, which are not part of <see cref="BeatmapLightEvents"/>.</summary>
    public int GroupLightEvents { get; set; }
    public string[] Requirements { get; set; } = [];
    public string[] Suggestions { get; set; } = [];
    public bool UsesFancyLightingRequirements => Requirements.Any(IsFancyLighting);
    public string Version { get; set; }

    internal static bool IsFancyLighting(string mod) =>
        mod.Contains("Noodle", StringComparison.OrdinalIgnoreCase) || mod.Contains("Chroma", StringComparison.OrdinalIgnoreCase);

    public async Task<Difficulty> Parse()
    {
        return await BsParser.ParseDifficulty(DifficultyPath, this);
    }

    public override string ToString()
    {
        return Name;
    }
}
