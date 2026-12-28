using NAudio.Dsp;

namespace BeatLED_Remastered.Services
{
    /// <summary>
    /// What <see cref="LightshowModel"/> hears: 50 times per second the spectrum in 40 bands, the place in the beat and
    /// the energy. Not thread safe, time is counted in samples.
    /// <para>
    /// The model was trained with exactly these numbers. After any change here, in <see cref="BeatTracker"/> or in
    /// <see cref="EnergyTracker"/> that moves them, it has to be trained again.
    /// </para>
    /// </summary>
    public sealed class LightshowFeatures
    {
        public const int FramesPerSecond = 50;
        /// <summary>Spectra per frame. Hits are shorter than a frame.</summary>
        private const int Parts = 2;
        private const int Bands = 40;
        private const int Others = 6;
        public const int Count = Parts * Bands + Others;
        /// <summary>Places of two of the values.</summary>
        internal const int HasTempoIndex = Parts * Bands + 2, TempoIndex = HasTempoIndex + 1;

        private const double MinFrequency = 35, MaxFrequency = 15000;
        /// <summary>The loudest value is forgotten to 1/e in this time.</summary>
        private const double LoudnessSeconds = 6;

        private readonly int hop, length, exponent;
        private readonly float[] window, samples;
        private readonly Complex[] spectrum;
        private readonly double[] magnitudes;
        private readonly (int First, float[] Weights)[] bands = new (int, float[])[Bands];
        private int samplePosition, samplesUntilPart;
        private long part;
        private double loudness;
        private readonly float[] values = new float[Count];

        /// <summary>Samples processed so far.</summary>
        public long Position { get; private set; }

        /// <summary>Called for each frame with its position and its values, which are only valid during the call.</summary>
        public event Action<long, float[]>? Frame;

        public LightshowFeatures(int sampleRate)
        {
            hop = sampleRate / (Parts * FramesPerSecond);
            // About 46 ms at every sample rate.
            exponent = (int)Math.Round(Math.Log2(sampleRate * 0.045));
            length = 1 << exponent;
            samples = new float[length];
            spectrum = new Complex[length];
            magnitudes = new double[length / 2];
            window = new float[length];
            for (int i = 0; i < length; i++)
                window[i] = (float)(0.5 * (1 - Math.Cos(2 * Math.PI * i / length)));
            samplesUntilPart = length;

            double binWidth = (double)sampleRate / length;
            double step = Math.Pow(MaxFrequency / MinFrequency, 1.0 / (Bands - 1));
            for (int band = 0; band < Bands; band++)
            {
                double center = MinFrequency * Math.Pow(step, band);
                double width = Math.Max(center * (step - 1), binWidth);
                int first = Math.Max((int)Math.Ceiling((center - width) / binWidth), 0);
                int last = Math.Min((int)((center + width) / binWidth), magnitudes.Length - 1);
                first = Math.Min(first, last);
                var weights = new float[last - first + 1];
                for (int i = 0; i < weights.Length; i++)
                    weights[i] = (float)Math.Max(1 - Math.Abs((first + i) * binWidth - center) / width, 1e-3);
                float sum = weights.Sum();
                bands[band] = (first, Array.ConvertAll(weights, weight => weight / sum));
            }
        }

        /// <param name="beats">Has already processed this audio, and so has the energy.</param>
        public void Process(ReadOnlySpan<float> audio, BeatTracker beats, EnergyTracker energy)
        {
            foreach (float sample in audio)
            {
                samples[samplePosition] = sample;
                samplePosition = (samplePosition + 1) % length;
                Position++;
                if (--samplesUntilPart > 0)
                    continue;

                samplesUntilPart = hop;
                int index = (int)(part++ % Parts);
                Measure(values.AsSpan(index * Bands, Bands));
                if (index < Parts - 1)
                    continue;

                double beat = 2 * Math.PI * beats.Phase;
                bool hasTempo = beats.HasTempo;
                var others = values.AsSpan(Parts * Bands);
                others[0] = hasTempo ? (float)Math.Sin(beat) : 0;
                others[1] = hasTempo ? (float)Math.Cos(beat) : 0;
                others[2] = hasTempo ? 1 : 0;
                others[3] = hasTempo ? (float)Math.Log2(beats.Bpm / 140.0) : 0;
                others[4] = (float)(2 * energy.Energy - 1);
                others[5] = (float)Math.Clamp(Math.Log10(loudness + 1e-6) / 3 + 1, -1, 1);
                Frame?.Invoke(Position - (length + hop) / 2, values);
            }
        }

        private void Measure(Span<float> levels)
        {
            for (int i = 0; i < length; i++)
            {
                spectrum[i].X = samples[(samplePosition + i) % length] * window[i];
                spectrum[i].Y = 0;
            }
            FastFourierTransform.FFT(true, exponent, spectrum);

            double sum = 0;
            for (int i = 0; i < magnitudes.Length; i++)
            {
                magnitudes[i] = Math.Sqrt(spectrum[i].X * spectrum[i].X + spectrum[i].Y * spectrum[i].Y);
                sum += magnitudes[i];
            }
            double decay = Math.Exp(-1 / (LoudnessSeconds * Parts * FramesPerSecond));
            loudness = Math.Max(Math.Max(sum / magnitudes.Length, loudness * decay), 1e-6);

            for (int band = 0; band < Bands; band++)
            {
                var (first, weights) = bands[band];
                double level = 0;
                for (int i = 0; i < weights.Length; i++)
                    level += weights[i] * magnitudes[first + i];
                levels[band] = (float)(Math.Log(1 + 10 * level / loudness) / 3 - 0.5);
            }
        }
    }
}
