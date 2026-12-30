using BeatLED_Remastered.Components.Elements.BeatmapPage;
using BeatLED_Remastered.Data;
using BeatLED_Remastered.Services;
using BeatmapPlayer.Beatsaber;
using System.Diagnostics;

namespace BeatmapTinder.Services;

/// <summary>Which maps of the feed are shown, by what was decided about them.</summary>
public enum ChoiceFilter { Undecided, Included, Excluded, All }

/// <summary>The filters of BeatLED's Beatmaps page. The defaults are the maps the models are trained with.</summary>
public sealed record FeedFilter
{
    public const string RandomOrder = BeatmapSearch.RandomOrder;

    public string Search { get; init; } = "";
    public string Order { get; init; } = RandomOrder;
    public ChromaFilter Chroma { get; init; } = ChromaFilter.Only;
    public LightsFilter Lights { get; init; } = LightsFilter.NotBoring;
    public ChoiceFilter Choice { get; init; } = ChoiceFilter.Undecided;
}

/// <summary>The maps to swipe through, one after the other. The current one plays until the user moves on.</summary>
public sealed class SwipeFeed : IDisposable
{
    /// <summary>Maps that are read ahead, so the next one starts without waiting for the network drive.</summary>
    private const int ReadAhead = 4;
    /// <summary>Number of values in <see cref="LightCurve"/>.</summary>
    public const int CurveLength = 240;

    private readonly BeatmapService beatmaps;
    private readonly BeatmapFinder finder;
    private readonly TrainingStore store;
    private readonly PartDetection detection;
    private readonly ILogger<SwipeFeed> logger;
    private readonly SemaphoreSlim playing = new(1, 1);
    private readonly Dictionary<BeatmapInfo, Preparation> prepared = new(ReferenceEqualityComparer.Instance);
    private bool isReadingAhead;
    /// <summary>Maps on which the user set markers before the detection was done.</summary>
    private readonly HashSet<BeatmapInfo> markedEarly = new(ReferenceEqualityComparer.Instance);
    private readonly Stack<BeatmapInfo> decided = new();

    /// <summary>The maps found so far. Replaced and never changed, as the page and the search use it at the same time.</summary>
    private BeatmapInfo[] maps = [];
    /// <summary>Held while <see cref="maps"/> or <see cref="Index"/> change.</summary>
    private readonly Lock feedLock = new();
    /// <summary>Released when the user goes to another map.</summary>
    private readonly SemaphoreSlim moved = new(0);
    private CancellationTokenSource? search;
    private long reportedAt;
    private int version;
    private long startedAt;
    private bool isPositionKnown;

    private sealed record PreparedMap(Difficulty Difficulty, float[] Curve, LoadedSong Song);

    private sealed record Preparation(Task<PreparedMap?> Task, CancellationTokenSource Stop);

    public SwipeFeed(BeatmapService beatmaps, BeatmapFinder finder, TrainingStore store, PartDetection detection, ILogger<SwipeFeed> logger)
    {
        this.beatmaps = beatmaps;
        this.finder = finder;
        this.store = store;
        this.detection = detection;
        this.logger = logger;
        beatmaps.RepeatBeatmap = true;
        beatmaps.LogsEvents = false;
        beatmaps.OnBeatmapStartedPlaying += PlaybackStarted;
        detection.Found += PartsFound;
    }

    /// <summary>Anything but the position changed. Raised on any thread.</summary>
    public event Action? Changed;

    public FeedFilter Filter { get; private set; } = new();
    public bool IsLoaded { get; private set; }
    /// <summary>The first map of the feed is not found yet.</summary>
    public bool IsLoading { get; private set; }
    /// <summary>All maps that fit are found. Until then there may be more after the last one.</summary>
    public bool IsComplete { get; private set; }
    /// <summary>How many maps were looked at, while the user waits for the next one that fits.</summary>
    public (int Done, int Total)? Progress { get; private set; }
    /// <summary>Something did not work, in words for the user.</summary>
    public string? Problem { get; private set; }

