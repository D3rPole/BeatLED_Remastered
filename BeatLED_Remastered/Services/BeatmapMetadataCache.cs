using BeatLED_Remastered.Data;
using BeatmapPlayer.Beatsaber;
using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;

namespace BeatLED_Remastered.Services;

/// <summary>
/// The <see cref="BeatmapMetadata"/> of a map, stored in the database. The key changes with the map's files, so an
/// edited or updated map is read again. If something is counted differently, empty the table in a migration.
/// </summary>
public class StoredBeatmapMetadata
{
    /// <summary>BeatSaver id and a fingerprint of the files, see <see cref="BeatmapMetadataCache.GetKey"/>.</summary>
    public string Key { get; set; } = "";
    public bool IsChroma { get; set; }
    public int LightEvents { get; set; }
    public int TotalEvents { get; set; }
    public int GroupLightEvents { get; set; }
    public double? SongSeconds { get; set; }

    public static StoredBeatmapMetadata From(string key, BeatmapMetadata metadata) => new()
    {
        Key = key,
        IsChroma = metadata.IsChroma,
        LightEvents = metadata.LightEvents,
        TotalEvents = metadata.TotalEvents,
        GroupLightEvents = metadata.GroupLightEvents,
        SongSeconds = metadata.SongSeconds
    };

    public BeatmapMetadata ToMetadata() => new()
    {
        IsChroma = IsChroma,
        LightEvents = LightEvents,
        TotalEvents = TotalEvents,
        GroupLightEvents = GroupLightEvents,
        SongSeconds = SongSeconds
    };
}

/// <summary>Gives maps their metadata and parses only those that were never read before.</summary>
public sealed class BeatmapMetadataCache(IDbContextFactory<BeatLedDbContext> dbFactory, ILogger<BeatmapMetadataCache> logger)
{
    /// <summary>Results are written after this many maps, so closing the app during the first scan loses little.</summary>
    private const int BatchSize = 100;

    private readonly SemaphoreSlim databaseLock = new(1, 1);
    /// <summary>Everything in the table. Null until first used.</summary>
    private ConcurrentDictionary<string, BeatmapMetadata>? known;

    /// <summary>Sets <see cref="BeatmapInfo.Metadata"/> of all downloaded maps.</summary>
    /// <param name="progress">Called with the number of finished maps, from any thread.</param>
    public async Task LoadAsync(IEnumerable<BeatmapInfo> maps, Action<int>? progress = null, CancellationToken ct = default)
    {
        var cache = await GetKnownAsync();
        int done = 0;
        foreach (var batch in maps.Where(map => map.Metadata is null && !map.NotDownloaded).Chunk(BatchSize))
        {
            var found = new ConcurrentDictionary<string, BeatmapMetadata>(StringComparer.OrdinalIgnoreCase);
            try
            {
                await Parallel.ForEachAsync(batch, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct }, async (map, _) =>
                {
                    string? key = GetKey(map, map.AudioFilePath);
                    if (key is not null && cache.TryGetValue(key, out var metadata))
                        map.SetMetadata(metadata);
                    else if (await map.ReadMetadataAsync() is { } read && key is not null)
                        found[key] = read;
                    progress?.Invoke(Interlocked.Increment(ref done));
                });
            }
            finally
            {
                await SaveAsync(cache, found);
            }
        }
    }

    /// <summary>The ids of all maps that were read before, see <see cref="GetMapId"/>. They may have been edited since.</summary>
    public async Task<HashSet<string>> GetKnownMapsAsync() =>
        (await GetKnownAsync()).Keys.Select(key => key[..Math.Max(key.LastIndexOf('-'), 0)]).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The <see cref="BeatmapInfo.Key"/> of the map in a folder with this name.</summary>
    public static string GetMapId(string folderName) => folderName.Split(' ')[0];

    /// <summary>Sets the metadata if it is stored, without reading the map. False before anything else was loaded.</summary>
    public bool TrySetKnown(BeatmapInfo map)
    {
        if (known is not { } cache || GetKey(map, map.AudioFilePath) is not { } key || !cache.TryGetValue(key, out var metadata))
            return false;
        map.SetMetadata(metadata);
        return true;
    }

    /// <summary>
    /// Made from the names, sizes and dates of the map's files. The hash of the map would do the same, but has to read
    /// all files, which takes seconds for a hundred maps. Null if a file is missing.
    /// Changing it for a map means that everything stored about the map is found out again.
    /// </summary>
    internal static string? GetKey(BeatmapInfo map, params string?[] otherFiles)
    {
        var files = (map.Difficulties ?? [])
            .SelectMany(difficulty => new[] { difficulty.DifficultyPath, difficulty.LightShowFilePath })
            .Concat(otherFiles)
            .Where(path => !string.IsNullOrEmpty(path))
            .Append(Path.Combine(map.BeatmapPath, "Info.dat"));

        Dictionary<string, BeatmapFile> listed;
        try
        {
            // One question to the drive instead of one per file, and none if the library was loaded with the list.
            listed = (map.Files ?? BeatmapList.ListFiles(map.BeatmapPath)).ToDictionary(file => file.Name, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        var description = new StringBuilder(Path.GetFileName(map.BeatmapPath));
        foreach (string? path in files)
        {
            string name = Path.GetFileName(path!);
            if (!listed.TryGetValue(name, out var file) || !string.Equals(Path.GetDirectoryName(path), map.BeatmapPath, StringComparison.OrdinalIgnoreCase))
            {
                // Some maps have files in folders of their own.
                var info = new FileInfo(path!);
                if (!info.Exists)
                    return null;
                file = new(name, info.Length, info.LastWriteTimeUtc.Ticks);
            }
            // The name as the map spells it, or the key would differ from the ones stored earlier.
            description.Append('|').Append(name).Append('|').Append(file.Length).Append('|').Append(file.ModifiedTicks);
        }
        return $"{map.Key}-{Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(description.ToString())))}";
    }

    private async Task<ConcurrentDictionary<string, BeatmapMetadata>> GetKnownAsync()
    {
        await databaseLock.WaitAsync();
        try
        {
            if (known is not null)
                return known;
            await using var db = await dbFactory.CreateDbContextAsync();
            var rows = await db.BeatmapMetadata.AsNoTracking().ToListAsync();
            return known = new(rows.Select(row => KeyValuePair.Create(row.Key, row.ToMetadata())), StringComparer.OrdinalIgnoreCase);
        }
        finally
        {
            databaseLock.Release();
        }
    }

    private async Task SaveAsync(ConcurrentDictionary<string, BeatmapMetadata> cache, ConcurrentDictionary<string, BeatmapMetadata> found)
    {
        if (found.IsEmpty)
            return;
        await databaseLock.WaitAsync();
        try
        {
            // Another filter run may have checked and stored the same maps meanwhile.
            var rows = found.Where(result => cache.TryAdd(result.Key, result.Value))
                .Select(result => StoredBeatmapMetadata.From(result.Key, result.Value))
                .ToList();
            await using var db = await dbFactory.CreateDbContextAsync();
            db.BeatmapMetadata.AddRange(rows);
            await db.SaveChangesAsync();
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException) // a locked database is a plain DbException
        {
            // The filter still works, these maps are just parsed again after a restart.
            logger.LogError(ex, "Could not store the metadata of the beatmaps.");
        }
        finally
        {
            databaseLock.Release();
        }
    }
}
