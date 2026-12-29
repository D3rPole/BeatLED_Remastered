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
    public const string RandomOrder = "random";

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
    private const int ReadAhead = 3;
    /// <summary>Number of values in <see cref="LightCurve"/>.</summary>
    public const int CurveLength = 240;

    private readonly BeatmapService beatmaps;
    private readonly TrainingStore store;
    private readonly ILogger<SwipeFeed> logger;
    private readonly SemaphoreSlim playing = new(1, 1);
    private readonly Dictionary<BeatmapInfo, Task<PreparedMap?>> prepared = new(ReferenceEqualityComparer.Instance);
    private readonly Stack<BeatmapInfo> decided = new();

    private List<BeatmapInfo> maps = [];
    private int version, loadVersion;
    private long startedAt;
    private bool isPositionKnown;

    private sealed record PreparedMap(Difficulty Difficulty, float[] Curve);

    public SwipeFeed(BeatmapService beatmaps, TrainingStore store, ILogger<SwipeFeed> logger)
    {
        this.beatmaps = beatmaps;
        this.store = store;
        this.logger = logger;
        beatmaps.RepeatBeatmap = true;
        beatmaps.OnBeatmapStartedPlaying += PlaybackStarted;
    }

    /// <summary>Anything but the position changed. Raised on any thread.</summary>
    public event Action? Changed;

    public FeedFilter Filter { get; private set; } = new();
    public bool IsLoaded { get; private set; }
    public bool IsLoading { get; private set; }
    /// <summary>Set while maps are read that are not in the database yet.</summary>
    public (int Done, int Total)? Progress { get; private set; }
    /// <summary>Something did not work, in words for the user.</summary>
    public string? Problem { get; private set; }

    public int Count => maps.Count;
    /// <summary>Position in the feed. <see cref="Count"/> after the last map.</summary>
    public int Index { get; private set; }
    public BeatmapInfo? Current => Index >= 0 && Index < maps.Count ? maps[Index] : null;
    public int IncludedCount { get; private set; }
    public int ExcludedCount { get; private set; }
    public bool CanUndo => decided.Count > 0;

    public TrainingChoice? Choice => Current is { } map ? store.Find(map)?.Choice : null;
    public IReadOnlyList<TrainingMarker> Markers => Current is { } map ? store.Find(map)?.Markers ?? [] : [];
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

    public async Task LoadAsync(FeedFilter filter)
    {
        int request = Interlocked.Increment(ref loadVersion);
        Filter = filter;
        IsLoading = true;
        Problem = null;
        Changed?.Invoke();
        try
        {
            if (!IsLoaded)
                await store.LoadAsync();
            var found = await beatmaps.FindMapsAsync(filter.Search, filter.Order, BeatmapFilters.IsChroma(filter.Chroma), filter.Lights, (done, total) =>
            {
                // Comes from several threads for each map.
                if (request != Volatile.Read(ref loadVersion) || (done % 20 != 0 && done != total))
                    return;
                Progress = (done, total);
                Changed?.Invoke();
            });
            if (request != Volatile.Read(ref loadVersion))
                return;

            IncludedCount = found.Count(map => store.Find(map)?.Choice == TrainingChoice.Include);
            ExcludedCount = found.Count(map => store.Find(map)?.Choice == TrainingChoice.Exclude);
            maps = found.Where(map => filter.Choice switch
            {
                ChoiceFilter.Undecided => store.Find(map)?.Choice is null,
                ChoiceFilter.Included => store.Find(map)?.Choice == TrainingChoice.Include,
                ChoiceFilter.Excluded => store.Find(map)?.Choice == TrainingChoice.Exclude,
                _ => true
            }).ToList();
            if (filter.Order == FeedFilter.RandomOrder)
                Random.Shared.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(maps));
            // Undo goes back in this feed only.
            decided.Clear();
            IsLoaded = true;
            GoTo(0);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "The maps could not be loaded.");
            if (request == Volatile.Read(ref loadVersion))
                Problem = ex is DirectoryNotFoundException
                    ? "The beatmap folder was not found. Check it in the settings of BeatLED."
                    : $"The maps could not be loaded: {ex.Message}";
        }
        finally
        {
            if (request == Volatile.Read(ref loadVersion))
            {
                IsLoading = false;
                Progress = null;
                Changed?.Invoke();
            }
        }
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
        GoTo(maps.IndexOf(map));
    }

    private async Task<bool> SetChoiceAsync(BeatmapInfo map, TrainingChoice? choice)
    {
        var old = store.Find(map)?.Choice;
        if (!await ChangeAsync(map, stored => stored.Choice = choice))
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
        Index = Math.Clamp(index, 0, maps.Count);
        LightCurve = null;
        int request = Interlocked.Increment(ref version);
        Changed?.Invoke();
        _ = PlayAsync(Current, request);
    }

    private async Task PlayAsync(BeatmapInfo? map, int request)
    {
        try
        {
            var ready = map is null ? null : await PrepareAsync(map);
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
                    await Task.Run(() => beatmaps.PlayBeatmap(ready.Difficulty));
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

    /// <summary>Reads the maps after the current one and forgets the others, as the events of a map can take many megabytes.</summary>
    private void PrepareNext()
    {
        var near = maps.Skip(Index - 1).Take(ReadAhead + 2).ToHashSet<BeatmapInfo>(ReferenceEqualityComparer.Instance);
        lock (prepared)
        {
            foreach (var old in prepared.Keys.Where(map => !near.Contains(map)).ToList())
                prepared.Remove(old);
        }
        foreach (var map in maps.Skip(Index + 1).Take(ReadAhead))
            _ = PrepareAsync(map);
    }

    private Task<PreparedMap?> PrepareAsync(BeatmapInfo map)
    {
        lock (prepared)
        {
            if (!prepared.TryGetValue(map, out var task))
                prepared[map] = task = Task.Run(() => ReadAsync(map));
            return task;
        }
    }

    /// <summary>Reads the difficulty with the most lights, the one the filters and the training look at, too.</summary>
    private async Task<PreparedMap?> ReadAsync(BeatmapInfo map)
    {
        try
        {
            // Copies, so the events do not stay in memory with the library.
            var read = await Task.WhenAll((map.Difficulties ?? []).Select(difficulty => Task.Run(() => new Difficulty
            {
                Name = difficulty.Name,
                DifficultyPath = difficulty.DifficultyPath,
                LightShowFilePath = difficulty.LightShowFilePath,
                Requirements = difficulty.Requirements,
                BeatmapInfo = map
            }.Parse())));
            var best = read.Where(difficulty => difficulty?.BeatmapLightEvents is not null)
                .MaxBy(difficulty => difficulty.BeatmapLightEvents.Count(lightEvent => lightEvent.SwitchesLightOn));
            return best is null ? null : new(best, GetCurve(best, map.Metadata?.SongSeconds));
        }
        catch (Exception ex)
        {
            logger.LogWarning("{BeatmapPath} could not be read: {Reason}", map.BeatmapPath, ex.Message);
            return null;
        }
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

    private Task MarkAsync(Action<TrainingMap, long> mark)
    {
        if (!IsLive || IsLoading || Current is not { } map)
            return Task.CompletedTask;
        long now = PositionMs;
        return ChangeAsync(map, stored => mark(stored, now));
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
        ? ChangeAsync(map, stored => stored.Markers.RemoveAll(marker => marker.Id == id))
        : Task.CompletedTask;

    /// <summary>Moves the start or the end of a marker. They never cross.</summary>
    public Task MoveMarkerAsync(Guid id, bool isEnd, long positionMs)
    {
        if (Current is not { } map)
            return Task.CompletedTask;
        long length = DurationMs > 0 ? DurationMs : long.MaxValue;
        return ChangeAsync(map, stored =>
        {
            if (stored.Markers.Find(marker => marker.Id == id) is not { } marker)
                return;
            const int shortest = 100;
            if (isEnd && marker.EndMs is not null)
                marker.EndMs = Math.Clamp(positionMs, Math.Min(marker.StartMs + shortest, length), length);
            else if (!isEnd)
                marker.StartMs = Math.Clamp(positionMs, 0, Math.Max((marker.EndMs ?? length) - shortest, 0));
        });
    }

    #endregion

    public void Dispose() => beatmaps.OnBeatmapStartedPlaying -= PlaybackStarted;
}
