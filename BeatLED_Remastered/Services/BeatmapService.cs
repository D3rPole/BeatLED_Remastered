using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Lighting;
using BeatLED.Beatsaber;
using BeatmapPlayer.Beatsaber;
using Newtonsoft.Json;
using Nextended.Core.Extensions;
using System.Diagnostics;
using System.Globalization;

namespace BeatLED_Remastered.Services;

/// <summary>Which maps are listed, by their light events.</summary>
public enum LightsFilter { All, WithLights, NotBoring }

/// <summary>Which maps are listed, by their use of Chroma or Noodle.</summary>
public enum ChromaFilter { All, Only, Without }

public class BeatmapService : IDisposable, IRingRotation
{
    private readonly BeatmapPlayer.Beatsaber.BeatmapPlayer beatmapPlayer;
    private readonly ConfigService configService;
    private readonly BeatmapMetadataCache metadataCache;
    private readonly BeatmapHashCache hashCache;
    private readonly BeatmapLibraryStore libraryStore;
    private readonly ILogger<BeatmapService> logger;

    #region Events

    public event Action OnDirectoryChanged;
    public event Action<BeatmapEventArgs> OnBeatmapEvent;
    public event Action OnRefreshStart;
    public event Action OnRefreshProgress;
    public event Action OnRefreshStop;
    /// <summary><see cref="MissingPlaylistSongs"/> is known after a refresh, or more exact than before. Raised on any thread.</summary>
    public event Action? OnMissingSongsFound;
    /// <summary><see cref="Duplicates"/> is known after a refresh, and there are some. Raised on any thread.</summary>
    public event Action? OnDuplicatesFound;
    public event Action OnBeatmapStartedPlaying;
    public event Action OnBeatmapStoppedPlaying;
    /// <summary>Playback paused (true) or resumed (false) through <see cref="PauseBeatmap"/>.</summary>
    public event Action<bool>? OnBeatmapPauseChanged;

    #endregion // Events

    #region Navigation

    public BeatmapList? CurrentList { get; private set; }
    public BeatmapList? MainDirectory { get; private set; }
    public BeatmapList? DisplayedList { get; private set; }
    /// <summary>Songs of all playlists that are not in the library. Null until they are known, shortly after a refresh.</summary>
    public IReadOnlyList<BeatmapInfo>? MissingPlaylistSongs { get; private set; }
    /// <summary>All maps have a hash. Until then nothing may ask for the missing ones, as that would read them all while others wait.</summary>
    private bool libraryHashed;
    /// <summary>Maps found several times after the last refresh, until the user has seen them. Null if there is nothing to tell.</summary>
    public List<DuplicateBeatmaps>? Duplicates { get; private set; }
    public bool Refreshing { get; private set; }
    private int loadedBeatmaps;
    public int LoadedBeatmaps => Volatile.Read(ref loadedBeatmaps);
    private int totalBeatmaps;
    /// <summary>0 until the folder was listed. Grows if there are folders with more maps.</summary>
    public int TotalBeatmaps => Volatile.Read(ref totalBeatmaps);

    #endregion Navigation

    #region PlayerStatus
    public BeatmapInfo? CurrentBeatmap => beatmapPlayer.CurrentBeatmap?.BeatmapInfo;
    public List<BeatmapInfo>? CurrentPlaylist { get; private set; }
    public int CurrentPlaylistIndex => CurrentPlaylist is { } playlist && index >= 0 && index < playlist.Count ? index : -1;
    public bool BeatmapActive => beatmapPlayer.IsActive;
    public bool IsPlaying => beatmapPlayer.IsPlaying;
    public bool IsPaused => beatmapPlayer.IsPaused;
    /// <summary>A beatmap plays or is about to, also while its song is still being opened.</summary>
    public bool IsInUse => beatmapPlayer.CurrentBeatmap is not null && !beatmapPlayer.IsPaused;
    public double Position
    {
        get
        {
            return beatmapPlayer.CurrentTime / (double)beatmapPlayer.Duration;
        }
        set
        {
            CurrentTime = (long)(value * beatmapPlayer.Duration);
        }
    }
    public long CurrentTime
    {
        get
        {
            return beatmapPlayer.CurrentTime;
        }
        set
        {
            beatmapPlayer?.CurrentTime = value;
        }
    }
    public long Duration => beatmapPlayer.Duration;
    // current playlist position
    private int index;

    #endregion // PlayerStatus

    #region Scene

