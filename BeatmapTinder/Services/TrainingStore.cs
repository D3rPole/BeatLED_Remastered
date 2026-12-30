using BeatLED_Remastered.Data;
using BeatmapPlayer.Beatsaber;
using Microsoft.EntityFrameworkCore;

namespace BeatmapTinder.Services;

/// <summary>The decisions and markers of the user, in BeatLED's database.</summary>
public sealed class TrainingStore(IDbContextFactory<BeatLedDbContext> dbFactory)
{
    private readonly SemaphoreSlim saving = new(1, 1);
    private Dictionary<string, TrainingMap> maps = new(StringComparer.OrdinalIgnoreCase);

    public async Task LoadAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        maps = (await db.TrainingMaps.AsNoTracking().Include(map => map.Markers).ToListAsync())
            .ToDictionary(map => map.Folder, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Null if nothing is stored about the map.</summary>
    public TrainingMap? Find(BeatmapInfo map) => Find(GetFolder(map));

    /// <param name="folder">Name of the folder of the map, without the path.</param>
    public TrainingMap? Find(string folder) => maps.GetValueOrDefault(folder);

    /// <summary>How many maps were chosen for the training and how many left out.</summary>
    public (int Included, int Excluded) Count()
    {
        var current = maps.Values;
        return (current.Count(map => map.Choice == TrainingChoice.Include), current.Count(map => map.Choice == TrainingChoice.Exclude));
    }

    /// <summary>Changes a map and writes it to the database. If that fails, the change is undone and the error thrown.</summary>
    public async Task ChangeAsync(BeatmapInfo info, Action<TrainingMap> change)
    {
        await saving.WaitAsync();
        try
        {
            string folder = GetFolder(info);
            var old = maps.GetValueOrDefault(folder);
            var changed = new TrainingMap
            {
                Folder = old?.Folder ?? folder,
                Title = info.Title,
                Choice = old?.Choice,
                MarkersFrom = old?.MarkersFrom,
                Markers = [.. (old?.Markers ?? []).Select(Copy)]
            };
            change(changed);
            changed.ChangedAt = DateTime.Now;
            changed.Markers.Sort((a, b) => a.StartMs.CompareTo(b.StartMs));

            await using (var db = await dbFactory.CreateDbContextAsync())
            {
                await using var transaction = await db.Database.BeginTransactionAsync();
                // Its markers go with it.
                await db.TrainingMaps.Where(map => map.Folder == changed.Folder).ExecuteDeleteAsync();
                if (changed.Choice is not null || changed.MarkersFrom is not null)
                    db.TrainingMaps.Add(changed);
                await db.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            // A new dictionary, as the page may be reading the old one.
            maps = new(maps, StringComparer.OrdinalIgnoreCase) { [folder] = changed };
        }
        finally
        {
            saving.Release();
        }
    }

    public static TrainingMarker Copy(TrainingMarker marker) =>
        new() { Id = marker.Id, Kind = marker.Kind, StartMs = marker.StartMs, EndMs = marker.EndMs };

    private static string GetFolder(BeatmapInfo map) => Path.GetFileName(map.BeatmapPath);
}
