using NAudio.Dsp;

namespace BeatLED_Remastered.Services
{
    /// <summary>A new sound in the music.</summary>
    /// <param name="Position">Sample at which it starts.</param>
    /// <param name="Kick">How clearly it is a kick: 1 and more is one, just below is a close call.</param>
    /// <param name="Snare">The same for a snare or clap. A sound can be both.</param>
    /// <param name="Melody">The same for a note of a voice or an instrument.</param>
    /// <param name="Strength">Compared with the strongest sounds of the last seconds, 0..1.</param>
    /// <param name="HiHat">Like <paramref name="Kick"/> for a hi-hat, also one that sounds together with a drum. Only a rough guess.</param>
    public readonly record struct Hit(long Position, double Kick, double Snare, double Melody, double Strength, double HiHat = 0)
    {
        public bool IsDrum => Kick >= 1 || Snare >= 1;
    }

    /// <summary>
    /// Finds the drum hits and notes in live music, about 30 ms after they start. Time is counted in samples. Not
    /// thread safe.
    /// <para>
    /// 100 times per second it measures how much new sound starts in some frequency ranges. A peak of that is a hit,
    /// and the ranges tell what it is: a kick adds bass, a snare body and noise at once. Everything is compared with
    /// the loudest of the last seconds, so the volume does not matter.
    /// </para>
    /// <para>
    /// The limits were chosen with real songs whose drums had been separated from the rest: 66 % of the kicks and
    /// 73 % of the snares are found, and 63 and 64 % of the reported ones are right.
    /// Hi-hats are much harder to tell from voices and instruments: 50 % are found, and 37 % of the reported ones are right.
    /// </para>
    /// </summary>
    public sealed class HitDetector
    {
        private const int FramesPerSecond = 100;
        private const int History = 2048; // frames, a power of two, longer than the longest look-ahead
        /// <summary>The loudest value is forgotten to 1/e in this time.</summary>
        private const double PeakSeconds = 8;
        /// <summary>A peak must be the highest of the frames around it. The later ones are the delay of the detection.</summary>
        private const int FramesBefore = 3, FramesAfter = 3;

        // Frequency ranges.
        internal const int Low = 0, Body = 1, Mid = 2, Noise = 3, Wide = 4, High = 5, RangeCount = 6;
        private static readonly (double From, double To)[] Ranges = [(30, 130), (180, 450), (300, 2000), (1500, 6000), (100, 20000), (7000, 16000)];

        private readonly int sampleRate;
        private readonly int hop, length, exponent;
        private readonly float[] window, samples;
        private readonly Complex[] spectrum;
        private int samplePosition;
        private int samplesUntilFrame;
        private long frame;

        private readonly (int First, int Last)[] bins;
        /// <summary>Logarithmic spectrum of this frame and the two before.</summary>
        private readonly double[][] levels = new double[3][];
        private double loudness;

        // Ring buffers: per range, the new sound and the energy of each frame.
        private readonly double[][] rises = new double[RangeCount][], energies = new double[RangeCount][];
        private readonly double[] onsets = new double[History], volumes = new double[History];
        private readonly double[] risePeaks = new double[RangeCount], energyPeaks = new double[RangeCount];
        private double onsetPeak;

        /// <summary>Raised while <see cref="Process"/> runs, in order.</summary>
        public event Action<Hit>? Found;

        /// <summary>Samples processed so far.</summary>
        public long Position { get; private set; }

        public HitDetector(int sampleRate)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 8000);
            this.sampleRate = sampleRate;
            hop = sampleRate / FramesPerSecond;
            // About 23 ms at every sample rate.
            exponent = (int)Math.Round(Math.Log2(sampleRate * 0.0225));
            length = 1 << exponent;
            samples = new float[length];
            spectrum = new Complex[length];
            window = new float[length];
            for (int i = 0; i < length; i++)
                window[i] = (float)(0.5 * (1 - Math.Cos(2 * Math.PI * i / length)));
            samplesUntilFrame = length;

