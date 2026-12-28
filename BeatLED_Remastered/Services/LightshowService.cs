using System.Diagnostics;
using System.Threading.Channels;
using BeatLED_Remastered.Lighting;

namespace BeatLED_Remastered.Services
{
    /// <summary>
    /// The live lightshows for the captured music: one written by rules, one by a trained model. Starts listening when it
    /// is first requested.
    /// </summary>
    public sealed class LightshowService : IDisposable
    {
        private readonly AudioCaptureService capture;
        private float[] mono = [];
        /// <summary>
        /// Sound to be processed on an own thread. The capture thread must not wait for the models: it would lose sound,
        /// which is heard with look-ahead. Holds some 20 seconds, as Windows delivers blocks of 10 ms or longer.
        /// </summary>
        private readonly Channel<AudioBlock> blocks = Channel.CreateBounded<AudioBlock>(
            new BoundedChannelOptions(2000) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

        /// <summary>The show that follows rules.</summary>
        public LiveShow Rules { get; }
        /// <summary>
        /// The show of the trained model, null if the model is missing. Also runs while the segments show the other one, so
        /// switching between them takes effect at once.
        /// </summary>
        public LiveShow? Learned { get; }

        private readonly Lock composedLock = new();
        private volatile LiveShow? composed;
        private bool isLoading;
        /// <summary>
        /// The show of the big model, which writes everything itself, or that of the small one while there is too little
        /// look-ahead for it. It is only loaded and calculated while a segment
        /// asks for it: null until then, and if the model is missing.
        /// </summary>
        public LiveShow? Composed
        {
            get
            {
                if (composed is not null)
                    return composed;
                lock (composedLock)
                {
                    if (!isLoading)
                        Task.Run(() => composed = ComposerModel.Installed is { } model ? new LiveShow(capture, LightshowModel.Installed, model) : null);
                    isLoading = true;
                }
                return null;
            }
        }

        public LightshowService(AudioCaptureService capture)
        {
            this.capture = capture;
            Rules = new LiveShow(capture, null);
            if (LightshowModel.Installed is { } model)
                Learned = new LiveShow(capture, model);
            new Thread(Run) { IsBackground = true, Name = "Lightshow" }.Start();
            capture.AudioAhead += OnAudio;
        }

        private void OnAudio(AudioBlock block) => blocks.Writer.TryWrite(block);

        private void Run()
        {
            while (blocks.Reader.WaitToReadAsync().AsTask().GetAwaiter().GetResult())
            {
                while (blocks.Reader.TryRead(out var block))
                {
                    try
                    {
                        Process(block);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine("Error in the lightshow: " + ex);
                    }
                }
            }
        }

        private void Process(AudioBlock block)
        {
            int length = block.Channels.Length == 0 ? 0 : block.Channels[0].Length;
            if (block.SampleRate <= 0 || length == 0)
                return;

            if (mono.Length < length)
                mono = new float[length];
            for (int i = 0; i < length; i++)
            {
                float sum = 0;
                foreach (var channel in block.Channels)
                    sum += channel[i];
                mono[i] = sum / block.Channels.Length;
            }
            Rules.Process(mono.AsSpan(0, length), block.SampleRate, block.Position);
            if (Learned is { HasSegments: true })
                Learned.Process(mono.AsSpan(0, length), block.SampleRate, block.Position);
            if (composed is { HasSegments: true })
                composed.Process(mono.AsSpan(0, length), block.SampleRate, block.Position);
        }

        /// <summary>
        /// Tells which light groups a segment shows. The shows only use groups that some segment shows, or they would
        /// light many hits where nobody sees them.
        /// </summary>
        public void SetVisibleGroups(object segment, int[] groups)
        {
            Rules.SetVisibleGroups(segment, groups);
            Learned?.SetVisibleGroups(segment, groups);
        }

        public void RemoveSegment(object segment)
        {
            Rules.RemoveSegment(segment);
            Learned?.RemoveSegment(segment);
            composed?.RemoveSegment(segment);
        }

        /// <summary>Lets the big model write for a segment, or no longer. False while it is not loaded.</summary>
        public bool SetComposed(object segment, int[]? groups)
        {
            var show = groups is null ? composed : Composed;
            if (groups is null)
                show?.RemoveSegment(segment);
            else
                show?.SetVisibleGroups(segment, groups);
            return show is not null;
        }

        public void Dispose()
        {
            capture.AudioAhead -= OnAudio;
            blocks.Writer.TryComplete();
        }
    }

    /// <summary>
    /// One live lightshow, see <see cref="LightshowDirector"/>. Hands out its cues when they are heard, the same ones to
    /// every segment.
    /// </summary>
    public sealed class LiveShow : IRingRotation
    {
        /// <summary>Live, nothing is captured while no sound plays. After this long the next song may have started.</summary>
        private const double PauseSeconds = 1.5;
        /// <summary>A gap from which on the delayed playback counts it as a pause, and a little more. See <see cref="DelayLine"/>.</summary>
        private const double GapSeconds = 0.35;
        /// <summary>With look-ahead, silence is added in a pause until so long after the last sound was heard. All of it is decided by then.</summary>
        private const double ExtraSilenceSeconds = 1;
        /// <summary>Silence added at once, as the render threads do it.</summary>
        private const double SilenceStepSeconds = 0.1;
        /// <summary>Performed cues kept for the segments, more than there are between two frames.</summary>
        private const int KeptCues = 1000;