    /// <summary>Maps found so far.</summary>
    public int Count => maps.Length;
    /// <summary>Position in the feed. <see cref="Count"/> after the last map, also while the next one is searched.</summary>
    public int Index { get; private set; }
    public BeatmapInfo? Current => maps is var found && Index is var index && index < found.Length ? found[index] : null;
    /// <summary>Of the whole library, whatever the filters show.</summary>
    public int IncludedCount { get; private set; }
    public int ExcludedCount { get; private set; }
    public bool CanUndo => decided.Count > 0;

    public TrainingChoice? Choice => Current is { } map ? store.Find(map)?.Choice : null;
    /// <summary>Those of the user, otherwise the detected ones.</summary>
    public IReadOnlyList<TrainingMarker> Markers => Current is not { } map ? []
        : store.Find(map) is { MarkersFrom: not null } stored ? stored.Markers : detection.Get(map) ?? [];
    /// <summary>Null as long as nobody has looked for build-ups and drops.</summary>
    public MarkerOrigin? MarkersFrom => Current is not { } map ? null
        : store.Find(map)?.MarkersFrom ?? (detection.Get(map) is null ? null : MarkerOrigin.Detection);
    /// <summary>The maps after this one, as far as they are known.</summary>
    public IEnumerable<BeatmapInfo> Upcoming => maps.Skip(Index + 1).Take(ReadAhead);
    /// <summary>How many lights go on in each part of the song, 0 to 1. Null until the map is read.</summary>
    public float[]? LightCurve { get; private set; }

    #region Playback

    /// <summary>The song that is heard is the one that is shown.</summary>
    public bool IsLive => Current is { } map && ReferenceEquals(beatmaps.CurrentBeatmap, map);
    public bool IsPaused => beatmaps.IsPaused;

    public long DurationMs => IsLive && beatmaps.Duration is > 0 and var length
        ? length
        : (long)((Current?.Metadata?.SongSeconds ?? 0) * 1000);

    public long PositionMs
    {
        get
        {
            if (!IsLive)
                return 0;
            long time = beatmaps.CurrentTime;
            // The player reports the time of the last song until it hears from the new one.
            if (!isPositionKnown)
            {
                var elapsed = Stopwatch.GetElapsedTime(Volatile.Read(ref startedAt));
                if (elapsed.TotalSeconds < 1.5 && (time < 0 || time > elapsed.TotalMilliseconds + 100))
                    return 0;
                isPositionKnown = true;
            }
            return Math.Clamp(time, 0, Math.Max(DurationMs, 0));
        }
    }

    private void PlaybackStarted()
    {
        Volatile.Write(ref startedAt, Stopwatch.GetTimestamp());
        isPositionKnown = false;
    }

    public async Task TogglePauseAsync()
    {
        if (!IsLive || !beatmaps.BeatmapActive)
            return;
        bool paused = !IsPaused;
        beatmaps.PauseBeatmap();
        // The player takes a moment to change its state.
        for (int i = 0; i < 25 && IsPaused != paused; i++)
            await Task.Delay(20);
        Changed?.Invoke();
    }

    public void Seek(long positionMs)
    {
        if (!IsLive || !beatmaps.BeatmapActive)
            return;
        // Not to the very end, or the song would just start again.
        beatmaps.CurrentTime = Math.Clamp(positionMs, 0, Math.Max(DurationMs - 500, 0));
        isPositionKnown = true;
    }

    #endregion

    #region Feed

    /// <summary>Starts a new feed. Returns when its first map is found, and goes on looking for a few more.</summary>
    public async Task LoadAsync(FeedFilter filter)
    {
        var stop = new CancellationTokenSource();
        Interlocked.Exchange(ref search, stop)?.Cancel();
        Filter = filter;
        lock (feedLock)
        {
            maps = [];
            Index = 0;
        }
        IsLoading = true;
        IsComplete = false;
        Progress = null;
        Problem = null;
        Changed?.Invoke();

        var firstFound = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = Task.Run(() => SearchAsync(filter, firstFound, stop.Token));
        await firstFound.Task;
    }

