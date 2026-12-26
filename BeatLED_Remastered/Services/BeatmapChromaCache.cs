using BeatLED_Remastered.Data;
using BeatmapPlayer.Beatsaber;
using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;

namespace BeatLED_Remastered.Services;

/// <summary>
/// Whether a map uses Chroma or Noodle, stored in the database. The key changes with the map's files, so an edited or
/// updated map is checked again. If the detection itself changes, empty the table in a migration.
/// </summary>
public class BeatmapChroma
{
    /// <summary>BeatSaver id and a fingerprint of the files, see <see cref="BeatmapChromaCache.GetKey"/>.</summary>
    public string Key { get; set; } = "";
    public bool IsChroma { get; set; }
}

/// <summary>Finds out which maps use Chroma or Noodle and parses only those that were never checked before.</summary>
public sealed class BeatmapChromaCache(IDbContextFactory<BeatLedDbContext> dbFactory, ILogger<BeatmapChromaCache> logger)
{
    /// <summary>Results are written after this many maps, so closing the app during the first scan loses little.</summary>
    private const int BatchSize = 200;

    private readonly SemaphoreSlim databaseLock = new(1, 1);
    /// <summary>Everything in the table. Null until first used.</summary>
    private ConcurrentDictionary<string, bool>? known;

    /// <summary>Sets <see cref="BeatmapInfo.IsChroma"/> of all maps.</summary>
    public async Task DetectAsync(IEnumerable<BeatmapInfo> maps)
    {
        var cache = await LoadAsync();
        foreach (var batch in maps.Where(map => map.IsChroma is null && !map.NotDownloaded).Chunk(BatchSize))
        {
            var found = new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            await Parallel.ForEachAsync(batch, new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (map, _) =>
            {
                // If the info file already tells, there is nothing to look up or to store.
                string? key = map.HasFancyLightingRequirements ? null : GetKey(map);
                if (key is not null && cache.TryGetValue(key, out bool isChroma))
                    map.SetChroma(isChroma);
                else if (await map.DetectChromaAsync() is { } detected && key is not null)
                    found[key] = detected;
            });
            await SaveAsync(cache, found);
        }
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

        var description = new StringBuilder(Path.GetFileName(map.BeatmapPath));
        foreach (string? path in files)
        {
            var file = new FileInfo(path!);
            if (!file.Exists)
                return null;
            description.Append('|').Append(file.Name).Append('|').Append(file.Length).Append('|').Append(file.LastWriteTimeUtc.Ticks);
        }
        return $"{map.Key}-{Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(description.ToString())))}";
    }

    private async Task<ConcurrentDictionary<string, bool>> LoadAsync()
    {
        await databaseLock.WaitAsync();
        try
        {
            if (known is not null)
                return known;
            await using var db = await dbFactory.CreateDbContextAsync();
            var rows = await db.BeatmapChroma.AsNoTracking().ToListAsync();
            return known = new(rows.Select(row => KeyValuePair.Create(row.Key, row.IsChroma)), StringComparer.OrdinalIgnoreCase);
        }
        finally
        {
            databaseLock.Release();
        }
    }

    private async Task SaveAsync(ConcurrentDictionary<string, bool> cache, ConcurrentDictionary<string, bool> found)
    {
        if (found.IsEmpty)
            return;
        await databaseLock.WaitAsync();
        try
        {
            // Another filter run may have checked and stored the same maps meanwhile.
            var rows = found.Where(result => cache.TryAdd(result.Key, result.Value))
                .Select(result => new BeatmapChroma { Key = result.Key, IsChroma = result.Value })
                .ToList();
            await using var db = await dbFactory.CreateDbContextAsync();
            db.BeatmapChroma.AddRange(rows);
            await db.SaveChangesAsync();
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException) // a locked database is a plain DbException
        {
            // The filter still works, these maps are just parsed again after a restart.
            logger.LogError(ex, "Could not store which beatmaps use Chroma.");
        }
        finally
        {
            databaseLock.Release();
        }
    }
}
