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

    public string Hash
    {
        get
        {
            if (field is null)
            {
                if (string.IsNullOrEmpty(Version))
                    return null;
                if (Version[0] == '2')
                {
                    field = GenerateV2Hash();
                }
                else if (Version[0] == '4')
                {
                    field = GenerateV4Hash();
                }
            }
            return field;
        }
        private set;
    }

    /// <summary>Takes over a <see cref="Hash"/> that was calculated earlier, as calculating it reads all files of the map.</summary>
    public void SetHash(string hash) => Hash = hash;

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
    public string ThumbnailBase64 => field ??= CreateBase64Thumbnail();
    public bool NotDownloaded;
    /// <summary>Hash of the version a playlist asks for, while the map is not downloaded.</summary>
    public string MissingHash = "";

    public List<Difficulty>? Difficulties;
    public string EnvironmentName = "DefaultEnvironment";
    public long SongTimeOffset = 0;
    private readonly object chromaDetectionLock = new();
    private Task<bool?>? chromaDetectionTask;
    public bool? IsChroma { get; private set; }

    /// <summary>A difficulty names Chroma or Noodle in the info file, so nothing has to be parsed to know it.</summary>
    public bool HasFancyLightingRequirements => Difficulties?.Any(difficulty => difficulty.UsesFancyLightingRequirements) == true;

    /// <summary>Takes over a result of <see cref="DetectChromaAsync"/> that was stored earlier.</summary>
    public void SetChroma(bool isChroma)
    {
        lock (chromaDetectionLock)
        {
            chromaDetectionTask = Task.FromResult<bool?>(isChroma);
            IsChroma = isChroma;
        }
    }

    public Task<bool?> DetectChromaAsync()
    {
        lock (chromaDetectionLock)
            return chromaDetectionTask ??= DetectChromaCoreAsync();
    }

    private async Task<bool?> DetectChromaCoreAsync()
    {
        if (HasFancyLightingRequirements)
            return IsChroma = true;

        bool parseFailed = false;
        foreach (var difficulty in Difficulties ?? [])
        {
            if (difficulty.BeatmapLightEvents is null && await difficulty.Parse() is null)
            {
                parseFailed = true;
                continue;
            }

            if (difficulty.IsChroma)
                return IsChroma = true;
        }

        return IsChroma = parseFailed ? null : false;
    }

    public event EventHandler BeatmapInfoUpdate;

    private string CreateBase64Thumbnail()
    {
        if (!System.IO.File.Exists(ThumbnailPath))
            return null;
        byte[] imageArray = System.IO.File.ReadAllBytes(ThumbnailPath);
        return Convert.ToBase64String(imageArray);
    }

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
    public string[] Requirements { get; set; } = [];
    public bool UsesFancyLightingRequirements => Requirements.Any(requirement =>
        requirement.Contains("Noodle", StringComparison.OrdinalIgnoreCase) ||
        requirement.Contains("Chroma", StringComparison.OrdinalIgnoreCase));
    public string Version { get; set; }

    public async Task<Difficulty> Parse()
    {
        return await BsParser.ParseDifficulty(DifficultyPath, this);
    }

    public override string ToString()
    {
        return Name;
    }
}
