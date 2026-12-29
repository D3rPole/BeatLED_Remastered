using BeatmapPlayer.Beatsaber;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace BeatLED_Remastered.Services;

/// <summary>What <see cref="BeatmapFinder"/> looks for.</summary>
public sealed record BeatmapSearch
{
    public const string RandomOrder = "random";

    public string Text { get; init; } = "";
    /// <summary><see cref="RandomOrder"/> or one of the orders of the Beatmaps page.</summary>
    public string Order { get; init; } = RandomOrder;
    public bool? Chroma { get; init; }
    public LightsFilter Lights { get; init; } = LightsFilter.All;
    /// <summary>Decides by the name of the folder, before anything of the map is read. Null for all maps.</summary>
    public Func<string, bool>? Folder { get; init; }
}

/// <summary>
/// Finds maps one after the other and reads only as many as are asked for. The Beatmaps page loads the whole library
/// instead, which takes many minutes with a new database and a network drive.
/// </summary>
public sealed class BeatmapFinder(BeatmapMetadataCache metadataCache, BeatmapLibraryStore libraryStore, ConfigService configService)
{
    /// <summary>Info.dat files read at once. They are small, so nearly all the time is spent waiting for the drive.</summary>
    private const int ParallelInfos = 8;
    /// <summary>Maps parsed at once. Leaves room on a small processor for the map that plays meanwhile.</summary>
    private static readonly int ParallelMaps = Math.Clamp(Environment.ProcessorCount / 2, 2, 4);

    private readonly ConcurrentDictionary<string, BeatmapInfo> opened = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim loading = new(1, 1);
    private Library? library;

    /// <summary>The folders of the library as they were when it was first used.</summary>
    private sealed record Library(string Path, BeatmapCache Cache, DirectoryInfo[] Folders);

    /// <param name="Map">Null if the folder is no map or does not fit.</param>
    /// <param name="IsKnown">Nothing has to be read to know that it fits.</param>
    private readonly record struct Candidate(BeatmapInfo? Map, bool IsKnown, DirectoryInfo[]? Folders = null);

    /// <summary>File of the cover. Null for any folder that is not a map found here.</summary>
    public string? FindCover(string mapDirectory) => opened.GetValueOrDefault(mapDirectory)?.ThumbnailPath is { Length: > 0 } path ? path : null;

    /// <summary>
    /// The maps that fit, with their metadata. While nobody asks for the next one, nothing is read, apart from the few
    /// maps already begun. Orders by name and the like need the Info.dat of all maps first, the one by lights every map.
    /// </summary>
    /// <param name="progress">Called with the number of maps looked at and of all maps, from any thread.</param>
    public async IAsyncEnumerable<BeatmapInfo> FindAsync(BeatmapSearch search, Action<int, int>? progress = null, [EnumeratorCancellation] CancellationToken ct = default)
    {
        // Not on the caller's thread, which may be the one of a page.
        var current = await Task.Run(LoadLibraryAsync, ct);
        int minLights = search.Lights == LightsFilter.NotBoring ? configService.GetSettings().General.MinLightsPerMinute : 0;
        bool Fits(BeatmapInfo map) => BeatmapService.Fits(map, search.Text, search.Chroma, search.Lights, minLights);

        var folders = current.Folders.Where(folder => search.Folder?.Invoke(folder.Name) != false).ToArray();
        int looked = 0, total = folders.Length;
        bool isRandom = search.Order == BeatmapSearch.RandomOrder;
        if (isRandom)
        {
            Random.Shared.Shuffle(folders);
            // Maps read earlier first, so there is something to see at once.
            var known = await metadataCache.GetKnownMapsAsync();
            folders = [.. folders.OrderByDescending(folder => known.Contains(BeatmapMetadataCache.GetMapId(folder.Name)))];
        }
        else if (search.Order == "downloaded")
        {
            folders = [.. folders.OrderByDescending(folder => folder.CreationTimeUtc)];
        }
        if (search.Text.Length > 0)
            folders = [.. folders.OrderByDescending(folder => folder.Name.Contains(search.Text, StringComparison.OrdinalIgnoreCase))];
        bool needsAll = !isRandom && search.Order != "downloaded";

        // First only what Info.dat tells.
        var later = new List<BeatmapInfo>();
        async IAsyncEnumerable<Candidate> OpenAsync([EnumeratorCancellation] CancellationToken ct = default)
        {
            var next = new Queue<DirectoryInfo[]>([folders]);
            while (next.TryDequeue(out var level))
            {
                await foreach (var candidate in SelectAhead(ToAsync(level), folder => Task.Factory.StartNew(() => Open(current.Cache, folder, search),
                    CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default), ParallelInfos, !isRandom, ct))
                {
                    if (candidate.Folders is { Length: > 0 } inside)
                    {
                        // A folder with more maps.
                        inside = [.. inside.Where(folder => search.Folder?.Invoke(folder.Name) != false)];
                        Interlocked.Add(ref total, inside.Length);
                        next.Enqueue(inside);
                    }
                    if (candidate is { Map: { } map, IsKnown: false } && isRandom && search.Chroma is { } chroma && map.MentionsFancyLighting != chroma)
                    {
                        // Will hardly fit, so it is read only after all others.
                        later.Add(map);
                        continue;
                    }
                    progress?.Invoke(Interlocked.Increment(ref looked), Volatile.Read(ref total));
                    if (candidate.Map is not null)
                        yield return candidate;
                }
            }
            foreach (var map in later)
            {
                yield return new(map, false);
                progress?.Invoke(Interlocked.Increment(ref looked), Volatile.Read(ref total));
            }
        }

        var candidates = OpenAsync(ct);
        if (needsAll)
        {
            var all = new List<Candidate>();
            await foreach (var candidate in candidates)
                all.Add(candidate);
            if (search.Order == "lights")
            {
                looked = 0;
                total = all.Count;
                await foreach (var _ in SelectAhead(ToAsync(all), ReadAsync, ParallelMaps, false, ct))
                    progress?.Invoke(Interlocked.Increment(ref looked), total);
            }
            var sorted = BeatmapService.Sort(all.Select(candidate => new BeatmapDirectoryItem(candidate.Map!.Title, candidate.Map)), search.Order)
                .Select(item => new Candidate(((BeatmapDirectoryItem)item).BeatmapInfo, false));
            candidates = ToAsync(sorted);
            await SaveAsync(current.Cache);
        }

        try
        {
            await foreach (var map in SelectAhead(candidates, ReadAsync, ParallelMaps, !isRandom, ct))
            {
                if (map is null || !Fits(map))
                    continue;
                await SaveAsync(current.Cache);
                yield return map;
            }
        }
        finally
        {
            await SaveAsync(current.Cache);
        }

        Task<BeatmapInfo?> ReadAsync(Candidate candidate) => candidate.IsKnown
            ? Task.FromResult(candidate.Map)
            : Task.Run(async () =>
            {
                var map = candidate.Map!;
                try
                {
                    BeatmapList.LoadFiles(current.Cache, map);
                    await metadataCache.LoadAsync([map]);
                    return map;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return null;
                }
            });
    }

