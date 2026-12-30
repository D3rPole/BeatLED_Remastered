using BeatLED_Remastered.Data;
using BeatLED_Remastered.Services;
using BeatmapPlayer.Beatsaber;

namespace BeatmapTinder.Services;

/// <summary>
/// Finds the build-ups and drops of the maps, one after the other in the background. The results are kept until the app
/// is closed.
/// </summary>
public sealed class PartDetection(ILogger<PartDetection> logger)
{
    private readonly Lock sync = new();
    private readonly Dictionary<BeatmapInfo, IReadOnlyList<TrainingMarker>> found = new(ReferenceEqualityComparer.Instance);
    private List<(BeatmapInfo Map, LoadedSong Song)> waiting = [];
    private BeatmapInfo? current;
    private CancellationTokenSource? stop;
    private bool isRunning;

    /// <summary>Raised on the thread of the detection when a map is done.</summary>
    public event Action<BeatmapInfo>? Found;

    /// <summary>Null as long as the map was not looked at.</summary>
    public IReadOnlyList<TrainingMarker>? Get(BeatmapInfo map)
    {
        lock (sync)
            return found.GetValueOrDefault(map);
    }

    /// <summary>Works on these maps in this order. Others that are not done are given up.</summary>
    public void Request(IEnumerable<(BeatmapInfo Map, LoadedSong Song)> maps)
    {
        lock (sync)
        {
            waiting = [.. maps.Where(map => !found.ContainsKey(map.Map))];
            // The first one is on the screen, so it does not wait for one that is only read ahead.
            if (current is not null && (waiting.Count == 0 || !ReferenceEquals(waiting[0].Map, current)))
                stop?.Cancel();
            if (isRunning || waiting.Count == 0)
                return;
            isRunning = true;
        }
        // Playing and the LEDs come first.
        new Thread(Run) { IsBackground = true, Name = "Build-ups and drops", Priority = ThreadPriority.BelowNormal }.Start();
    }

    private void Run()
    {
        while (true)
        {
            BeatmapInfo map;
            LoadedSong song;
            CancellationToken ct;
            lock (sync)
            {
                current = null;
                stop?.Dispose();
                stop = null;
                if (waiting.Count == 0)
                {
                    isRunning = false;
                    return;
                }
                (map, song) = waiting[0];
                current = map;
                stop = new();
                ct = stop.Token;
            }

            IReadOnlyList<TrainingMarker> markers = [];
            try
            {
                var (samples, sampleRate) = song.Decode(ct);
                markers = [.. SongPartDetector.Find(samples, sampleRate, ct).Select(part => new TrainingMarker
                {
                    Kind = part.Kind,
                    StartMs = (long)(part.Start * 1000),
                    EndMs = part.End is { } end ? (long)(end * 1000) : null
                })];
            }
            catch (OperationCanceledException)
            {
                continue;
            }
            catch (Exception ex)
            {
                logger.LogWarning("No build-ups and drops for {BeatmapPath}: {Reason}", map.BeatmapPath, ex.Message);
            }
            lock (sync)
            {
                found[map] = markers;
                waiting.RemoveAll(other => ReferenceEquals(other.Map, map));
            }
            Found?.Invoke(map);
        }
    }
}