    public RGB Color0 => RGB.FromBeatSaberColor(beatmapPlayer.CurrentBeatmap.BeatmapInfo.Color0) ?? new();
    public RGB Color1 => RGB.FromBeatSaberColor(beatmapPlayer.CurrentBeatmap.BeatmapInfo.Color1) ?? new();
    public RGB White => new RGB(255, 255, 255);
    public string currentEnvironment => beatmapPlayer.CurrentBeatmap?.BeatmapInfo.EnvironmentName ?? "DefaultEnvironment";
    public List<string> Environments { get; set; }

    #endregion Colors

    public List<BaseFixture> Scene { get; set; }
    public string? LoadedEnvironmentName { get; private set; }

    private const int targetFPS = 60;
    // Only the loop started with the current version keeps running; a new version ends all others.
    private int loopVersion;

    public BeatmapService(BeatmapPlayer.Beatsaber.BeatmapPlayer beatmapPlayer, ConfigService configService, BeatmapMetadataCache metadataCache, BeatmapHashCache hashCache, BeatmapLibraryStore libraryStore, ILogger<BeatmapService> logger)
    {
        this.metadataCache = metadataCache;
        this.libraryStore = libraryStore;
        this.hashCache = hashCache;
        this.logger = logger;
        this.beatmapPlayer = beatmapPlayer;
        this.configService = configService;
        beatmapPlayer.OnBeatmapEvent += BeatmapPlayer_OnBeatmapEvent;
        beatmapPlayer.OnBeatmapStartedPlaying += BeatmapPlayer_OnBeatmapStartedPlaying;
        beatmapPlayer.OnBeatmapStoppedPlaying += BeatmapPlayer_OnBeatmapStoppedPlaying;

        if (!Directory.Exists("Environments"))
        {
            Console.WriteLine("No existing Environments");
            return;
        }
        Environments = new();
        foreach (var file in Directory.EnumerateFiles("Environments"))
        {
            Environments.Add(Path.GetFileNameWithoutExtension(file));
        }
    }

    /// <summary>
    /// Ring rotation events seen since the app started. Ring rotation is global (not tied to
    /// one fixture), so ring mappings compare this counter to know when to kick.
    /// </summary>
    public int RingRotationCount => ringRotationCount;
    private int ringRotationCount;

    /// <summary>Direction of the last ring rotation event when the map sets one (0 or 1).</summary>
    public int? LastRingDirection { get; private set; }

    private void BeatmapPlayer_OnBeatmapEvent(BeatmapEventArgs args)
    {
        args.BeatmapLightEvent.WriteToConsole();
        if (args.BeatmapLightEvent.Type == BeatmapEventType.RingRotation)
        {
            LastRingDirection = args.BeatmapLightEvent.RingDirection;
            Interlocked.Increment(ref ringRotationCount);
        }
        if (Scene is null)
            return;
        foreach (var fixture in Scene)
        {
            fixture.ApplyEvent(args.BeatmapLightEvent);
        }
    }

    private void BeatmapPlayer_OnBeatmapStartedPlaying()
    {
        // Every start of a map ends up here, also next, previous and the queue while paused.
        StartLoop();
        OnBeatmapStartedPlaying?.Invoke();
    }

    private void BeatmapPlayer_OnBeatmapStoppedPlaying()
    {
        OnBeatmapStoppedPlaying?.Invoke();
    }

    public void Dispose()
    {
        missingSongsSearch?.Cancel();
        beatmapPlayer.OnBeatmapEvent -= BeatmapPlayer_OnBeatmapEvent;
        beatmapPlayer.OnBeatmapStartedPlaying -= BeatmapPlayer_OnBeatmapStartedPlaying;
        beatmapPlayer.OnBeatmapStoppedPlaying -= BeatmapPlayer_OnBeatmapStoppedPlaying;
        beatmapPlayer.OnBeatmapReachedEnd -= BeatmapPlayer_OnBeatmapReachedEnd;
    }

    public void OpenMainDirectory()
    {
        CurrentList = MainDirectory;
        DisplayedList = CurrentList;
        OnDirectoryChanged?.Invoke();
    }

    /// <summary>Held while the library or its files change: several downloads can finish at once, also during a refresh.</summary>
    private readonly SemaphoreSlim libraryLock = new(1, 1);

    /// <summary>Adds a map to the library.</summary>
    /// <param name="writeFiles">Creates the files. No refresh runs meanwhile, which would find half a map.</param>
    public async Task<bool> LoadMap(string mapDirectory, Func<Task> writeFiles, CancellationToken ct = default)
    {
        await libraryLock.WaitAsync(ct);
        try
        {
            await writeFiles();
            return await LoadMapCore(mapDirectory);
        }
        finally
        {
            libraryLock.Release();
        }
    }

