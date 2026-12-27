using BeatmapPlayer.Beatsaber;

namespace BeatLED_Remastered.Services;

/// <summary>A map that is in the library in more than one folder.</summary>
/// <param name="Copies">The best copy to keep comes first.</param>
public sealed record DuplicateBeatmaps(string Hash, IReadOnlyList<BeatmapInfo> Copies)
{
    public BeatmapInfo Keep => Copies[0];
    public IEnumerable<BeatmapInfo> Extra => Copies.Skip(1);

    /// <summary>
    /// Finds maps with the same <see cref="BeatmapInfo.Hash"/>. Different versions of a map are no duplicates. Load the
    /// hashes before, or this reads the files of the whole library.
    /// </summary>
    /// <param name="playingPath">Folder of the map that is playing. This copy is kept, so the music goes on.</param>
    public static List<DuplicateBeatmaps> Find(BeatmapList library, string? playingPath)
    {
        return library.GetBeatmaps()
            .Select(map => (Map: map, Hash: TryGetHash(map)))
            .Where(item => !string.IsNullOrEmpty(item.Hash))
            .GroupBy(item => item.Hash!, item => item.Map, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => new DuplicateBeatmaps(group.Key, group
                .Where(map => File.Exists(Path.Combine(map.BeatmapPath, "Info.dat")) && !IsLinked(library.DirectoryPath, map.BeatmapPath))
                // The hash does not cover the song, so a copy without it must not be the one that stays.
                .OrderByDescending(map => File.Exists(map.AudioFilePath))
                .ThenByDescending(map => string.Equals(map.BeatmapPath, playingPath, StringComparison.OrdinalIgnoreCase))
                .ThenBy(map => Directory.GetCreationTimeUtc(map.BeatmapPath))
                .ThenBy(map => map.BeatmapPath, StringComparer.OrdinalIgnoreCase)
                .ToList()))
            .Where(duplicate => duplicate.Copies.Count > 1)
            .OrderBy(duplicate => duplicate.Keep.Title)
            .ToList();
    }

    private static string? TryGetHash(BeatmapInfo map)
    {
        try
        {
            return map.Hash;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Behind a linked folder is not a copy but the same map again: deleting it would delete the only one.</summary>
    private static bool IsLinked(string libraryPath, string mapPath)
    {
        for (string? path = mapPath; path is not null && path.Length > libraryPath.Length; path = Path.GetDirectoryName(path))
        {
            if (new DirectoryInfo(path).LinkTarget is not null)
                return true;
        }
        return false;
    }
}
