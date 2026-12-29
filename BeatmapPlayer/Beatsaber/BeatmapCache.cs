using System.Collections.Concurrent;

namespace BeatmapPlayer.Beatsaber;

/// <summary>A file of a map as the listing of its folder shows it.</summary>
public readonly record struct BeatmapFile(string Name, long Length, long ModifiedTicks);

/// <summary>What is remembered about a map, so that it can be listed without reading it from a slow drive again.</summary>
public sealed class CachedBeatmap
{
    /// <summary>Date of the folder. It changes if files are added or removed, but not if a file is edited.</summary>
    public long FolderModifiedTicks { get; init; }
    /// <summary>Date of Info.dat when <see cref="Info"/> was read.</summary>
    public long InfoModifiedTicks { get; init; }
    /// <summary>The unchanged content of Info.dat, so a change of the parser needs no new cache.</summary>
    public byte[] Info { get; init; } = [];
    /// <summary>Null until <see cref="BeatmapList.FindChangedMaps"/> has listed the folder.</summary>
    public IReadOnlyList<BeatmapFile>? Files { get; init; }

    public CachedBeatmap WithFiles(IReadOnlyList<BeatmapFile> files) => new()
    {
        FolderModifiedTicks = FolderModifiedTicks,
        InfoModifiedTicks = InfoModifiedTicks,
        Info = Info,
        Files = files
    };
}

/// <summary>The maps of a library by folder. Loading and storing it is up to the app. Can be used from several threads.</summary>
public sealed class BeatmapCache(IEnumerable<KeyValuePair<string, CachedBeatmap>> stored)
{
    // Exact spelling: a folder renamed from "a" to "A" is simply read again.
    private readonly ConcurrentDictionary<string, CachedBeatmap> maps = new(stored, StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> used = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> changed = new(StringComparer.Ordinal);

    /// <summary>A folder could not be listed, so an unused entry does not mean that the map is gone.</summary>
    public bool IsIncomplete { get; internal set; }

    internal CachedBeatmap? Find(string path) => maps.GetValueOrDefault(path);

    internal CachedBeatmap? Use(string path, long folderModifiedTicks)
    {
        if (!maps.TryGetValue(path, out var map) || map.FolderModifiedTicks != folderModifiedTicks)
            return null;
        used[path] = 0;
        return map;
    }

    internal void Set(string path, CachedBeatmap map)
    {
        maps[path] = map;
        used[path] = 0;
        changed[path] = 0;
    }

    /// <summary>Forgets a map, so it is read again the next time.</summary>
    internal void Remove(string path)
    {
        maps.TryRemove(path, out _);
        used.TryRemove(path, out _);
        changed.TryRemove(path, out _);
    }

    /// <summary>There is something to store.</summary>
    public bool HasChanged => !changed.IsEmpty;

    /// <summary>The entries that are new or different since the last call.</summary>
    public List<KeyValuePair<string, CachedBeatmap>> TakeChanged()
    {
        var result = new List<KeyValuePair<string, CachedBeatmap>>();
        foreach (string path in changed.Keys)
        {
            if (changed.TryRemove(path, out _) && maps.TryGetValue(path, out var map))
                result.Add(new(path, map));
        }
        return result;
    }

    public bool IsUsed(string path) => used.ContainsKey(path);
}