    private async Task<bool> LoadMapCore(string mapDirectory)
    {
        if (MainDirectory is null)
            return false;

        bool loaded = await MainDirectory.LoadMap(mapDirectory);
        if (!loaded)
            return false;

        if (MissingPlaylistSongs is not null)
            MissingPlaylistSongs = MainDirectory.FindMissingPlaylistSongs(libraryHashed);
        CurrentList?.RefreshPlaylistItems();
        if (!ReferenceEquals(CurrentList, DisplayedList))
            DisplayedList?.RefreshPlaylistItems(CurrentList);
        OnDirectoryChanged?.Invoke();
        return true;
    }

    public async Task RefreshBeatmaps()
    {
        await libraryLock.WaitAsync();
        try
        {
            await RefreshBeatmapsCore();
        }
        finally
        {
            libraryLock.Release();
        }
    }

    private async Task RefreshBeatmapsCore()
    {
        Stopwatch sw = new();
        sw.Start();
        Refreshing = true;
        Interlocked.Exchange(ref loadedBeatmaps, 0);
        Interlocked.Exchange(ref totalBeatmaps, 0);
        missingSongsSearch?.Cancel();
        MissingPlaylistSongs = null;
        libraryHashed = false;
        Duplicates = null;
        OnRefreshStart?.Invoke();
        CurrentList = MainDirectory;
        try
        {
            var config = this.configService.GetSettings();
            string directory = config.General.BeatmapDirectory;
            // Not on the caller's thread, which is the one of the page: a network drive can take seconds to answer.
            var loadedLibrary = await Task.Run(async () =>
            {
                if (!Directory.Exists(directory))
                    return null;
                var list = new BeatmapList(directory);
                var stored = await libraryStore.LoadAsync();
                list.Populate(stored, ReportBeatmapsFound, ReportBeatmapProcessed);
                return new LoadedLibrary(list, stored);
            });
            if (loadedLibrary is null)
                return;
            MainDirectory = loadedLibrary.List;
            CurrentList = MainDirectory;
            OnDirectoryChanged?.Invoke();
            missingSongsSearch = new CancellationTokenSource();
            var ct = missingSongsSearch.Token;
            _ = Task.Run(() => CheckLibraryAsync(loadedLibrary.List, loadedLibrary.Cache, ct));
        }
        finally
        {
            logger.LogInformation($"{nameof(RefreshBeatmaps)} took {sw.ElapsedMilliseconds:F2} ms");
            Refreshing = false;
            sw.Stop();
            OnRefreshStop?.Invoke();
        }
    }

    private sealed record LoadedLibrary(BeatmapList List, BeatmapCache Cache);

    private CancellationTokenSource? missingSongsSearch;

    /// <summary>
    /// Runs in the background after a refresh. First looks for maps that were edited since they were stored, for example
    /// by another computer, as the list was made without reading them. Missing songs of playlists and duplicates are found by hash, and hashing a
    /// whole library for the first time takes half a minute or more.
    /// </summary>
    private async Task CheckLibraryAsync(BeatmapList library, BeatmapCache cache, CancellationToken ct)
    {
        try
        {
            // Stored now, so closing the app early does not lose the first, slow reading.
            await libraryStore.SaveAsync(cache, ct);
            await hashCache.LoadHashesAsync(library.GetBeatmaps().ToList(), ct, knownOnly: true);
            await FindMissingSongsEarlyAsync(library, ct);
            var changed = library.FindChangedMaps(cache, ct);
            await ReplaceMapsAsync(library, changed, ct);
            await libraryStore.SaveAsync(cache, ct);

            await hashCache.LoadHashesAsync(library.GetBeatmaps().ToList(), ct);

            // Under the lock, or a map that finishes downloading right now would stay in the list.
            await libraryLock.WaitAsync(ct);
            try
            {
                ct.ThrowIfCancellationRequested();
                MissingPlaylistSongs = library.FindMissingPlaylistSongs();
                libraryHashed = true;
                // An open playlist may have been listed before the hashes were known.
                CurrentList?.RefreshPlaylistItems();
                Duplicates = DuplicateBeatmaps.Find(library, CurrentBeatmap?.BeatmapPath) is { Count: > 0 } found ? found : null;
            }
            finally
            {
                libraryLock.Release();
            }
            OnMissingSongsFound?.Invoke();
            if (Duplicates is not null)
                OnDuplicatesFound?.Invoke();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // A new refresh has started and searches again.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not check the library for missing songs and duplicates.");
        }
    }