            bins = Array.ConvertAll(Ranges, range =>
            {
                int last = Math.Min((int)(range.To * length / sampleRate), length / 2 - 1);
                return (Math.Min((int)Math.Ceiling(range.From * length / sampleRate), last), last);
            });
            for (int i = 0; i < levels.Length; i++)
                levels[i] = new double[length / 2];
            for (int i = 0; i < RangeCount; i++)
            {
                rises[i] = new double[History];
                energies[i] = new double[History];
            }
        }

        public void Process(ReadOnlySpan<float> audio)
        {
            foreach (float sample in audio)
            {
                samples[samplePosition] = sample;
                samplePosition = (samplePosition + 1) % length;
                Position++;
                if (--samplesUntilFrame > 0)
                    continue;

                samplesUntilFrame = hop;
                Measure();
                FindHit();
                frame++;
            }
        }

        /// <summary>Loudness in dB between two positions of the last 20 seconds.</summary>
        public double GetVolume(long from, long to)
        {
            long last = Math.Min(ToFrame(to), frame - 1);
            long first = Math.Max(ToFrame(from), Math.Max(frame - History, 0));
            double sum = 0;
            for (long i = first; i <= last; i++)
                sum += volumes[i % History];
            return 10 * Math.Log10(sum / Math.Max(last - first + 1, 1) + 1e-10);
        }

        /// <summary>How much new sound starts in a range in these 20 ms, 0..1. Known for the last 20 seconds.</summary>
        internal double GetRise(int range, long position)
        {
            long index = ToFrame(position);
            return index >= frame ? 0 : Math.Min(Max(rises[range], index, Math.Min(index + 1, frame - 1)) / Math.Max(risePeaks[range], 0.01), 1);
        }

        /// <summary>
        /// Whether a noise starts at a position, more than at any time around it. Finds more hi-hats than <see cref="Hit.HiHat"/>,
        /// also without a hit, but more wrong ones. Only an input of the painter, which was trained with it.
        /// </summary>
        internal bool IsHiHat(long position, double least)
        {
            long index = ToFrame(position);
            double rise = GetRise(Noise, position) * risePeaks[Noise];
            return index + 5 < frame && rise >= least * risePeaks[Noise] && rise >= Max(rises[Noise], index - 4, index - 1) && rise > Max(rises[Noise], index + 2, index + 5);
        }

        // A frame stands for the middle of its samples.
        private long ToPosition(long index) => index * hop + length / 2;
        private long ToFrame(long position) => Math.Max((position - length / 2) / hop, 0);

        private void Measure()
        {
            for (int i = 0; i < length; i++)
            {
                spectrum[i].X = samples[(samplePosition + i) % length] * window[i];
                spectrum[i].Y = 0;
            }
            FastFourierTransform.FFT(true, exponent, spectrum);

            int index = (int)(frame % History);
            var level = levels[frame % 3];
            var before = levels[(frame + 1) % 3]; // two frames ago
            double sum = 0;
            for (int i = 0; i < level.Length; i++)
            {
                level[i] = Math.Sqrt(spectrum[i].X * spectrum[i].X + spectrum[i].Y * spectrum[i].Y);
                sum += level[i];
            }
            loudness = Math.Max(Math.Max(sum / level.Length, loudness * Math.Exp(-1.0 / (6 * FramesPerSecond))), 1e-6);

            for (int range = 0; range < RangeCount; range++)
            {
                double energy = 0;
                for (int i = bins[range].First; i <= bins[range].Last; i++)
                    energy += level[i] * level[i];
                energies[range][index] = Math.Sqrt(energy);
            }
            volumes[index] = Square(energies[Wide][index]) + Square(energies[Low][index]);

            for (int i = 0; i < level.Length; i++)
                level[i] = Math.Log(1 + 10 * level[i] / loudness);
            for (int range = 0; range < RangeCount; range++)
            {
                double rise = 0;
                if (frame >= 2)
                {
                    for (int i = bins[range].First; i <= bins[range].Last; i++)
                        rise += Math.Max(0, level[i] - before[i]);
                }
                rises[range][index] = rise / (bins[range].Last - bins[range].First + 1);
            }
            onsets[index] = rises[Wide][index] + 0.35 * rises[Low][index] + 0.3 * rises[Mid][index];

            static double Square(double value) => value * value;
        }

        private void FindHit()
        {
            long center = frame - FramesAfter;
            if (center < FramesBefore)
                return;

            double decay = Math.Exp(-1 / (PeakSeconds * FramesPerSecond));
            double onset = onsets[center % History];
            onsetPeak = Math.Max(Math.Max(onset, onsetPeak * decay), 0.01);
            for (int range = 0; range < RangeCount; range++)
            {
                risePeaks[range] = Math.Max(Math.Max(rises[range][center % History], risePeaks[range] * decay), 0.01);
                energyPeaks[range] = Math.Max(Math.Max(energies[range][center % History], energyPeaks[range] * decay), 1e-5);
            }

            double strength = onset / onsetPeak;
            if (strength < 0.1)
                return;
            for (long i = center - FramesBefore; i <= frame; i++)
            {
                double other = onsets[i % History];
                if (other > onset || (other == onset && i < center))
                    return;
            }

            double wide = Rise(Wide) / 0.2;
            double kick = Min(strength / 0.33, Energy(Low) / 0.6, EnergyJump(Low) / 0.33, wide);
            double snare = Min(strength / 0.3, Rise(Body) / 0.24, Rise(Noise) / 0.24, Math.Min(Energy(Noise) / 0.42, Energy(Body) / 0.5), wide / 1.6,
                Max(rises[Noise], center - 2, center + 2) / 0.5);
            double melody = Min(strength / 0.2, Rise(Mid) / 0.3, Energy(Mid) / 0.2);
            // Highs that start suddenly, and more of them than of the middle, where voices and instruments are.
            double hiHat = Min(Rise(High) / 0.3, Energy(High) / 0.1, EnergyJump(High) / 0.1,
                Max(rises[High], center - 2, center + 2) / Math.Max(0.9 * Max(rises[Mid], center - 2, center + 2), 1e-6));
            Found?.Invoke(new Hit(ToPosition(center), Math.Min(kick, 2), Math.Min(snare, 2), Math.Min(melody, 2), Math.Min(strength, 1), Math.Min(hiHat, 2)));

            double Rise(int range) => Max(rises[range], center - 2, center + 2) / risePeaks[range];
            double Energy(int range) => Max(energies[range], center, frame) / energyPeaks[range];
            // Natural logarithm of how much louder it got.
            double EnergyJump(int range)
            {
                double sum = 1e-7;
                for (long i = Math.Max(center - 6, 0); i <= center - 3; i++)
                    sum += energies[range][i % History] / 4;
                return Math.Log(Max(energies[range], center, frame) / sum);
            }
        }

        private static double Min(params ReadOnlySpan<double> values)
        {
            double min = double.PositiveInfinity;
            foreach (double value in values)
                min = Math.Min(min, value);
            return min;
        }

        private static double Max(double[] ring, long from, long to)
        {
            double max = 0;
            for (long i = Math.Max(from, 0); i <= to; i++)
                max = Math.Max(max, ring[i % History]);
            return max;
        }
    }
}
