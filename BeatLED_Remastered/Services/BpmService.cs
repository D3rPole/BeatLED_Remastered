using System.Diagnostics;

namespace BeatLED_Remastered.Services
{
    /// <param name="Bpm">Tempo when the beat was raised.</param>
    /// <param name="Confidence">How clearly the rhythm repeats, 0..1.</param>
    public sealed record BeatEventArgs(float Bpm, float Confidence);

    /// <param name="Beat">Number of beats so far. Never goes back, so all effects can count bars together.</param>
    /// <param name="Phase">Way from that beat (0) to the next one (1).</param>
    /// <param name="IsRunning">False without music and until a steady rhythm is found.</param>
    /// <param name="Part">Whether the music felt half or twice as fast as usual when that beat was raised.</param>
    /// <param name="IsIdle">There is no rhythm. The beats count on slowly, only for the default state of the effects.</param>
    public readonly record struct BeatPosition(long Beat, double Phase, bool IsRunning, SongPart Part, bool IsIdle);

    /// <summary>
    /// Live tempo of the captured audio. Starts listening when it is first requested; the first estimate needs
    /// about 4 seconds of music.
    /// <para>
    /// The capture delivers audio in bursts about every 60 ms, too coarse to announce beats from there. So
    /// <see cref="BeatTracker"/> only predicts when the next beat is due, and a thread raises
    /// <see cref="Beat"/> at that moment.
    /// </para>
    /// </summary>
    public sealed class BpmService : IDisposable
    {
        /// <summary>Without audio for this long the beat stops. Loopback delivers nothing while no sound plays.</summary>
        private const double AudioTimeoutSeconds = 0.3;
        /// <summary>After a pause of this length the old rhythm is forgotten.</summary>
        private const double ForgetSeconds = 2;
        /// <summary>Waiting is only accurate to about 15 ms, so half of that is accepted as on time.</summary>
        private const double TimerToleranceSeconds = 0.008;
        /// <summary>Length of a beat while there is no rhythm.</summary>
        private const double IdlePeriod = 1.5;

        private readonly AudioCaptureService capture;
        private readonly Thread beatThread;
        private readonly AutoResetEvent scheduleChanged = new(false);
        private readonly Lock sync = new();

        // Guarded by sync. Times are in seconds.
        private BeatTracker? tracker;
        private int sampleRate;
        private float[] mono = [];
        private double audioTime;
        /// <summary>Clock time minus audio time of the audio that arrived with the least delay.</summary>
        private double clockOffset;
        private double lastAudio = double.NegativeInfinity;
        private double lastBeat = double.NegativeInfinity;
        private double nextBeat = double.PositiveInfinity;
        private double period;
        private long beatCount;
        private SongPart beatPart;
        /// <summary>When the current idle beat began, NaN while there is a rhythm.</summary>
        private double idleBeat = double.NaN;

        private volatile float bpm;
        private volatile float confidence;
        private volatile bool isLost;
        private volatile SongPart part;
        private volatile bool disposed;

        /// <summary>Raised on every beat, on a background thread. Handlers must return quickly.</summary>
        public event EventHandler<BeatEventArgs>? Beat;

        /// <summary>Beats per minute, 0 until a steady rhythm is found and after the music stopped.</summary>
        public float Bpm => bpm;
        /// <summary>The music goes on but its rhythm is not heard any more. Tempo and beats continue from before.</summary>
        public bool IsLost => isLost;
        /// <summary>How clearly the rhythm repeats, 0..1.</summary>
        public float Confidence => confidence;

        /// <summary>Half-time or double-time part of the song. <see cref="Bpm"/> does not change with it. Noticed some seconds late.</summary>
        public SongPart Part => part;

        /// <summary>Where the music is right now, for movement in time with the beat.</summary>
        public BeatPosition Position
        {
            get
            {
                lock (sync)
                {
                    double now = Now;
                    bool isRunning = double.IsFinite(nextBeat) && double.IsFinite(lastBeat) && now - lastAudio < AudioTimeoutSeconds;
                    double phase = isRunning ? Math.Clamp(1 - (nextBeat - now) / period, 0, 1) : 0;
                    if (!isRunning && bpm <= 0)
                        return GetIdlePosition(now);

                    idleBeat = double.NaN;
                    // Shortly before a beat is raised the clock may already have passed it.
                    return new BeatPosition(beatCount, now < lastBeat ? 0 : phase, isRunning, beatPart, false);
                }
            }
        }

