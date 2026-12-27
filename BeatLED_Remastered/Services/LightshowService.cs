using System.Diagnostics;
using BeatLED_Remastered.Lighting;

namespace BeatLED_Remastered.Services
{
    /// <summary>
    /// The live lightshow for the captured music, see <see cref="LightshowDirector"/>. Hands out its cues when they are
    /// heard, the same ones to every segment. Starts listening when it is first requested.
    /// </summary>
    public sealed class LightshowService : IDisposable, IRingRotation
    {
        /// <summary>Live, nothing is captured while no sound plays. After this long the next song may have started.</summary>
        private const double PauseSeconds = 1.5;
        /// <summary>Performed cues kept for the segments, more than there are between two frames.</summary>
        private const int KeptCues = 1000;

        private readonly AudioCaptureService capture;
        private readonly Lock sync = new();

        // Guarded by sync.
        private LightshowDirector? director;
        private int sampleRate;
        /// <summary>Position of the capture minus that of the director.</summary>
        private long offset;
        private long nextPosition;
        private long lastAudio;
        private float[] mono = [];
        /// <summary>Cues that are not heard yet, with positions of the capture. The number keeps the order of those due at the same time.</summary>
        private readonly PriorityQueue<LightCue, (long Position, long Number)> waiting = new();
        private long cueNumber;
        private readonly Queue<LightCue> performed = new();
        private long performedCount;
        private readonly Dictionary<object, int[]> visibleGroups = [];

        private volatile int ringRotationCount, lastRingDirection;

        /// <summary>Counted here and not per segment, as several segments can show the same ring mapping.</summary>
        public int RingRotationCount => ringRotationCount;
        public int? LastRingDirection => lastRingDirection;

        public LightshowService(AudioCaptureService capture)
        {
            this.capture = capture;
            capture.AudioAhead += OnAudio;
        }

        /// <summary>Number of cues performed so far. New segments start from here, see <see cref="Read"/>.</summary>
        public long CueCount
        {
            get
            {
                lock (sync)
                    return performedCount;
            }
        }

        /// <summary>Energy of the music that is heard right now, see <see cref="EnergyTracker.Energy"/>.</summary>
        public double Energy
        {
            get
            {
                lock (sync)
                    return director?.GetEnergy(director.Position - (long)(capture.SecondsUntilHeard(nextPosition) * sampleRate)) ?? 0.5;
            }
        }

        /// <summary>Adds the cues that became due since the last call to the list.</summary>
        /// <param name="next">Number of the next cue to read. Moves on.</param>
        public void Read(ref long next, List<LightCue> cues)
        {
            lock (sync)
            {
                while (waiting.TryPeek(out var cue, out _) && capture.SecondsUntilHeard(cue.Position) <= 0)
                {
                    waiting.Dequeue();
                    performed.Enqueue(cue);
                    performedCount++;
                    if (cue.Kind == CueKind.Spin)
                    {
                        lastRingDirection = (int)cue.Value;
                        ringRotationCount++;
                    }
                    if (performed.Count > KeptCues)
                        performed.Dequeue();
                }
                int unread = (int)Math.Clamp(performedCount - next, 0, performed.Count);
                cues.AddRange(performed.Skip(performed.Count - unread));
                next = performedCount;
            }
        }

        /// <summary>
        /// Tells which light groups a segment shows. The show only uses groups that some segment shows, or it would
        /// light many hits where nobody sees them.
        /// </summary>
        public void SetVisibleGroups(object segment, int[] groups)
        {
            lock (sync)
            {
                visibleGroups[segment] = groups;
                UpdateGroups();
            }
        }

        public void RemoveSegment(object segment)
        {
            lock (sync)
            {
                visibleGroups.Remove(segment);
                UpdateGroups();
            }
        }

        private void UpdateGroups()
        {
            if (director is not null)
                director.Groups = [.. visibleGroups.Values.SelectMany(groups => groups)];
        }

        private void OnAudio(AudioBlock block)
        {
            int length = block.Channels.Length == 0 ? 0 : block.Channels[0].Length;
            if (block.SampleRate <= 0 || length == 0)
                return;

            lock (sync)
            {
                // The positions start over when the capture is restarted.
                if (director is null || block.SampleRate != sampleRate || block.Position < nextPosition)
                {
                    sampleRate = block.SampleRate;
                    waiting.Clear();
                    director = new LightshowDirector(sampleRate);
                    director.Cue += cue => waiting.Enqueue(cue with { Position = cue.Position + offset }, (cue.Position + offset, cueNumber++));
                    UpdateGroups();
                }
                else if (block.Position - nextPosition > PauseSeconds * sampleRate
                    || Stopwatch.GetElapsedTime(lastAudio).TotalSeconds > PauseSeconds)
                {
                    director.Pause();
                }
                offset = block.Position - director.Position;
                nextPosition = block.Position + length;
                lastAudio = Stopwatch.GetTimestamp();

                if (mono.Length < length)
                    mono = new float[length];
                for (int i = 0; i < length; i++)
                {
                    float sum = 0;
                    foreach (var channel in block.Channels)
                        sum += channel[i];
                    mono[i] = sum / block.Channels.Length;
                }
                director.Process(mono.AsSpan(0, length), capture.SecondsUntilHeard(nextPosition));
            }
        }

        public void Dispose() => capture.AudioAhead -= OnAudio;
    }
}