    /// <summary>
    /// Hashing thousands of new maps on a network drive can take an hour, but playlists also name the BeatSaver id of a
    /// song, and so do the folders of nearly all maps. Only the maps in other folders have to be hashed to know what is missing.
    /// </summary>
    private async Task FindMissingSongsEarlyAsync(BeatmapList library, CancellationToken ct)
    {
        await hashCache.LoadHashesAsync(library.GetBeatmaps().Where(map => !map.HasBeatSaverId).ToList(), ct);
        await libraryLock.WaitAsync(ct);
        try
        {
            ct.ThrowIfCancellationRequested();
            MissingPlaylistSongs = library.FindMissingPlaylistSongs(calculateHashes: false);
        }
        finally
        {
            libraryLock.Release();
        }
        OnMissingSongsFound?.Invoke();
    }

    private async Task ReplaceMapsAsync(BeatmapList library, List<BeatmapInfo> changed, CancellationToken ct)
    {
        if (changed.Count == 0)
            return;
        await libraryLock.WaitAsync(ct);
        try
        {
            ct.ThrowIfCancellationRequested();
            library.ReplaceMaps(changed);
            CurrentList?.RefreshPlaylistItems();
            // The filtered list is a copy.
            if (!ReferenceEquals(DisplayedList, CurrentList))
                DisplayedList?.ReplaceItems(changed.ToDictionary(map => map.BeatmapPath, StringComparer.OrdinalIgnoreCase));
        }
        finally
        {
            libraryLock.Release();
        }
        logger.LogInformation("{Count} beatmaps were edited since the last start.", changed.Count);
        OnDirectoryChanged?.Invoke();
    }

    private void ReportBeatmapsFound(int count)
    {
        Interlocked.Add(ref totalBeatmaps, count);
        OnRefreshProgress?.Invoke();
    }

    private void ReportBeatmapProcessed()
    {
        int loaded = Interlocked.Increment(ref loadedBeatmaps);
        if (loaded % 10 == 0 || loaded == TotalBeatmaps)
            OnRefreshProgress?.Invoke();
    }

    /// <summary>The map is the one that is playing, or a copy of it.</summary>
    public bool IsCurrentBeatmap(BeatmapInfo map) => CurrentBeatmap is { } current && IsSameMap(current, map);

    /// <summary>Never calculates a hash, as that would read all files of the maps.</summary>
    private static bool IsSameMap(BeatmapInfo a, BeatmapInfo b) =>
        ReferenceEquals(a, b)
        || (a.BeatmapPath.Length > 0 && string.Equals(a.BeatmapPath, b.BeatmapPath, StringComparison.OrdinalIgnoreCase))
        || (a.KnownHash is { Length: > 0 } hash && hash == b.KnownHash);

    /// <summary>File of the cover. Null for any folder that is not a map of the library or the rotation.</summary>
    public string? FindCover(string mapDirectory)
    {
        var known = (MainDirectory?.GetBeatmaps() ?? []).Concat(CurrentPlaylist?.ToList() ?? []);
        if (CurrentBeatmap is { } current)
            known = known.Append(current);
        return known.FirstOrDefault(map => map.BeatmapPath == mapDirectory)?.ThumbnailPath is { Length: > 0 } path ? path : null;
    }

    private int filterRequestVersion;

    /// <param name="progress">Called with the number of maps whose metadata is known and of all maps, from any thread.</param>
    public async Task FilterMapsAsync(string search, string order, bool? chromaFilter, LightsFilter lightsFilter = LightsFilter.All, Action<int, int>? progress = null)
    {
        if (CurrentList is not { } currentList)
            return;

        int requestVersion = Interlocked.Increment(ref filterRequestVersion);
        if (chromaFilter.HasValue || lightsFilter != LightsFilter.All || order == "lights")
        {
            var maps = currentList.Items.OfType<BeatmapDirectoryItem>().Select(item => item.BeatmapInfo).Where(map => !map.NotDownloaded).ToList();
            int known = maps.Count(map => map.Metadata is not null);
            await Task.Run(() => metadataCache.LoadAsync(maps, done => progress?.Invoke(known + done, maps.Count)));
        }

        if (requestVersion != Volatile.Read(ref filterRequestVersion) || !ReferenceEquals(CurrentList, currentList))
            return;

        FilterMaps(search, order, chromaFilter, lightsFilter);
    }

