using System.Net;
using System.Net.Sockets;
using BeatmapPlayer.Beatsaber;

namespace BeatLED_Remastered.Services;

public enum BeatmapDownloadState { Waiting, Downloading, Done, Failed }

/// <summary>One map in the <see cref="BeatmapDownloadQueue"/>. Only the queue changes it.</summary>
public sealed class BeatmapDownload
{
    /// <summary>BeatSaver id. Empty until it is known.</summary>
    public string Key { get; internal set; } = "";
    /// <summary>Hash of the wanted version. Empty for the latest one.</summary>
    public string Hash { get; internal set; } = "";
    public string Title { get; internal set; } = "";
    public BeatmapDownloadState State { get; internal set; }
    public BeatmapDownloadProgress Progress { get; internal set; }
    /// <summary>Why it failed.</summary>
    public string? Error { get; internal set; }

    /// <summary>Share that is finished, 0..1.</summary>
    public double Fraction => State switch
    {
        BeatmapDownloadState.Done or BeatmapDownloadState.Failed => 1,
        BeatmapDownloadState.Downloading when Progress.TotalBytes is > 0 => Math.Min((double)Progress.DownloadedBytes / Progress.TotalBytes.Value, 1),
        _ => 0
    };

    internal CancellationTokenSource? Cancellation;
}

/// <param name="Total">Maps in the queue, finished ones included.</param>
/// <param name="Fraction">Share that is finished, 0..1, counting parts of the running downloads.</param>
public readonly record struct DownloadSummary(int Total, int Done, int Failed, double Fraction, double BytesPerSecond)
{
    public int Finished => Done + Failed;
    public bool IsActive => Finished < Total;
}

/// <summary>
/// Downloads maps from BeatSaver, a few at a time. Every map download of the app goes through here, no matter
/// where it was started, so the queue in the header shows all of them.
/// </summary>
public sealed class BeatmapDownloadQueue(BeatSaverService beatSaverService, ILogger<BeatmapDownloadQueue> logger) : IDisposable
{
    private const int ParallelDownloads = 3;
    private const int Attempts = 3;
    private const int ProgressIntervalMs = 200;

    private readonly Lock sync = new();
    private readonly CancellationTokenSource stopping = new();
    // Guarded by sync.
    private readonly List<BeatmapDownload> items = [];
    /// <summary>The items by id and by hash, as pages look up many maps on every update.</summary>
    private readonly Dictionary<string, BeatmapDownload> index = new(StringComparer.OrdinalIgnoreCase);
    private int workers;
    private long lastProgress;

    /// <summary>Something changed. Raised on any thread, for progress at most five times per second.</summary>
    public event Action? Changed;

    /// <summary>Adds a map unless it is already waiting or downloading. A failed one is tried again.</summary>
    /// <param name="key">BeatSaver id, may be empty if the hash is given.</param>
    /// <param name="hash">Hash of the wanted version, empty for the latest one.</param>
    public void Add(string key, string hash, string title) => Add([(key, hash, title)]);

    public void Add(IEnumerable<(string Key, string Hash, string Title)> maps)
    {
        lock (sync)
        {
            // A new batch starts: the finished maps of the last one would distort the total.
            if (items.All(item => item.State is BeatmapDownloadState.Done or BeatmapDownloadState.Failed))
                RemoveItems(item => item.State == BeatmapDownloadState.Done);

            foreach (var (key, hash, title) in maps)
            {
                // Some playlists have only a hash, which then also serves as the key.
                string mapKey = key.Length == 40 ? "" : key, mapHash = hash.Length == 0 && key.Length == 40 ? key : hash;
                if (mapKey.Length == 0 && mapHash.Length == 0)
                    continue;

                var existing = FindItem(mapKey, mapHash);
                if (existing is { State: BeatmapDownloadState.Waiting or BeatmapDownloadState.Downloading })
                    continue;
                if (existing is not null)
                    RemoveItems(item => item == existing);
                var added = new BeatmapDownload { Key = mapKey, Hash = mapHash, Title = title.Length > 0 ? title : key };
                items.Add(added);
                AddToIndex(added);
            }
            StartWorkers();
        }
        Changed?.Invoke();
    }

