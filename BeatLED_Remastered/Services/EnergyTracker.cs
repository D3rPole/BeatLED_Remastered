using NAudio.Dsp;

namespace BeatLED_Remastered.Services
{
    /// <summary>
    /// Tells how intense the music is right now compared to the rest of the song: low in a breakdown, high in a
    /// drop or a chorus. Time is counted in samples. Not thread safe.
    /// <para>
    /// Loudness, bass, treble and the number of new sounds are measured 20 times per second. Each is compared
    /// with its own average and usual variation over the last minute or so, because "intense" means something
    /// different in every song. It therefore needs some 20 seconds to get to know a song.
    /// </para>
    /// </summary>
    public sealed class EnergyTracker
    {
        private const int FramesPerSecond = 20;
        private const double FrameSeconds = 1.0 / FramesPerSecond;
        private const int FFTLength = 2048;
        private const int OnsetBands = 24;

        /// <summary>Weights of loudness, bass, treble and onsets.</summary>
        private static readonly double[] Weights = [0.4, 0.25, 0.2, 0.15];
        /// <summary>Smallest variation that counts, in dB (onsets: log units). Keeps even songs near the middle.</summary>
        private static readonly double[] MinDeviation = [1.5, 1.5, 1.5, 0.8];

        private const double MemorySeconds = 75;
        /// <summary>Until this much was heard, the estimate stays closer to the middle.</summary>
        private const double LearnSeconds = 15;
        /// <summary>After a pause, probably between two songs, only this much of the past still counts.</summary>
        private const double KeptAfterPauseSeconds = 8;
        private const double PauseSeconds = 1.5;

        private const double CalmLevel = 0.42, DropLevel = 0.62;
        private const double CalmSeconds = 1.5, DropWindowSeconds = 2.5, MinDropIntervalSeconds = 10;

        private readonly int sampleRate;
        private readonly int hop;
        private readonly float[] window = new float[FFTLength];
        private readonly float[] samples = new float[FFTLength];
        private readonly Complex[] spectrum = new Complex[FFTLength];
        private int samplePosition;
        private int samplesUntilFrame;

        private readonly double[] previousBands = new double[OnsetBands];
        private readonly double[] values = new double[4];
        private readonly double[] smooth = new double[4];
        private readonly double[] mean = new double[4];
        private readonly double[] variance = new double[4];
        private double loudest = double.NegativeInfinity;
        private double heardSeconds;
        private double silentSeconds;

        private double calmSeconds;
        private double sinceCalm = double.PositiveInfinity;
        private double sinceDrop = double.PositiveInfinity;

        /// <summary>0 calm to 1 intense, compared with the rest of the song. Usual parts of real songs are around 0.6 to 0.7.</summary>
        public double Energy { get; private set; } = 0.5;
        /// <summary>Raised when the music gets intense right after a calm part, while <see cref="Process"/> runs.</summary>
        public event Action? Drop;

        public EnergyTracker(int sampleRate)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 8000);
            this.sampleRate = sampleRate;
            hop = sampleRate / FramesPerSecond;
            samplesUntilFrame = FFTLength;
            for (int i = 0; i < FFTLength; i++)
                window[i] = (float)(0.5 * (1 - Math.Cos(2 * Math.PI * i / FFTLength)));
        }

        /// <summary>Tells that no audio arrived for a while: the next song may be a different one.</summary>
        public void Pause()
        {
            heardSeconds = Math.Min(heardSeconds, KeptAfterPauseSeconds);
            loudest = double.NegativeInfinity;
            calmSeconds = 0;
            sinceCalm = double.PositiveInfinity; // the start of a song is no drop
        }

        public void Process(ReadOnlySpan<float> audio)
        {
            foreach (float sample in audio)
            {
                samples[samplePosition] = sample;
                samplePosition = (samplePosition + 1) % FFTLength;
                if (--samplesUntilFrame > 0)
                    continue;

                samplesUntilFrame = hop;
                ProcessFrame();
            }
        }

        private void ProcessFrame()
        {
            Measure();

            loudest = Math.Max(values[0], loudest - 0.1 * FrameSeconds);
            bool isSilent = values[0] < -70 || values[0] < loudest - 35;
            double target = 0;
            if (isSilent)
            {
                // Silence is no calm part of the song: it must not shift what is usual.
                silentSeconds += FrameSeconds;
                if (silentSeconds >= PauseSeconds && silentSeconds < PauseSeconds + FrameSeconds)
                    Pause();
            }
            else
            {
                silentSeconds = 0;
                target = Compare();
            }

            Energy += (target - Energy) * (1 - Math.Exp(-FrameSeconds / (target > Energy ? 0.3 : 1.0)));
            DetectDrop(target);
        }

        /// <summary>Position of the current values within what was heard so far, 0..1.</summary>
        private double Compare()
        {
            bool isFirst = heardSeconds == 0;
            heardSeconds = Math.Min(heardSeconds + FrameSeconds, MemorySeconds);
            double share = FrameSeconds / heardSeconds;
            double smoothing = isFirst ? 1 : 1 - Math.Exp(-FrameSeconds / 0.8);

            double deviation = 0;
            for (int i = 0; i < values.Length; i++)
            {
                smooth[i] += (values[i] - smooth[i]) * smoothing;
                double difference = smooth[i] - mean[i];
                mean[i] += difference * share;
                variance[i] += (difference * difference - variance[i]) * share;
                deviation += Weights[i] * (smooth[i] - mean[i]) / Math.Max(Math.Sqrt(variance[i]), MinDeviation[i]);
            }
            deviation *= Math.Min(heardSeconds / LearnSeconds, 1);
            return 1 / (1 + Math.Exp(-1.6 * deviation));
        }

        private void DetectDrop(double level)
        {
            sinceDrop += FrameSeconds;
            sinceCalm += FrameSeconds;
            calmSeconds = level < CalmLevel ? calmSeconds + FrameSeconds : 0;
            if (calmSeconds >= CalmSeconds && heardSeconds >= LearnSeconds)
                sinceCalm = 0;

            if (level > DropLevel && sinceCalm < DropWindowSeconds && sinceDrop > MinDropIntervalSeconds)
            {
                sinceDrop = 0;
                sinceCalm = double.PositiveInfinity;
                Drop?.Invoke();
            }
        }

        private void Measure()
        {
            for (int i = 0; i < FFTLength; i++)
            {
                spectrum[i].X = samples[(samplePosition + i) % FFTLength] * window[i];
                spectrum[i].Y = 0;
            }
            FastFourierTransform.FFT(true, 11, spectrum);

            double bass = Power(20, 150), mid = Power(150, 2000), treble = Power(2000, 10000);
            values[0] = Decibel(0.3 * bass + mid + 3 * treble); // roughly how loud it sounds
            values[1] = Decibel(bass);
            values[2] = Decibel(treble);

            double onsets = 0;
            double from = 50;
            for (int i = 0; i < OnsetBands; i++, from *= 1.25)
            {
                double level = Math.Log(Power(from, from * 1.25) + 1e-7);
                onsets += Math.Max(0, level - previousBands[i]);
                previousBands[i] = level;
            }
            values[3] = onsets;

            static double Decibel(double power) => 10 * Math.Log10(power + 1e-10);
        }

        private double Power(double from, double to)
        {
            int last = Math.Min((int)(to * FFTLength / sampleRate), FFTLength / 2 - 1);
            double sum = 0;
            for (int i = (int)(from * FFTLength / sampleRate) + 1; i <= last; i++)
                sum += spectrum[i].X * spectrum[i].X + spectrum[i].Y * spectrum[i].Y;
            return sum;
        }
    }
}