    public void FilterMaps(string search, string order, bool? chromaFilter = null, LightsFilter lightsFilter = LightsFilter.All)
    {
        if (CurrentList is null)
            return;

        var orderedItems = FilterItems(CurrentList.Items, search, order, chromaFilter, lightsFilter);
        DisplayedList = new BeatmapList(BeatmapList.FoldersFirst(orderedItems), CurrentList.ParentList);
        OnDirectoryChanged?.Invoke();
    }

    /// <summary>
    /// The maps of the whole library that pass the filters, also those in folders. Loads the library if necessary and
    /// leaves the lists of the Beatmaps page as they are.
    /// </summary>
    /// <param name="progress">Called with the number of maps whose metadata is known and of all maps, from any thread.</param>
    public async Task<List<BeatmapInfo>> FindMapsAsync(string search, string order, bool? chromaFilter, LightsFilter lightsFilter, Action<int, int>? progress = null)
    {
        var maps = (await GetLibraryAsync()).GetBeatmaps().ToList();
        int known = maps.Count(map => map.Metadata is not null);
        return await Task.Run(async () =>
        {
            await metadataCache.LoadAsync(maps, done => progress?.Invoke(known + done, maps.Count));
            return FilterItems(maps.Select(map => new BeatmapDirectoryItem(map.Title, map)), search, order, chromaFilter, lightsFilter)
                .Select(item => ((BeatmapDirectoryItem)item).BeatmapInfo)
                .ToList();
        });
    }

    private List<IDirectoryItem> FilterItems(IEnumerable<IDirectoryItem> items, string search, string order, bool? chromaFilter, LightsFilter lightsFilter)
    {
        int minLightsPerMinute = lightsFilter == LightsFilter.NotBoring ? configService.GetSettings().General.MinLightsPerMinute : 0;
        var filteredItems = items.Where(i =>
        {
            if (chromaFilter.HasValue && i is BeatmapDirectoryItem beatmap && beatmap.BeatmapInfo.IsChroma != chromaFilter)
                return false;

            // Maps whose lights are not known, such as missing songs of a playlist, are only in the full list.
            if (lightsFilter != LightsFilter.All && i is BeatmapDirectoryItem { BeatmapInfo.Metadata: var metadata }
                && (metadata is null || metadata.IsBoring(minLightsPerMinute)))
                return false;

            if (search is null || search == string.Empty)
                return true;
            string s = search.ToLower();
            bool filter = i.Name.ToLower().Contains(s);
            if (filter)
                return true;

            switch (i)
            {
                case BeatmapDirectoryItem beatmapDirectoryItem:
                    filter = beatmapDirectoryItem.BeatmapInfo.Artist.ToLower().Contains(s) || beatmapDirectoryItem.BeatmapInfo.Mapper.ToLower().Contains(s);
                    if (filter)
                        return true;
                    break;
            }
            return false;
        });

        return order switch
        {
            "artist" => filteredItems
                .OrderBy(i => i is BeatmapDirectoryItem beatmap ? beatmap.BeatmapInfo.Artist : "ZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZ")
                .ToList(),
            "mapper" => filteredItems
                .OrderBy(i => i is BeatmapDirectoryItem beatmap ? beatmap.BeatmapInfo.Mapper : "ZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZ")
                .ToList(),
            "downloaded" => filteredItems
                .OrderByDescending(i => i is BeatmapDirectoryItem beatmap
                    ? beatmap.BeatmapInfo.FolderCreated
                    : DateTime.MinValue)
                .ToList(),
            // Maps whose lights are not known come last.
            "lights" => filteredItems
                .OrderByDescending(i => i is BeatmapDirectoryItem { BeatmapInfo.Metadata: { } metadata } ? metadata.LightEvents : -1)
                .ThenBy(i => i.Name)
                .ToList(),
            _ => filteredItems.OrderBy(i => i.Name).ToList()
        };
    }

    /// <summary>All maps of the library without lights or with fewer light events per minute than given, the darkest first.</summary>
    /// <param name="progress">Called with the number of checked maps and of all maps, from any thread.</param>
    public async Task<List<BeatmapInfo>> FindBoringMapsAsync(int minLightsPerMinute, Action<int, int> progress, CancellationToken ct)
    {
        var maps = (await GetLibraryAsync()).GetBeatmaps().ToList();
        int known = maps.Count(map => map.Metadata is not null);
        progress(known, maps.Count);
        await Task.Run(() => metadataCache.LoadAsync(maps, done => progress(known + done, maps.Count), ct), ct);
        return maps.Where(map => map.Metadata?.IsBoring(minLightsPerMinute) == true)
            .OrderBy(map => map.Metadata!.LightsPerMinute ?? 0)
            .ThenBy(map => map.Title)
            .ToList();
    }

