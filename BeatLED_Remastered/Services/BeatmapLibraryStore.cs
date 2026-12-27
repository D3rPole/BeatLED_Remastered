using BeatLED_Remastered.Data;
using BeatmapPlayer.Beatsaber;
using Microsoft.EntityFrameworkCore;
using System.Data.Common;
using System.Text.Json;

namespace BeatLED_Remastered.Services;

/// <summary>A <see cref="CachedBeatmap"/> in the database.</summary>
public class StoredBeatmap
{
    /// <summary>Folder of the map.</summary>
    public string Path { get; set; } = "";
    public long FolderModifiedTicks { get; set; }
    public long InfoModifiedTicks { get; set; }
    public byte[] Info { get; set; } = [];
    /// <summary>JSON list of <see cref="BeatmapFile"/>.</summary>
    public string? Files { get; set; }
}

/// <summary>Keeps the <see cref="BeatmapCache"/> in the database.</summary>
public sealed class BeatmapLibraryStore(IDbContextFactory<BeatLedDbContext> dbFactory, ILogger<BeatmapLibraryStore> logger)
{
    private const int BatchSize = 500;
    private readonly SemaphoreSlim saving = new(1, 1);

    public async Task<BeatmapCache> LoadAsync()
    {
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync();
            var rows = await db.Beatmaps.AsNoTracking().ToListAsync();
            return new(rows.Select(row => KeyValuePair.Create(row.Path, new CachedBeatmap
            {
                FolderModifiedTicks = row.FolderModifiedTicks,
                InfoModifiedTicks = row.InfoModifiedTicks,
                Info = row.Info,
                Files = row.Files is null ? null : JsonSerializer.Deserialize<BeatmapFile[]>(row.Files)
            })));
        }
        catch (Exception ex) when (ex is DbException or JsonException)
        {
            // Everything is read from the drive then.
            logger.LogError(ex, "Could not load the stored beatmaps.");
            return new([]);
        }
    }

    /// <summary>Stores new and changed maps and removes those that are no longer in the library.</summary>
    public async Task SaveAsync(BeatmapCache cache, CancellationToken ct = default)
    {
        await saving.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var stored = (await db.Beatmaps.Select(row => row.Path).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);

            foreach (var batch in cache.TakeChanged().Chunk(BatchSize))
            {
                foreach (var (path, map) in batch)
                {
                    var row = new StoredBeatmap
                    {
                        Path = path,
                        FolderModifiedTicks = map.FolderModifiedTicks,
                        InfoModifiedTicks = map.InfoModifiedTicks,
                        Info = map.Info,
                        Files = map.Files is null ? null : JsonSerializer.Serialize(map.Files)
                    };
                    db.Entry(row).State = stored.Contains(path) ? EntityState.Modified : EntityState.Added;
                }
                await db.SaveChangesAsync(ct);
                db.ChangeTracker.Clear();
            }

            if (cache.IsIncomplete)
                return;
            foreach (var batch in stored.Where(path => !cache.IsUsed(path)).Chunk(BatchSize))
                await db.Beatmaps.Where(row => batch.Contains(row.Path)).ExecuteDeleteAsync(ct);
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException) // a locked database is a plain DbException
        {
            // The library works, the maps are just read again after a restart.
            logger.LogError(ex, "Could not store the beatmaps.");
        }
        finally
        {
            saving.Release();
        }
    }
}