    private Candidate Open(BeatmapCache cache, DirectoryInfo folder, BeatmapSearch search)
    {
        try
        {
            if (!opened.TryGetValue(folder.FullName, out var map))
            {
                map = BeatmapList.OpenMap(cache, folder);
                if (map is null)
                    return new(null, false, BeatmapList.ListFolders(folder.FullName));
                map = opened.GetOrAdd(folder.FullName, map);
            }
            // Only the text is certain already, the lights may not be known.
            if (!BeatmapService.Fits(map, search.Text, map.IsChroma is null ? null : search.Chroma, LightsFilter.All, 0))
                return default;
            // Without the list of files, this would be another question to the drive.
            bool isKnown = map.Metadata is not null || (map.Files is not null && metadataCache.TrySetKnown(map));
            return new(map, isKnown);
        }
        catch (Exception)
        {
            // Skips only this map, whatever is wrong with its files.
            return default;
        }
    }

    private async Task<Library> LoadLibraryAsync()
    {
        await loading.WaitAsync();
        try
        {
            string directory = configService.GetSettings().General.BeatmapDirectory;
            if (library is not null && library.Path == directory)
                return library;
            if (!Directory.Exists(directory))
                throw new DirectoryNotFoundException("The beatmap directory does not exist.");
            // Paths are compared as text later on, so "C:/Maps" has to become "C:\Maps".
            var folders = Task.Run(() => BeatmapList.ListFolders(Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory))));
            var cache = await libraryStore.LoadAsync();
            return library = new(directory, cache, await folders);
        }
        finally
        {
            loading.Release();
        }
    }

    private Task SaveAsync(BeatmapCache cache) => cache.HasChanged ? Task.Run(() => libraryStore.SaveAsync(cache)) : Task.CompletedTask;

    private static async IAsyncEnumerable<T> ToAsync<T>(IEnumerable<T> items)
    {
        foreach (var item in items)
            yield return item;
        await Task.CompletedTask;
    }

    /// <summary>
    /// Works on several items at once, but takes new ones only while somebody waits for a result.
    /// </summary>
    /// <param name="ordered">Keeps the order of the source. Otherwise the first finished one comes first.</param>
    private static async IAsyncEnumerable<TOut> SelectAhead<TIn, TOut>(IAsyncEnumerable<TIn> source, Func<TIn, Task<TOut>> select, int parallel, bool ordered,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        await using var items = source.GetAsyncEnumerator(ct);
        var running = new List<Task<TOut>>();
        Task<bool>? moving = null;
        bool ended = false;
        try
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                if (moving is { IsCompleted: true })
                {
                    if (await moving)
                        running.Add(select(items.Current));
                    else
                        ended = true;
                    moving = null;
                }
                if (!ended && moving is null && running.Count < parallel)
                {
                    moving = items.MoveNextAsync().AsTask();
                    if (moving.IsCompleted)
                        continue;
                }

                var finished = ordered ? running.FirstOrDefault() : running.Find(task => task.IsCompleted);
                if (finished is { IsCompleted: true })
                {
                    running.Remove(finished);
                    yield return await finished;
                    continue;
                }
                if (ended && running.Count == 0)
                    yield break;

                var waiting = (ordered ? running.Take(1) : running).Cast<Task>().ToList();
                if (moving is not null)
                    waiting.Add(moving);
                await Task.WhenAny(waiting).WaitAsync(ct);
            }
        }
        finally
        {
            // The source must not be closed while it still moves.
            if (moving is not null)
                await moving.ContinueWith(_ => { }, TaskScheduler.Default);
        }
    }
}