        private readonly AudioCaptureService capture;
        private readonly LightshowModel? model;
        private readonly ComposerModel? composerModel;
        private readonly Lock sync = new();

        // Guarded by sync.
        private LightshowDirector? director;
        private int sampleRate;
        /// <summary>Position of the capture minus that of the director.</summary>
        private long offset;
        /// <summary>Where the capture goes on, with and without the silence that was added since.</summary>
        private long nextPosition, audioEnd;
        private long lastAudio;
        /// <summary>Time from the capture of the last audio until it is heard.</summary>
        private double lookAhead;
        private float[] silence = [];
        private bool isPaused;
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

        internal LiveShow(AudioCaptureService capture, LightshowModel? model, ComposerModel? composerModel = null)
        {
            this.capture = capture;
            this.model = model;
            this.composerModel = composerModel;
        }

        internal bool HasSegments
        {
            get
            {
                lock (sync)
                    return visibleGroups.Count > 0;
            }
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
                Perform();
                int unread = (int)Math.Clamp(performedCount - next, 0, performed.Count);
                cues.AddRange(performed.Skip(performed.Count - unread));
                next = performedCount;
            }
        }

        /// <summary>Whether a cue was performed since the given number, so there is something to see. Also performs those that are due.</summary>
        public bool HasCuesSince(long number)
        {
            lock (sync)
            {
                Perform();
                return performedCount > number;
            }
        }

        /// <summary>Call within sync.</summary>
        private void Perform()
        {
            AddPause();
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
        }

        internal void SetVisibleGroups(object segment, int[] groups)
        {
            lock (sync)
            {
                visibleGroups[segment] = groups;
                UpdateGroups();
            }
        }

        internal void RemoveSegment(object segment)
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

        /// <summary>
        /// Nothing is captured while the player is paused, but with look-ahead the last seconds before that are still to
        /// be heard, and their lights to be decided. So time goes on with silence. Call within sync.
        /// </summary>
        private void AddPause()
        {
            if (director is null || isPaused || capture.Playback is null)
                return;
            double seconds = Stopwatch.GetElapsedTime(lastAudio).TotalSeconds;
            if (seconds < GapSeconds)
                return;
            long end = audioEnd + (long)(seconds * sampleRate);
            AddSilence(Math.Min(end, nextPosition + (long)(SilenceStepSeconds * sampleRate)));
        }

        /// <summary>Adds silence up to a position. After enough of it the next song may be another one.</summary>
        private void AddSilence(long until)
        {
            if (director is null || isPaused)
                return;
            long last = audioEnd + (long)((lookAhead + ExtraSilenceSeconds) * sampleRate);
            int step = (int)(SilenceStepSeconds * sampleRate);
            if (silence.Length != step)
                silence = new float[step];
            while (nextPosition < Math.Min(until, last))
            {
                int length = (int)Math.Min(Math.Min(until, last) - nextPosition, step);
                nextPosition += length;
                director.Process(silence.AsSpan(0, length), Math.Max(capture.SecondsUntilHeard(nextPosition), 0), isPause: true);
            }
            if (nextPosition < last)
                return;
            director.Pause();
            isPaused = true;
        }

        /// <param name="position">Position of the capture at the start of this audio.</param>
        internal void Process(ReadOnlySpan<float> audio, int newSampleRate, long position)
        {
            lock (sync)
            {
                // The positions start over when the capture is restarted.
                if (director is null || newSampleRate != sampleRate || position < audioEnd)
                {
                    sampleRate = newSampleRate;
                    waiting.Clear();
                    director = new LightshowDirector(sampleRate) { Model = model, ComposerModel = composerModel };
                    director.Cue += cue => waiting.Enqueue(cue with { Position = cue.Position + offset }, (cue.Position + offset, cueNumber++));
                    UpdateGroups();
                    isPaused = false;
                }
                else if (capture.Playback is not null)
                {
                    if (Stopwatch.GetElapsedTime(lastAudio).TotalSeconds <= lookAhead + ExtraSilenceSeconds)
                        AddSilence(position);
                    else if (!isPaused)
                        director.Pause(); // everything was heard, and no segment has asked for lights since
                    isPaused = false;
                }
                else if (position - nextPosition > PauseSeconds * sampleRate
                    || Stopwatch.GetElapsedTime(lastAudio).TotalSeconds > PauseSeconds)
                {
                    director.Pause();
                }
                offset = position - director.Position;
                nextPosition = audioEnd = position + audio.Length;
                lastAudio = Stopwatch.GetTimestamp();
                lookAhead = capture.SecondsUntilHeard(nextPosition);
                director.Process(audio, lookAhead);
                // Nobody reads them while no segment shows this. They must not all come at once later.
                while (waiting.TryPeek(out var cue, out _) && capture.SecondsUntilHeard(cue.Position) < -1)
                    waiting.Dequeue();
            }
        }
    }
}
