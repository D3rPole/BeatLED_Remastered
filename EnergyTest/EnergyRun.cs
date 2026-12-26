using BeatLED_Remastered.Services;

namespace EnergyTest
{
    /// <summary>
    /// Runs the app's <see cref="EnergyTracker"/> over a whole song as fast as possible and compares it with
    /// the energy in hindsight: the same values, but with the statistics of the whole song and without delay.
    /// </summary>
    public sealed class EnergyRun
    {
        private const int FramesPerSecond = 20;

        /// <summary>What the app shows, 20 values per second.</summary>
        public double[] Live { get; }
        /// <summary>What it would show if it already knew the song.</summary>
        public double[] Hindsight { get; }
        /// <summary>Seconds at which a drop was reported.</summary>
        public List<double> Drops { get; } = [];
        /// <summary>First frame with sound.</summary>
        public int Start { get; }
        /// <summary>Seconds from each clear change of the song until the live energy is halfway there.</summary>
        public List<double> RiseDelays { get; } = [];
        public List<double> FallDelays { get; } = [];

        public EnergyRun(Song song)
        {
            var tracker = new EnergyTracker(song.SampleRate);
            int hop = song.SampleRate / FramesPerSecond;
            int count = song.Samples.Length / hop;
            Live = new double[count];
            var measured = new double[EnergyTracker.Weights.Length][];
            for (int k = 0; k < measured.Length; k++)
                measured[k] = new double[count];

            int frame = 0;
            tracker.Drop += () => Drops.Add((double)frame / FramesPerSecond);
            for (; frame < count; frame++)
            {
                tracker.Process(song.Samples.AsSpan(frame * hop, hop));
                Live[frame] = tracker.Energy;
                for (int k = 0; k < measured.Length; k++)
                    measured[k][frame] = tracker.Measured[k];
            }

            var isSilent = FindSilence(measured[0]);
            Start = Math.Max(Array.IndexOf(isSilent, false), 0);
            Hindsight = GetHindsight(measured, isSilent);
            MeasureDelays();
        }

        /// <summary>Mean difference between live and hindsight, in seconds after the start of the sound.</summary>
        public double GetError(double from, double to)
        {
            int first = Math.Min(Start + (int)(from * FramesPerSecond), Live.Length);
            int last = (int)Math.Min(Start + to * FramesPerSecond, Live.Length);
            return first >= last ? double.NaN : Enumerable.Range(first, last - first).Average(i => Math.Abs(Live[i] - Hindsight[i]));
        }

        private static bool[] FindSilence(double[] loudness)
        {
            var isSilent = new bool[loudness.Length];
            double loudest = double.NegativeInfinity;
            for (int i = 0; i < loudness.Length; i++)
            {
                loudest = Math.Max(loudness[i], loudest - 0.1 / FramesPerSecond);
                isSilent[i] = loudness[i] < -70 || loudness[i] < loudest - 35;
            }
            return isSilent;
        }

        private static double[] GetHindsight(double[][] measured, bool[] isSilent)
        {
            const int Radius = 15; // averages 1.5 s, centered, so there is no delay
            int count = isSilent.Length;
            var sum = new double[count];
            for (int k = 0; k < measured.Length; k++)
            {
                var smooth = new double[count];
                for (int i = 0; i < count; i++)
                {
                    var near = Enumerable.Range(i - Radius, 2 * Radius + 1).Where(j => j >= 0 && j < count && !isSilent[j]);
                    smooth[i] = isSilent[i] ? 0 : near.Average(j => measured[k][j]);
                }

                var heard = smooth.Where((_, i) => !isSilent[i]).DefaultIfEmpty().ToArray();
                double mean = heard.Average();
                double deviation = Math.Sqrt(heard.Average(v => (v - mean) * (v - mean)));
                for (int i = 0; i < count; i++)
                    sum[i] += EnergyTracker.Weights[k] * (smooth[i] - mean) / Math.Max(deviation, EnergyTracker.MinDeviation[k]);
            }
            return sum.Select((v, i) => isSilent[i] ? 0 : EnergyTracker.ToEnergy(v)).ToArray();
        }

        private void MeasureDelays()
        {
            const int Side = 3 * FramesPerSecond, Apart = 4 * FramesPerSecond;
            const double ClearChange = 0.25;
            var change = new double[Live.Length];
            for (int i = Side; i < Live.Length - Side; i++)
                change[i] = Hindsight.AsSpan(i, Side).ToArray().Average() - Hindsight.AsSpan(i - Side, Side).ToArray().Average();

            for (int i = Side; i < Live.Length - Apart; i++)
            {
                int first = Math.Max(i - Apart, 0);
                var near = change.AsSpan(first, Math.Min(i + Apart, change.Length) - first);
                double size = Math.Abs(change[i]);
                bool isPeak = size >= ClearChange;
                for (int j = 0; j < near.Length && isPeak; j++)
                    isPeak = Math.Abs(near[j]) < size || (Math.Abs(near[j]) == size && first + j >= i);
                if (!isPeak)
                    continue;

                int sign = Math.Sign(change[i]);
                double before = Live.AsSpan(i - 40, 35).ToArray().Average();
                double after = Live.AsSpan(i + 40, 40).ToArray().Average();
                if ((after - before) * sign < 0.12)
                    continue; // the live energy does not see this change
                int reached = Enumerable.Range(i - 10, Apart).First(j => j >= i + 40 || (Live[j] - (before + after) / 2) * sign > 0);
                (sign > 0 ? RiseDelays : FallDelays).Add((double)(reached - i) / FramesPerSecond);
            }
        }
    }
}