    public void Add(IEnumerable<BeatmapInfo> missingSongs) => Add(missingSongs.Select(song => (song.Key, song.MissingHash, song.Title)));

    /// <summary>The songs that are missing and not on their way yet.</summary>
    public List<BeatmapInfo> GetDownloadable(IEnumerable<BeatmapInfo>? songs) => songs?
        .Where(song => song.NotDownloaded && song.Key.Length > 0
            && Find(song.Key, song.MissingHash) is not { State: BeatmapDownloadState.Waiting or BeatmapDownloadState.Downloading })
        .ToList() ?? [];

    /// <summary>The queued map with this id or hash.</summary>
    public BeatmapDownload? Find(string key, string hash)
    {
        lock (sync)
            return FindItem(key, hash);
    }

    private BeatmapDownload? FindItem(string key, string hash) =>
        index.GetValueOrDefault(key) ?? index.GetValueOrDefault(hash);

    private void AddToIndex(BeatmapDownload item)
    {
        if (item.Key.Length > 0)
            index[item.Key] = item;
        if (item.Hash.Length > 0)
            index[item.Hash] = item;
    }

    private void RemoveItems(Predicate<BeatmapDownload> match)
    {
        if (items.RemoveAll(match) == 0)
            return;
        index.Clear();
        items.ForEach(AddToIndex);
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>All maps: running ones first, then failed, waiting and finished ones.</summary>
    public List<BeatmapDownload> GetItems()
    {
        lock (sync)
        {
            return [.. items.OrderBy(item => item.State switch
            {
                BeatmapDownloadState.Downloading => 0,
                BeatmapDownloadState.Failed => 1,
                BeatmapDownloadState.Waiting => 2,
                _ => 3
            })];
        }
    }

    public DownloadSummary GetSummary()
    {
        lock (sync)
        {
            int done = 0, failed = 0;
            double fraction = 0, speed = 0;
            foreach (var item in items)
            {
                fraction += item.Fraction;
                if (item.State == BeatmapDownloadState.Done) done++;
                if (item.State == BeatmapDownloadState.Failed) failed++;
                if (item.State == BeatmapDownloadState.Downloading) speed += item.Progress.BytesPerSecond;
            }
            return new DownloadSummary(items.Count, done, failed, items.Count == 0 ? 0 : fraction / items.Count, speed);
        }
    }

    /// <summary>Takes a map out of the queue and stops its download.</summary>
    public void Remove(BeatmapDownload item)
    {
        lock (sync)
        {
            RemoveItems(other => other == item);
            item.Cancellation?.Cancel();
        }
        Changed?.Invoke();
    }

    /// <summary>Stops everything that is not finished.</summary>
    public void CancelAll()
    {
        lock (sync)
        {
            foreach (var item in items)
                item.Cancellation?.Cancel();
            RemoveItems(item => item.State is BeatmapDownloadState.Waiting or BeatmapDownloadState.Downloading);
        }
        Changed?.Invoke();
    }

    /// <summary>Takes finished and failed maps off the list.</summary>
    public void ClearFinished()
    {
        lock (sync)
            RemoveItems(item => item.State is BeatmapDownloadState.Done or BeatmapDownloadState.Failed);
        Changed?.Invoke();
    }

    public void RetryFailed()
    {
        lock (sync)
        {
            foreach (var item in items.Where(item => item.State == BeatmapDownloadState.Failed))
            {
                item.State = BeatmapDownloadState.Waiting;
                item.Error = null;
                item.Progress = default;
            }
            StartWorkers();
        }
        Changed?.Invoke();
    }

    private void StartWorkers()
    {
        int waiting = items.Count(item => item.State == BeatmapDownloadState.Waiting);
        for (; workers < ParallelDownloads && waiting > 0; workers++, waiting--)
            _ = Task.Run(WorkAsync);
    }

    private async Task WorkAsync()
    {
        while (true)
        {
            BeatmapDownload? item;
            CancellationToken ct;
            lock (sync)
            {
                item = stopping.IsCancellationRequested ? null : items.Find(i => i.State == BeatmapDownloadState.Waiting);
                if (item is null)
                {
                    workers--;
                    return;
                }
                item.State = BeatmapDownloadState.Downloading;
                item.Cancellation = CancellationTokenSource.CreateLinkedTokenSource(stopping.Token);
                ct = item.Cancellation.Token;
            }
            Changed?.Invoke();

            string? error = null;
            try
            {
                await DownloadAsync(item, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                error = "Canceled";
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not download beatmap {BeatmapKey} ({BeatmapTitle}).", item.Key.Length > 0 ? item.Key : item.Hash, item.Title);
                error = ex.Message;
            }

            lock (sync)
            {
                item.Cancellation.Dispose();
                item.Cancellation = null;
                item.Error = error;
                item.State = error is null ? BeatmapDownloadState.Done : BeatmapDownloadState.Failed;
            }
            Changed?.Invoke();
        }
    }

    private async Task DownloadAsync(BeatmapDownload item, CancellationToken ct)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                // With id and hash the file can be loaded without asking BeatSaver about the map first.
                if (item.Key.Length > 0 && item.Hash.Length > 0 && await LoadAsync(item.Hash))
                    return;

                var beatmap = await beatSaverService.FindBeatmapAsync(item.Key.Length > 0 ? item.Key : item.Hash, ct)
                    ?? throw new InvalidDataException("Not found on BeatSaver.");
                string wantedHash = item.Hash;
                bool isTried = item.Key.Length > 0 && wantedHash.Length > 0;
                lock (sync)
                {
                    item.Key = beatmap.ID;
                    if (items.Contains(item))
                        AddToIndex(item);
                    if (item.Title.Length == 0 || Same(item.Title, beatmap.ID) || Same(item.Title, wantedHash))
                        item.Title = beatmap.Name;
                }
                if (!isTried && wantedHash.Length > 0 && await LoadAsync(wantedHash))
                    return;
                // The wanted version is gone, so take the current one.
                if (await LoadAsync(beatmap.LatestVersion.Hash))
                    return;
                throw new InvalidDataException("BeatSaver has no file for this map.");
            }
            catch (Exception ex) when (attempt < Attempts && !ct.IsCancellationRequested && IsTemporary(ex))
            {
                logger.LogWarning("Download of {BeatmapTitle} failed ({Reason}), trying again.", item.Title, ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(3 * attempt), ct);
            }
        }

        Task<bool> LoadAsync(string hash) => beatSaverService.DownloadBeatmapAsync(item.Key, item.Title, hash, progress => ReportProgress(item, progress), ct);
    }

    private static bool IsTemporary(Exception ex) => ex switch
    {
        HttpRequestException { StatusCode: { } status } => status == HttpStatusCode.TooManyRequests || (int)status >= 500,
        HttpRequestException or HttpIOException or TimeoutException => true,
        // A reset connection is a plain IOException with a socket error inside. Without one the disk is the problem.
        IOException => HasSocketError(ex),
        _ => false
    };

    private static bool HasSocketError(Exception? ex) => ex is not null && (ex is SocketException || HasSocketError(ex.InnerException));

    private void ReportProgress(BeatmapDownload item, BeatmapDownloadProgress progress)
    {
        lock (sync)
        {
            item.Progress = progress;
            if (Environment.TickCount64 - lastProgress < ProgressIntervalMs)
                return;
            lastProgress = Environment.TickCount64;
        }
        Changed?.Invoke();
    }

    public void Dispose() => stopping.Cancel();
}