        /// <summary>Shares the beat count with the real beats, so it never goes back and all effects stay together.</summary>
        private BeatPosition GetIdlePosition(double now)
        {
            if (double.IsNaN(idleBeat))
            {
                idleBeat = now;
                beatCount++;
            }
            long passed = (long)((now - idleBeat) / IdlePeriod);
            beatCount += passed;
            idleBeat += passed * IdlePeriod;
            return new BeatPosition(beatCount, Math.Clamp((now - idleBeat) / IdlePeriod, 0, 1), false, SongPart.Normal, true);
        }

        public BpmService(AudioCaptureService capture)
        {
            this.capture = capture;
            beatThread = new Thread(RaiseBeats) { IsBackground = true, Name = "Beat clock", Priority = ThreadPriority.AboveNormal };
            beatThread.Start();
            capture.AudioDataAvailable += OnAudio;
        }

        private static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

        private void OnAudio(float[][] channels, double duration)
        {
            int rate = capture.SampleRate;
            if (disposed || rate <= 0 || channels.Length == 0 || channels[0].Length == 0)
                return;

            lock (sync)
            {
                double now = Now;
                if (tracker is null || rate != sampleRate)
                {
                    tracker = new BeatTracker(rate);
                    sampleRate = rate;
                }
                else if (now - lastAudio > ForgetSeconds)
                {
                    tracker.Reset();
                }

                int length = channels[0].Length;
                if (mono.Length < length)
                    mono = new float[length];
                for (int i = 0; i < length; i++)
                {
                    float sum = 0;
                    foreach (var channel in channels)
                        sum += channel[i];
                    mono[i] = sum / channels.Length;
                }
                tracker.Process(mono.AsSpan(0, length));

                audioTime += (double)length / rate;
                double offset = now - audioTime;
                // The least delayed audio tells the real time; the slow drift follows the sound card's clock.
                clockOffset = offset < clockOffset || offset - clockOffset > AudioTimeoutSeconds
                    ? offset
                    : clockOffset + 0.002 * (offset - clockOffset);
                lastAudio = now;
                Publish();
                Schedule();
            }
            scheduleChanged.Set();
        }

        private void Publish()
        {
            bpm = (float)(tracker?.Bpm ?? 0);
            confidence = (float)(tracker?.Confidence ?? 0);
            isLost = tracker?.IsLost ?? false;
            part = tracker?.Part ?? SongPart.Normal;
        }

        private void Schedule()
        {
            if (tracker is not { HasTempo: true })
            {
                nextBeat = double.PositiveInfinity;
                return;
            }

            period = 60 / tracker.Bpm;
            nextBeat = clockOffset + audioTime - tracker.Phase * period;
            // The tracker's own last beat may not have been raised yet, or the next one already has.
            while (nextBeat - lastBeat < 0.5 * period || Now - nextBeat > 0.25 * period)
                nextBeat += period;
        }

        private void RaiseBeats()
        {
            while (!disposed)
            {
                BeatEventArgs? beat = null;
                double wait;
                lock (sync)
                {
                    double now = Now;
                    double silence = now - lastAudio;
                    if (silence > ForgetSeconds)
                    {
                        bpm = confidence = 0;
                        isLost = false;
                        part = beatPart = SongPart.Normal;
                    }

                    if (nextBeat - now <= TimerToleranceSeconds)
                    {
                        if (silence < AudioTimeoutSeconds)
                        {
                            beat = new BeatEventArgs(bpm, confidence);
                            beatCount++;
                            beatPart = part;
                        }
                        lastBeat = nextBeat;
                        nextBeat = silence < AudioTimeoutSeconds ? nextBeat + period : double.PositiveInfinity;
                    }
                    wait = Math.Clamp(nextBeat - now - TimerToleranceSeconds, 0.001, 0.5);
                }

                if (beat is not null)
                    Beat?.Invoke(this, beat);
                else
                    scheduleChanged.WaitOne(TimeSpan.FromSeconds(wait));
            }
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            capture.AudioDataAvailable -= OnAudio;
            scheduleChanged.Set();
        }
    }
}
