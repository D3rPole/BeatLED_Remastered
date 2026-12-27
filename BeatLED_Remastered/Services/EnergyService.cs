using System.Diagnostics;

namespace BeatLED_Remastered.Services
{
    /// <summary>
    /// Live intensity of the captured music, see <see cref="EnergyTracker"/>. Starts listening when it is first
    /// requested. Follows changes within about half a second and gets more certain in the first 45 seconds of a song.
    /// </summary>
    public sealed class EnergyService : IDisposable
    {
        /// <summary>Loopback delivers nothing while no sound plays. After this long the next song may have started.</summary>
        private const double PauseSeconds = 1.5;

        private readonly AudioCaptureService capture;
        // Only used on the capture thread, except lastAudio.
        private EnergyTracker? tracker;
        private int sampleRate;
        private long lastAudio;
        private float[] mono = [];

        private volatile float energy = 0.5f;
        private volatile int dropCount;

        /// <summary>0 calm to 1 intense, compared with the rest of the song. Usual parts are around 0.6 to 0.7.</summary>
        public float Energy => energy;
        /// <summary>Time since the last captured audio. <see cref="Energy"/> keeps its last value meanwhile.</summary>
        public double SecondsWithoutAudio => Stopwatch.GetElapsedTime(Volatile.Read(ref lastAudio)).TotalSeconds;
        /// <summary>Number of drops so far. For render loops, which only need to notice that it changed.</summary>
        public int DropCount => dropCount;
        /// <summary>
        /// Raised when the music gets intense right after a calm part. Runs on the audio capture thread, so
        /// handlers must return quickly.
        /// </summary>
        public event EventHandler? Drop;

        public EnergyService(AudioCaptureService capture)
        {
            this.capture = capture;
            capture.AudioDataAvailable += OnAudio;
        }

        private void OnAudio(float[][] channels, double duration)
        {
            int rate = capture.SampleRate;
            if (rate <= 0 || channels.Length == 0 || channels[0].Length == 0)
                return;

            if (tracker is null || rate != sampleRate)
            {
                tracker = new EnergyTracker(rate);
                tracker.Drop += OnDrop;
                sampleRate = rate;
            }
            else if (Stopwatch.GetElapsedTime(lastAudio).TotalSeconds > PauseSeconds)
            {
                tracker.Pause();
            }
            Volatile.Write(ref lastAudio, Stopwatch.GetTimestamp());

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
            energy = (float)tracker.Energy;
        }

        private void OnDrop()
        {
            Interlocked.Increment(ref dropCount);
            Drop?.Invoke(this, EventArgs.Empty);
        }

        public void Dispose()
        {
            capture.AudioDataAvailable -= OnAudio;
        }
    }
}
