namespace BeatLED_Remastered.Services
{
    /// <summary>
    /// Stereo sound that is written now and read a fixed time later. Pure, without any devices, so it can be tested.
    /// <para>
    /// Positions count frames at the input rate, inserted silence included. The clocks of the two devices never run
    /// equally fast, so reading is up to 0.2 % faster or slower, which nobody hears, to keep the delay.
    /// </para>
    /// </summary>
    public sealed class DelayLine
    {
        /// <summary>Source and speakers work in bursts, so only a shortage beyond this is a pause in the source.</summary>
        private const double PauseSeconds = 0.3;
        /// <summary>More than this too late is not corrected slowly, the oldest sound is skipped.</summary>
        private const double MaxLateSeconds = 0.5;
        private const double MaxSpeedChange = 0.002;
        /// <summary>Speed change per second of deviation.</summary>
        private const double Correction = 0.05;
        private const double SmoothingSeconds = 4;
        private const int Taps = 64, Phases = 256;

        private readonly Lock sync = new();
        private readonly float[] ring;
        private readonly int capacity;
        private readonly int inputRate;
        private readonly int target;
        private float[] window = [];
        private float[] kernel = [];
        private int outputRate;
        private long written;
        private double position;
        private double deviation;
        private float gain = 1;

        public DelayLine(int inputRate, double delaySeconds)
        {
            this.inputRate = inputRate;
            target = (int)(inputRate * delaySeconds);
            capacity = target + (int)(inputRate * (MaxLateSeconds + 1.5));
            ring = new float[capacity * 2];
            OutputRate = inputRate;
        }

        public int OutputRate
        {
            get => outputRate;
            set
            {
                lock (sync)
                {
                    if (outputRate == value)
                        return;
                    outputRate = value;
                    kernel = CreateKernel(Math.Min(1.0, (double)value / inputRate));
                }
            }
        }

        /// <summary>Position up to which the sound was read.</summary>
        public double Position { get { lock (sync) return position; } }
        public double BufferedSeconds { get { lock (sync) return (written - position) / inputRate; } }

        /// <summary>Appends sound (one array per channel, only the first two are played) and returns its position.</summary>
        public long Write(float[][] channels)
        {
            var left = channels[0];
            var right = channels.Length > 1 ? channels[1] : left;
            lock (sync)
            {
                if (target - (written - position) > Math.Min(PauseSeconds * inputRate, target / 2.0))
                {
                    // At the start and after a pause. The silence makes the new sound wait for the full delay.
                    long end = (long)position + target;
                    for (; written < end; written++)
                    {
                        int index = (int)(written % capacity) * 2;
                        ring[index] = ring[index + 1] = 0;
                    }
                    deviation = 0;
                }

                long start = written;
                for (int i = 0; i < left.Length; i++, written++)
                {
                    int index = (int)(written % capacity) * 2;
                    ring[index] = left[i];
                    ring[index + 1] = right[i];
                }
                if (written - position > target + left.Length + MaxLateSeconds * inputRate)
                {
                    position = written - target;
                    deviation = 0;
                }
                return start;
            }
        }

        /// <summary>
        /// Fills interleaved stereo samples and returns the position after them. Silence once everything was read.
        /// </summary>
        public double Read(Span<float> output, float newGain = 1)
        {
            int frames = output.Length / 2;
            lock (sync)
            {
                if (frames == 0 || position >= written)
                {
                    output.Clear();
                    gain = newGain;
                    return position;
                }

                double seconds = (double)frames / outputRate;
                deviation += ((written - position - target) / inputRate - deviation) * (1 - Math.Exp(-seconds / SmoothingSeconds));
                double step = (double)inputRate / outputRate
                    * (1 + Math.Clamp(deviation * Correction, -MaxSpeedChange, MaxSpeedChange));

                long first = (long)position - (Taps / 2 - 1);
                int length = (int)(frames * step) + Taps + 2;
                CopyToWindow(first, length);

                double offset = position - (long)position;
                float gainStep = (newGain - gain) / frames;
                for (int i = 0; i < frames; i++)
                {
                    double at = offset + i * step;
                    int index = (int)at;
                    double phase = (at - index) * Phases;
                    int row = (int)phase;
                    float blend = (float)(phase - row);
                    var from = kernel.AsSpan(row * Taps, Taps);
                    var to = kernel.AsSpan((row + 1) * Taps, Taps);
                    var samples = window.AsSpan(index * 2, Taps * 2);
                    float left = 0, right = 0;
                    for (int tap = 0; tap < Taps; tap++)
                    {
                        float weight = from[tap] + (to[tap] - from[tap]) * blend;
                        left += samples[tap * 2] * weight;
                        right += samples[tap * 2 + 1] * weight;
                    }
                    gain += gainStep;
                    output[i * 2] = left * gain;
                    output[i * 2 + 1] = right * gain;
                }
                gain = newGain;
                position = Math.Min(position + frames * step, written);
                return position;
            }
        }

        /// <summary>Passes over sound without playing it, while there are no speakers.</summary>
        public void Skip(double seconds)
        {
            lock (sync)
                position = Math.Min(position + seconds * inputRate, written);
        }

        private void CopyToWindow(long first, int length)
        {
            if (window.Length < length * 2)
                window = new float[length * 2];
            for (int i = 0; i < length; i++)
            {
                long at = first + i;
                bool exists = at >= 0 && at < written;
                int index = exists ? (int)(at % capacity) * 2 : 0;
                window[i * 2] = exists ? ring[index] : 0;
                window[i * 2 + 1] = exists ? ring[index + 1] : 0;
            }
        }

        /// <summary>Low-pass filters (sinc with a Kaiser window), one per position between two samples.</summary>
        private static float[] CreateKernel(double cutoff)
        {
            const double beta = 8;
            var result = new float[(Phases + 1) * Taps];
            var weights = new double[Taps];
            for (int phase = 0; phase <= Phases; phase++)
            {
                double sum = 0;
                for (int tap = 0; tap < Taps; tap++)
                {
                    double x = tap - (Taps / 2 - 1) - (double)phase / Phases;
                    double edge = x / (Taps / 2);
                    double sinc = x == 0 ? 1 : Math.Sin(Math.PI * x * cutoff) / (Math.PI * x * cutoff);
                    weights[tap] = Math.Abs(edge) > 1 ? 0 : sinc * Bessel(beta * Math.Sqrt(1 - edge * edge));
                    sum += weights[tap];
                }
                for (int tap = 0; tap < Taps; tap++)
                    result[phase * Taps + tap] = (float)(weights[tap] / sum);
            }
            return result;
        }

        private static double Bessel(double x)
        {
            double sum = 1, term = 1;
            for (int k = 1; k < 30; k++)
            {
                term *= x / (2 * k) * (x / (2 * k));
                sum += term;
            }
            return sum;
        }
    }
}