    /// <summary>The library may not be loaded yet, or the beatmap folder was changed in the settings since.</summary>
    private async Task<BeatmapList> GetLibraryAsync()
    {
        string directory = configService.GetSettings().General.BeatmapDirectory;
        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException("The beatmap directory does not exist.");
        if (MainDirectory is null || !string.Equals(MainDirectory.DirectoryPath, Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)), StringComparison.OrdinalIgnoreCase))
            await RefreshBeatmaps();
        return MainDirectory!;
    }

    /// <summary>Looks for duplicates now, also if the popup after a refresh is switched off.</summary>
    public async Task<List<DuplicateBeatmaps>> FindDuplicatesAsync(CancellationToken ct)
    {
        var library = await GetLibraryAsync();
        return await Task.Run(async () =>
        {
            await hashCache.LoadHashesAsync(library.GetBeatmaps().ToList(), ct);
            return DuplicateBeatmaps.Find(library, CurrentBeatmap?.BeatmapPath);
        }, ct);
    }

    /// <summary>The user has seen the <see cref="Duplicates"/>. They are reported again after the next refresh.</summary>
    public void DismissDuplicates() => Duplicates = null;

    /// <summary>Keeps one copy of each map and moves the others to the recycle bin.</summary>
    /// <param name="progress">Called with the number of finished copies and of all copies.</param>
    public async Task<(int Removed, List<BeatmapInfo> Failed)> RemoveDuplicatesAsync(IEnumerable<DuplicateBeatmaps> duplicates, Action<int, int> progress)
    {
        if (MainDirectory is not { } library)
            return (0, []);

        // Looks again: since the popup opened, a copy may have been deleted or another one started to play.
        var hashes = duplicates.Select(duplicate => duplicate.Hash).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var extra = await Task.Run(() => DuplicateBeatmaps.Find(library, CurrentBeatmap?.BeatmapPath)
            .Where(duplicate => hashes.Contains(duplicate.Hash))
            .SelectMany(duplicate => duplicate.Extra)
            .ToList());
        if (extra.Count == 0)
            return (0, []);
        var failed = await DeleteMapsAsync(extra, count => progress(count, extra.Count));
        return (extra.Count - failed.Count, failed);
    }

    /// <summary>Moves the folders of maps to the recycle bin and takes the maps out of the library.</summary>
    /// <returns>The maps that could not be deleted.</returns>
    public async Task<List<BeatmapInfo>> DeleteMapsAsync(IReadOnlyCollection<BeatmapInfo> maps, Action<int> progress)
    {
        await libraryLock.WaitAsync();
        try
        {
            if (MainDirectory is not { } library)
                return [.. maps];

            // The player keeps the song file open.
            if (CurrentBeatmap is { } current && maps.Any(map => map.BeatmapPath == current.BeatmapPath))
                StopBeatmap();

            var deleted = new List<BeatmapInfo>();
            var failed = new List<BeatmapInfo>();
            await Task.Run(() =>
            {
                foreach (var map in maps)
                {
                    (TryDeleteFolder(library, map) ? deleted : failed).Add(map);
                    progress(deleted.Count + failed.Count);
                }
            });

            library.RemoveMaps(deleted);
            RemoveFromQueue(deleted);
            if (MissingPlaylistSongs is not null)
                MissingPlaylistSongs = library.FindMissingPlaylistSongs(libraryHashed);
            CurrentList?.RefreshPlaylistItems();
            DisplayedList = CurrentList;
            OnDirectoryChanged?.Invoke();
            return failed;
        }
        finally
        {
            libraryLock.Release();
        }
    }

    /// <summary>The library is on a network drive, so deleted maps cannot be restored.</summary>
    public bool DeletesPermanently => MainDirectory is { } library && !RecycleBin.IsAvailable(library.DirectoryPath);

    private bool TryDeleteFolder(BeatmapList library, BeatmapInfo map)
    {
        try
        {
            // Never anything but a map folder inside the library.
            string path = Path.GetFullPath(map.BeatmapPath);
            if (!path.StartsWith(library.DirectoryPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                || !File.Exists(Path.Combine(path, "Info.dat")))
                return !Directory.Exists(path);
            RecycleBin.MoveFolder(path);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning("Could not delete {BeatmapPath}: {Reason}", map.BeatmapPath, ex.Message);
            return false;
        }
    }

    private void RemoveFromQueue(List<BeatmapInfo> deleted)
    {
        // By folder: another copy of the map stays, and after a refresh the queue still has the old objects.
        var paths = deleted.Select(map => map.BeatmapPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (CurrentPlaylist is not { } playlist || !playlist.Any(IsDeleted))
            return;
        int current = CurrentPlaylistIndex;
        int newIndex = current < 0 || IsDeleted(playlist[current]) ? -1 : playlist.Take(current).Count(map => !IsDeleted(map));
        CurrentPlaylist = playlist.Where(map => !IsDeleted(map)).ToList();
        index = newIndex;

        bool IsDeleted(BeatmapInfo map) => paths.Contains(map.BeatmapPath);
    }

    public void InitializeScene(string Environment)
    {
        LoadedEnvironmentName = null;
        var environmentPath = Path.Combine("Environments", $"{Environment}.json");
        if (!File.Exists(environmentPath) && Environment != "DefaultEnvironment")
        {
            logger.LogWarning("Beatmap environment {Environment} was not found; falling back to DefaultEnvironment.", Environment);
            environmentPath = Path.Combine("Environments", "DefaultEnvironment.json");
        }

        if (!File.Exists(environmentPath))
        {
            logger.LogError("Unable to load beatmap environment {Environment}; no matching or default environment file exists.", Environment);
            Scene = new();
            return;
        }

        var json = File.ReadAllText(environmentPath);
        var beatmapScene = JsonConvert.DeserializeObject<List<Lighting.EnvironmentItem>>(json);
        if (beatmapScene is null)
        {
            logger.LogError("Unable to deserialize beatmap environment {Environment} from {EnvironmentPath}.", Environment, environmentPath);
            Scene = new();
            return;
        }

        Scene = beatmapScene.Select(item => item.ToFixture()).ToList();
        LoadedEnvironmentName = Path.GetFileNameWithoutExtension(environmentPath);
        beatmapPlayer.OnBeatmapReachedEnd -= BeatmapPlayer_OnBeatmapReachedEnd;
        beatmapPlayer.OnBeatmapReachedEnd += BeatmapPlayer_OnBeatmapReachedEnd;
    }

    /// <summary>Starts a map again when it ends, instead of the next one of the rotation.</summary>
    public bool RepeatBeatmap { get; set; }

    private async void BeatmapPlayer_OnBeatmapReachedEnd()
    {
        if (RepeatBeatmap && beatmapPlayer.CurrentBeatmap is { } current)
        {
            InitializeScene(current.BeatmapInfo!.EnvironmentName);
            beatmapPlayer.Play(current);
            return;
        }
        await PlayNextBeatmap();
    }

    public void NavigateTo(IDirectoryItem item)
    {
        if (item is BeatmapDirectoryItem)
            return;

        if (item is PlaylistDirectoryItem playlistDirectoryItem)
        {
            if (CurrentList is null)
                return;
            OpenPlaylist(playlistDirectoryItem.Playlist, CurrentList);
        }

        if (item is DirectoryDirectoryItem directoryItem)
        {
            CurrentList = directoryItem.Directory;
            DisplayedList = CurrentList;
            OnDirectoryChanged?.Invoke();
        }
    }

    /// <param name="folder">Where <see cref="NavigateBack"/> leads to.</param>
    public void OpenPlaylist(BeatmapPlaylist playlist, BeatmapList folder)
    {
        CurrentList = new BeatmapList(playlist, folder);
        DisplayedList = CurrentList;
        OnDirectoryChanged?.Invoke();
    }

    public void NavigateBack()
    {
        if (CurrentList?.ParentList is null)
            return;

        CurrentList = CurrentList.ParentList;
        DisplayedList = CurrentList;
        OnDirectoryChanged?.Invoke();
    }

    public void MovePlaylistItem(int fromIndex, int toIndex)
    {
        if (CurrentPlaylist is not { } playlist ||
            fromIndex < 0 || fromIndex >= playlist.Count ||
            toIndex < 0 || toIndex >= playlist.Count ||
            fromIndex == toIndex)
            return;

        BeatmapInfo movedBeatmap = playlist[fromIndex];
        playlist.RemoveAt(fromIndex);
        playlist.Insert(toIndex, movedBeatmap);
        // Follows the position, not the map: the same map can be in the rotation more than once.
        if (index == fromIndex)
            index = toIndex;
        else if (fromIndex < index && index <= toIndex)
            index--;
        else if (toIndex <= index && index < fromIndex)
            index++;
    }

    /// <param name="targetIndex">Position in <see cref="CurrentPlaylist"/>, as the same map can be in it more than once.</param>
    public async Task PlayPlaylistItemAsync(int targetIndex)
    {
        if (CurrentPlaylist is not { } playlist || targetIndex < 0 || targetIndex >= playlist.Count)
            return;

        var beatmapInfo = playlist[targetIndex];
        var difficulty = beatmapInfo.Difficulties?.FirstOrDefault();
        if (difficulty is null)
        {
            logger.LogWarning("Cannot play beatmap {BeatmapTitle} from the rotation because it has no difficulties.", beatmapInfo.Title);
            return;
        }

        var parsedDifficulty = await difficulty.Parse();
        if (parsedDifficulty is null)
        {
            logger.LogWarning("Could not parse a difficulty for beatmap {BeatmapTitle} from the rotation.", beatmapInfo.Title);
            return;
        }

        // The rotation may have been changed while the map was parsed.
        if (!ReferenceEquals(CurrentPlaylist, playlist))
            return;
        if (targetIndex >= playlist.Count || !ReferenceEquals(playlist[targetIndex], beatmapInfo))
            targetIndex = playlist.FindIndex(map => ReferenceEquals(map, beatmapInfo));
        if (targetIndex < 0)
            return;

        InitializeScene(beatmapInfo.EnvironmentName);
        beatmapPlayer.Play(parsedDifficulty);
        index = targetIndex;
    }

    public void PlayBeatmap(Difficulty beatmap)
    {
        InitializeScene(beatmap.BeatmapInfo.EnvironmentName);
        beatmapPlayer.Play(beatmap);
        CurrentPlaylist = new();
        foreach (var item in DisplayedList?.Items ?? [])
        {
            if (item is BeatmapDirectoryItem beatmapDirectoryItem)
            {
                CurrentPlaylist.Add(beatmapDirectoryItem.BeatmapInfo);
            }
        }
        // The chosen copy first: the library can hold the same map in two folders.
        index = CurrentPlaylist.FindIndex(i => ReferenceEquals(i, beatmap.BeatmapInfo));
        if (index < 0)
            index = CurrentPlaylist.FindIndex(i => IsSameMap(beatmap.BeatmapInfo, i));
    }

    public async Task PlayNextBeatmap()
    {
        if (CurrentPlaylist is not { Count: > 0 })
        {
            StopBeatmap();
            return;
        }
        index = (index + 1) % CurrentPlaylist.Count();
        var info = CurrentPlaylist[index];
        var diff = await info.Difficulties?[0].Parse();
        if (diff is null)
        {
            StopBeatmap();
            return;
        }
        InitializeScene(info.EnvironmentName);
        beatmapPlayer.Play(diff);
    }

    public async Task PlayPrevBeatmap()
    {
        if (CurrentPlaylist is not { Count: > 0 })
        {
            StopBeatmap();
            return;
        }
        // From the first map (or one that is not in the queue) to the last, like next wraps to the first.
        index = index <= 0 ? CurrentPlaylist.Count - 1 : index - 1;
        var info = CurrentPlaylist[index];
        var diff = await info.Difficulties?[0].Parse();
        if (diff is null)
        {
            StopBeatmap();
            return;
        }
        InitializeScene(info.EnvironmentName);
        beatmapPlayer.Play(diff);
    }

    public void PauseBeatmap()
    {
        // Pause() toggles and the player changes state asynchronously, so decide from the state before.
        bool pausing = !beatmapPlayer.IsPaused;
        beatmapPlayer.Pause();
        OnBeatmapPauseChanged?.Invoke(pausing);
        if (pausing)
        {
            StopLoop();
            return;
        }
        StartLoop();
    }

    public void StopBeatmap()
    {
        beatmapPlayer.Stop();
        CurrentPlaylist = null;
        StopLoop();
    }

    private void StartLoop()
    {
        int version = Interlocked.Increment(ref loopVersion);
        Task.Run(() => Loop(version));
    }

    private void StopLoop() => Interlocked.Increment(ref loopVersion);

    private void Loop(int version)
    {
        while (version == Volatile.Read(ref loopVersion))
        {
            RenderFixtures();
            Thread.Sleep(1000 / targetFPS);
        }
    }

    public void RenderFixtures()
    {
        foreach (var fixture in Scene)
        {
            fixture.Render();
        }
    }
}