    private async Task SearchAsync(FeedFilter filter, TaskCompletionSource firstFound, CancellationToken ct)
    {
        try
        {
            if (!IsLoaded)
                await store.LoadAsync();
            (IncludedCount, ExcludedCount) = store.Count();
            // Undo goes back in this feed only.
            decided.Clear();
            IsLoaded = true;

            var found = finder.FindAsync(new()
            {
                Text = filter.Search,
                Order = filter.Order,
                Chroma = BeatmapFilters.IsChroma(filter.Chroma),
                Lights = filter.Lights,
                Folder = folder => filter.Choice switch
                {
                    ChoiceFilter.Undecided => store.Find(folder)?.Choice is null,
                    ChoiceFilter.Included => store.Find(folder)?.Choice == TrainingChoice.Include,
                    ChoiceFilter.Excluded => store.Find(folder)?.Choice == TrainingChoice.Exclude,
                    _ => true
                }
            }, (done, total) => ReportProgress(done, total, ct), ct);
            await foreach (var map in found)
            {
                bool isAwaited;
                lock (feedLock)
                {
                    if (ct.IsCancellationRequested)
                        return;
                    isAwaited = Index == maps.Length;
                    maps = [.. maps, map];
                }
                Progress = null;
                IsLoading = false;
                if (isAwaited)
                    GoTo(Index);
                else
                    PrepareNext();
                firstFound.TrySetResult();
                Changed?.Invoke();

                // Nothing more is read until the user gets closer to the end.
                while (maps.Length - Index > ReadAhead)
                    await moved.WaitAsync(ct);
            }
            ct.ThrowIfCancellationRequested();
            IsComplete = true;
            if (Current is null)
                GoTo(Index);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Another feed was started.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "The maps could not be loaded.");
            if (!ct.IsCancellationRequested)
            {
                IsComplete = true;
                Problem = ex is DirectoryNotFoundException
                    ? "The beatmap folder was not found. Check it in the settings of BeatLED."
                    : $"The maps could not be loaded: {ex.Message}";
            }
        }
        finally
        {
            firstFound.TrySetResult();
            if (!ct.IsCancellationRequested)
            {
                IsLoading = false;
                Progress = null;
                Changed?.Invoke();
            }
        }
    }

    /// <summary>Only of interest while the user waits. Comes from several threads and for each map.</summary>
    private void ReportProgress(int done, int total, CancellationToken ct)
    {
        if (ct.IsCancellationRequested || Current is not null)
            return;
        long now = Environment.TickCount64;
        long last = Interlocked.Read(ref reportedAt);
        if (now - last < 200 || Interlocked.CompareExchange(ref reportedAt, now, last) != last)
            return;
        Progress = (done, total);
        Changed?.Invoke();
    }

    public void Next() => GoTo(Index + 1);

    public void Previous() => GoTo(Index - 1);

    /// <summary>Stores the choice for the current map and goes on to the next one.</summary>
    public async Task DecideAsync(TrainingChoice choice)
    {
        if (Current is not { } map || IsLoading || !await SetChoiceAsync(map, choice))
            return;
        decided.Push(map);
        if (ReferenceEquals(Current, map))
            Next();
    }

    /// <summary>Goes back to the map decided last and takes the decision back.</summary>
    public async Task UndoAsync()
    {
        if (IsLoading || !decided.TryPeek(out var map) || !await SetChoiceAsync(map, null))
            return;
        decided.Pop();
        GoTo(Array.FindIndex(maps, other => ReferenceEquals(other, map)));
    }

    private async Task<bool> SetChoiceAsync(BeatmapInfo map, TrainingChoice? choice)
    {
        var old = store.Find(map)?.Choice;
        if (!await ChangeAsync(map, stored =>
            {
                stored.Choice = choice;
                if (stored.MarkersFrom == MarkerOrigin.User)
                    return;
                // Detected ones count once the user takes the map with them.
                var detected = choice == TrainingChoice.Include ? detection.Get(map) : null;
                if (detected is null && choice == TrainingChoice.Include)
                    return;
                stored.Markers = [.. (detected ?? []).Select(TrainingStore.Copy)];
                stored.MarkersFrom = detected is null ? null : MarkerOrigin.Detection;
            }))
            return false;
        IncludedCount += (choice == TrainingChoice.Include ? 1 : 0) - (old == TrainingChoice.Include ? 1 : 0);
        ExcludedCount += (choice == TrainingChoice.Exclude ? 1 : 0) - (old == TrainingChoice.Exclude ? 1 : 0);
        return true;
    }

    private async Task<bool> ChangeAsync(BeatmapInfo map, Action<TrainingMap> change)
    {
        try
        {
            await store.ChangeAsync(map, change);
            Problem = null;
            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "A decision could not be stored.");
            Problem = $"Not saved: {ex.Message}";
            return false;
        }
        finally
        {
            Changed?.Invoke();
        }
    }

    private void GoTo(int index)
    {
        BeatmapInfo? map;
        int request;
        lock (feedLock)
        {
            Index = Math.Clamp(index, 0, maps.Length);
            map = Current;
            LightCurve = null;
            request = Interlocked.Increment(ref version);
        }
        if (moved.CurrentCount == 0)
            moved.Release();
        Changed?.Invoke();
        _ = PlayAsync(map, request);
    }

    private async Task PlayAsync(BeatmapInfo? map, int request)
    {
        try
        {
            ForgetOthers();
            var preparation = map is null ? null : PrepareAsync(map);
            if (preparation is { IsCompleted: false } && beatmaps.CurrentBeatmap is not null)
            {
                // Rather silence than the last song with the new map.
                await playing.WaitAsync();
                try
                {
                    if (request == Volatile.Read(ref version) && !IsLive)
                        await Task.Run(beatmaps.StopBeatmap);
                }
                finally
                {
                    playing.Release();
                }
                Changed?.Invoke();
            }
            var ready = preparation is null ? null : await preparation;
            await playing.WaitAsync();
            try
            {
                // The user may have moved on meanwhile.
                if (request != Volatile.Read(ref version))
                    return;
                if (ready is null)
                {
                    await Task.Run(beatmaps.StopBeatmap);
                    if (map is not null)
                        Problem = "This map cannot be read, so it does not play.";
                }
                else if (!ReferenceEquals(beatmaps.CurrentBeatmap, map) || !beatmaps.IsPlaying)
                {
                    await Task.Run(() => beatmaps.PlayBeatmap(ready.Difficulty, ready.Song));
                }
                LightCurve = ready?.Curve;
            }
            finally
            {
                playing.Release();
            }
            Changed?.Invoke();
            PrepareNext();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "The map could not be played.");
            Problem = $"The map could not be played: {ex.Message}";
            Changed?.Invoke();
        }
    }

    /// <summary>Reads the maps after the current one and forgets the others, as a map with its song can take many megabytes.</summary>
    private void PrepareNext()
    {
        ForgetOthers();
        DetectParts();
        _ = ReadAheadAsync();
    }

    private void ForgetOthers()
    {
        var near = maps.Skip(Index - 1).Take(ReadAhead + 2).ToHashSet<BeatmapInfo>(ReferenceEqualityComparer.Instance);
        lock (prepared)
        {
            foreach (var (map, old) in prepared.Where(entry => !near.Contains(entry.Key)).ToList())
            {
                prepared.Remove(map);
                old.Stop.Cancel();
            }
        }
    }

    /// <summary>One map at a time, the nearest first, so they do not slow down the one that is awaited.</summary>
    private async Task ReadAheadAsync()
    {
        while (true)
        {
            Task<PreparedMap?> reading;
            lock (prepared)
            {
                if (isReadingAhead || Upcoming.FirstOrDefault(map => !prepared.ContainsKey(map)) is not { } next)
                    return;
                isReadingAhead = true;
                reading = PrepareAsync(next);
            }
            await reading;
            lock (prepared)
                isReadingAhead = false;
            DetectParts();
        }
    }

    private Task<PreparedMap?> PrepareAsync(BeatmapInfo map)
    {
        lock (prepared)
        {
            if (!prepared.TryGetValue(map, out var preparation))
            {
                var stop = new CancellationTokenSource();
                prepared[map] = preparation = new(Task.Run(() => ReadAsync(map, stop.Token)), stop);
            }
            return preparation.Task;
        }
    }

    /// <summary>Reads the song and the difficulty with the most lights, the one the filters and the training look at, too.</summary>
    private async Task<PreparedMap?> ReadAsync(BeatmapInfo map, CancellationToken ct)
    {
        try
        {
            var song = LoadedSong.ReadAsync(map.AudioFilePath, ct);
            var best = await ReadBestDifficultyAsync(map, ct);
            var loaded = await song;
            return best is null ? null : new(best, GetCurve(best, map.Metadata?.SongSeconds), loaded);
        }
        catch (OperationCanceledException)
        {
            return null; // The user is somewhere else by now.
        }
        catch (Exception ex)
        {
            logger.LogWarning("{BeatmapPath} could not be read: {Reason}", map.BeatmapPath, ex.Message);
            return null;
        }
    }

    private static async Task<Difficulty?> ReadBestDifficultyAsync(BeatmapInfo map, CancellationToken ct)
    {
        Difficulty? best = null;
        int most = -1;
        // The largest file mostly has the most lights, and how many there are is known. So one file is often enough.
        var sizes = (map.Files ?? []).ToLookup(file => file.Name, file => file.Length, StringComparer.OrdinalIgnoreCase);
        foreach (var difficulty in (map.Difficulties ?? []).OrderByDescending(difficulty => sizes[Path.GetFileName(difficulty.DifficultyPath)].FirstOrDefault()))
        {
            ct.ThrowIfCancellationRequested();
            // A copy, so the events do not stay in memory with the library.
            var read = await new Difficulty
            {
                Name = difficulty.Name,
                DifficultyPath = difficulty.DifficultyPath,
                LightShowFilePath = difficulty.LightShowFilePath,
                Requirements = difficulty.Requirements,
                BeatmapInfo = map
            }.Parse();
            if (read?.BeatmapLightEvents is null)
                continue;
            int lights = read.BeatmapLightEvents.Count(lightEvent => lightEvent.SwitchesLightOn);
            if (lights > most)
                (best, most) = (read, lights);
            if (most >= map.Metadata?.LightEvents)
                break;
        }
        return best;
    }

    private static float[] GetCurve(Difficulty difficulty, double? songSeconds)
    {
        var times = difficulty.BeatmapLightEvents.Where(lightEvent => lightEvent.SwitchesLightOn).Select(lightEvent => lightEvent.Time).ToList();
        var curve = new float[CurveLength];
        double length = songSeconds * 1000 ?? times.DefaultIfEmpty().Max();
        if (length <= 0)
            return curve;
        foreach (long time in times)
        {
            int part = (int)(time / length * CurveLength);
            if (part >= 0 && part < CurveLength)
                curve[part]++;
        }
        // Some maps have a moment with hundreds of events, next to which everything else would look flat.
        float top = Math.Max(curve.Order().ElementAt(CurveLength * 97 / 100), 1);
        return [.. curve.Select(count => MathF.Sqrt(Math.Min(count / top, 1)))];
    }

    #endregion

    #region Markers

    /// <summary>Looks for build-ups and drops in the current map and those after it, as far as they are read.</summary>
    private void DetectParts()
    {
        var ready = new List<(BeatmapInfo, LoadedSong)>();
        lock (prepared)
        {
            foreach (var map in maps.Skip(Index).Take(ReadAhead + 1))
            {
                if ((store.Find(map)?.MarkersFrom is null || markedEarly.Contains(map))
                    && prepared.TryGetValue(map, out var preparation) && preparation.Task is { IsCompletedSuccessfully: true, Result: { } result })
                    ready.Add((map, result.Song));
            }
        }
        detection.Request(ready);
    }

    private void PartsFound(BeatmapInfo map)
    {
        bool isMarked;
        lock (prepared)
            isMarked = markedEarly.Remove(map);
        if (isMarked)
            _ = AddDetectedAsync(map);
        else if (ReferenceEquals(Current, map))
            Changed?.Invoke();
    }

    /// <summary>Adds what the user has not marked already.</summary>
    private Task AddDetectedAsync(BeatmapInfo map) => ChangeAsync(map, stored =>
    {
        const long same = 4000;
        var missing = (detection.Get(map) ?? []).Where(part => !stored.Markers.Any(marker => marker.Kind == part.Kind
            && marker.StartMs <= (part.EndMs ?? part.StartMs) + same && (marker.EndMs ?? marker.StartMs) >= part.StartMs - same)).ToList();
        stored.Markers.AddRange(missing.Select(TrainingStore.Copy));
    });

    /// <summary>From the first change on, all markers of the map are the user's.</summary>
    private Task EditAsync(BeatmapInfo map, Action<TrainingMap> edit) => ChangeAsync(map, stored =>
    {
        if (stored.MarkersFrom is null)
        {
            var detected = detection.Get(map);
            if (detected is null)
            {
                lock (prepared)
                    markedEarly.Add(map);
            }
            stored.Markers = [.. (detected ?? []).Select(TrainingStore.Copy)];
        }
        stored.MarkersFrom = MarkerOrigin.User;
        edit(stored);
    });

    private Task MarkAsync(Action<TrainingMap, long> mark)
    {
        if (!IsLive || IsLoading || Current is not { } map)
            return Task.CompletedTask;
        long now = PositionMs;
        return EditAsync(map, stored => mark(stored, now));
    }

    /// <summary>The build-up that has no end yet. A new start or a drop belongs to it.</summary>
    private static TrainingMarker? FindOpenBuildUp(TrainingMap map) =>
        map.Markers.FirstOrDefault(marker => marker is { Kind: TrainingMarkerKind.BuildUp, EndMs: null });

    /// <summary>A build-up starts now. One that has no end yet is moved here instead.</summary>
    public Task MarkBuildUpAsync() => MarkAsync((map, now) =>
    {
        if (FindOpenBuildUp(map) is { } open)
            open.StartMs = now;
        else
            map.Markers.Add(new() { Kind = TrainingMarkerKind.BuildUp, StartMs = now });
    });

    /// <summary>The drop is now, which ends the build-up before it.</summary>
    public Task MarkDropAsync() => MarkAsync((map, now) =>
    {
        if (FindOpenBuildUp(map) is { } open && open.StartMs < now)
            open.EndMs = now;
        map.Markers.Add(new() { Kind = TrainingMarkerKind.Drop, StartMs = now });
    });

    /// <summary>The part that started last and has no end yet ends now.</summary>
    public Task MarkEndAsync() => MarkAsync((map, now) =>
    {
        if (map.Markers.Where(marker => marker.StartMs < now).MaxBy(marker => marker.StartMs) is { EndMs: null } last)
            last.EndMs = now;
    });

    public Task DeleteMarkerAsync(Guid id) => Current is { } map
        ? EditAsync(map, stored => stored.Markers.RemoveAll(marker => marker.Id == id))
        : Task.CompletedTask;

    /// <summary>Moves the start or the end of a marker. They never cross. A drop and the end of the build-up before it stay together.</summary>
    public Task MoveMarkerAsync(Guid id, bool isEnd, long positionMs)
    {
        if (Current is not { } map)
            return Task.CompletedTask;
        long length = DurationMs > 0 ? DurationMs : long.MaxValue;
        return EditAsync(map, stored =>
        {
            if (stored.Markers.Find(marker => marker.Id == id) is not { } marker)
                return;
            const int shortest = 100;
            var buildUp = marker is { Kind: TrainingMarkerKind.Drop } && !isEnd
                ? stored.Markers.Find(other => other.Kind == TrainingMarkerKind.BuildUp && other.EndMs == marker.StartMs) : null;
            var drop = marker is { Kind: TrainingMarkerKind.BuildUp, EndMs: { } end } && isEnd
                ? stored.Markers.Find(other => other.Kind == TrainingMarkerKind.Drop && other.StartMs == end) : null;
            long earliest = buildUp is null ? 0 : buildUp.StartMs + shortest;
            if (isEnd && marker.EndMs is not null)
            {
                long latest = Math.Max((drop?.EndMs ?? length + shortest) - shortest, 0);
                marker.EndMs = Math.Clamp(positionMs, Math.Min(marker.StartMs + shortest, latest), latest);
                drop?.StartMs = marker.EndMs.Value;
            }
            else if (!isEnd)
            {
                long latest = Math.Max((marker.EndMs ?? length) - shortest, 0);
                marker.StartMs = Math.Clamp(positionMs, Math.Min(earliest, latest), latest);
                buildUp?.EndMs = marker.StartMs;
            }
        });
    }

    #endregion

    public void Dispose()
    {
        search?.Cancel();
        beatmaps.OnBeatmapStartedPlaying -= PlaybackStarted;
        detection.Found -= PartsFound;
    }
}
