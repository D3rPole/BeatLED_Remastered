using BeatLED_Remastered.Data;
using BeatmapPlayer.Beatsaber;
using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;
using System.Data.Common;

namespace BeatLED_Remastered.Services;

/// <summary>
/// The hash of a map, stored in the database. The key changes with the map's files, so an edited or updated map is
/// hashed again. If the calculation of the hash changes, empty the table in a migration.
/// </summary>
public class BeatmapHash
{
    /// <summary>BeatSaver id and a fingerprint of the files, see <see cref="BeatmapMetadataCache.GetKey"/>.</summary>
    public string Key { get; set; } = "";
    public string Hash { get; set; } = "";
}

/// <summary>Gives maps their hash and reads the files of only those that were never hashed before.</summary>
public sealed class BeatmapHashCache(IDbContextFactory<BeatLedDbContext> dbFactory, ILogger<BeatmapHashCache> logger)
{
    /// <summary>Results are written after this many maps, so closing the app during the first run loses little.</summary>
    private const int BatchSize = 100;

    private readonly SemaphoreSlim running = new(1, 1);

    /// <summary>Sets <see cref="BeatmapInfo.Hash"/> of all maps.</summary>
    /// <param name="knownOnly">Reads no files: sets only the hashes of maps that are stored and whose files are listed.</param>
    public async Task LoadHashesAsync(IReadOnlyCollection<BeatmapInfo> maps, CancellationToken ct = default, bool knownOnly = false)
    {
        await running.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var known = await db.BeatmapHashes.AsNoTracking().ToDictionaryAsync(row => row.Key, row => row.Hash, ct);

            // The known ones first: they are quick, and a playlist opened meanwhile then has less to wait for.
            var unknown = new List<(BeatmapInfo Map, string? Key)>();
            foreach (var map in maps)
            {
                ct.ThrowIfCancellationRequested();
                if (map.KnownHash is not null || (knownOnly && map.Files is null))
                    continue;
                string? key = BeatmapMetadataCache.GetKey(map, map.AudioDataFile);
                if (key is not null && known.TryGetValue(key, out string? hash))
                    map.SetHash(hash);
                else
                    unknown.Add((map, key));
            }

            if (knownOnly)
                return;

            foreach (var batch in unknown.Chunk(BatchSize))
            {
                var found = new ConcurrentDictionary<string, string>();
                await Parallel.ForEachAsync(batch, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct }, (item, _) =>
                {
                    try
                    {
                        if (item.Map.Hash is { Length: > 0 } hash && item.Key is not null)
                            found[item.Key] = hash;
                    }
                    catch (Exception ex)
                    {
                        // One broken map must not stop the others.
                        logger.LogWarning("Could not hash {BeatmapPath}: {Reason}", item.Map.BeatmapPath, ex.Message);
                    }
                    return ValueTask.CompletedTask;
                });
                await SaveAsync(db, known, found);
            }
        }
        finally
        {
            running.Release();
        }
    }

    private async Task SaveAsync(BeatLedDbContext db, Dictionary<string, string> known, ConcurrentDictionary<string, string> found)
    {
        try
        {
            // Copies of a map in different folders have the same key.
            db.BeatmapHashes.AddRange(found.Where(result => known.TryAdd(result.Key, result.Value))
                .Select(result => new BeatmapHash { Key = result.Key, Hash = result.Value }));
            await db.SaveChangesAsync();
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException) // a locked database is a plain DbException
        {
            // The maps have their hash, it is just calculated again after a restart.
            logger.LogError(ex, "Could not store the hashes of the beatmaps.");
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }
}
