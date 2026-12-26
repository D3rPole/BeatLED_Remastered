namespace BeatLED_Remastered.Services
{
    /// <summary>How fast the rhythm of the current part feels compared with the rest of the song.</summary>
    public enum SongPart { Normal, HalfTime, DoubleTime }

    /// <summary>
    /// Finds parts of a song whose rhythm feels half or twice as fast as usual, while the tempo stays the same.
    /// Used by <see cref="BeatTracker"/>. Not thread safe.
    /// <para>
    /// Twice per second it measures how the last 12 seconds of the onset curves (everything, bass, snare range)
    /// repeat at fractions and multiples of a beat, and turns that into one number: 1 more means an octave faster.
    /// That number says little by itself, as every song has its own, so it is compared with the median of the
    /// song so far.
    /// </para><para>
    /// It is kept for several octaves of the tempo. So when the tracker corrects its own half or double tempo,
    /// nothing has changed here and no part is reported.
    /// </para>
    /// </summary>
    public sealed class PartTracker
    {
        private const double WindowSeconds = 12;
        public const double IntervalSeconds = 0.5;
        /// <summary>Measurements needed before a part is compared with the song, and remembered at most (3 minutes).</summary>
        private const int MinMeasurements = 33, MaxMeasurements = 360;
        /// <summary>The octaves that are measured, as multiples of the tempo folded into <see cref="FoldBpm"/> to twice that.</summary>
        private static readonly double[] Octaves = [0.5, 1, 2, 4];
        private const double FoldBpm = 70;

        /// <summary>
        /// Shifts in beats, and what repeating after them says about the speed for each curve. Fitted to 149 songs, by
        /// comparing songs an octave apart with how much the values vary inside one song.
        /// </summary>
        private static readonly double[] Shifts = [0.125, 0.25, 0.375, 0.5, 0.75, 1, 1.5, 2, 3, 4];
        private static readonly double[][] Weights =
        [
            [0.212, 0.948, 0.631, 0.177, 1.042, -0.178, -0.317, -0.285, -0.052, 0.156],
            [-0.222, 0.605, 0.882, 0.910, 0.672, -0.280, 0.299, -0.088, 0.021, -0.266],
            [0.018, 0.296, 0.126, 0.324, -0.072, 0.063, -0.259, -0.015, 0.056, 0.064],
        ];

        /// <summary>
        /// Change needed for a part, and to stay in it. Rather high: most parts are missed, but a wrong one shows on
        /// the lights.
        /// </summary>
        private const double EnterChange = 1.1, StayChange = 0.66;
        private const double EnterSeconds = 4, LeaveSeconds = 1.5, SmoothingSeconds = 3;
        /// <summary>Bass and snare have to be about as strong as usual (log units), otherwise it is just a break.</summary>
        private const double MaxQuieter = 0.7;

        private readonly double framesPerSecond;
        private readonly int length;
        private readonly double[][] curves;
        // One list per octave, then bass and snare strength.
        private readonly Queue<double>[] history = new Queue<double>[Octaves.Length + 2];
        private readonly double[] current = new double[Octaves.Length + 2];
        private readonly double[] smoothed = new double[Octaves.Length + 2];
        private readonly double[] change = new double[Octaves.Length + 2];
        private bool isSmoothed;
        private double foldedBpm;
        private SongPart candidate;
        private double candidateSeconds;

        public SongPart Part { get; private set; }

        /// <param name="historyLength">Frames that the sources of <see cref="Update"/> hold.</param>
        public PartTracker(double framesPerSecond, int historyLength)
        {
            this.framesPerSecond = framesPerSecond;
            length = Math.Min((int)Math.Round(WindowSeconds * framesPerSecond), historyLength);
            curves = [new double[length], new double[length], new double[length]];
            for (int i = 0; i < history.Length; i++)
                history[i] = new Queue<double>(MaxMeasurements + 1);
        }

        /// <summary>Forgets the song.</summary>
        public void Reset()
        {
            foreach (var values in history)
                values.Clear();
            isSmoothed = false;
            foldedBpm = 0;
            Leave();
        }

        /// <summary>Back to normal, but what is usual in this song stays known.</summary>
        public void Leave()
        {
            Part = candidate = SongPart.Normal;
            candidateSeconds = 0;
        }

        /// <param name="sources">Ring buffers of the onsets: everything, bass and snare range.</param>
        /// <param name="frameCount">Frames written so far.</param>
        public void Update(double[][] sources, long frameCount, double bpm)
        {
            if (frameCount < length)
                return;

            double folded = bpm;
            while (folded >= 2 * FoldBpm)
                folded /= 2;
            // Compared on a circle of one octave: 71 and 139 are nearly the same tempo.
            double distance = foldedBpm > 0 ? Math.Log2(folded / foldedBpm) : 0;
            distance -= Math.Round(distance);
            if (Math.Abs(distance) > 0.06)
                Reset(); // another tempo, probably another song
            if (foldedBpm == 0)
                foldedBpm = folded;
            else
                foldedBpm *= Math.Pow(2, distance);

            for (int i = 0; i < sources.Length; i++)
            {
                double mean = Prepare(sources[i], frameCount, curves[i]);
                if (i > 0)
                    current[Octaves.Length + i - 1] = Math.Log(mean + 0.0004);
            }
            for (int i = 0; i < Octaves.Length; i++)
                current[i] = Speed(foldedBpm * Octaves[i]);

            double smoothing = isSmoothed ? 1 - Math.Exp(-IntervalSeconds / SmoothingSeconds) : 1;
            isSmoothed = true;
            for (int i = 0; i < history.Length; i++)
            {
                history[i].Enqueue(current[i]);
                if (history[i].Count > MaxMeasurements)
                    history[i].Dequeue();
                smoothed[i] += (current[i] - smoothed[i]) * smoothing;
                change[i] = smoothed[i] - Median(history[i]);
            }
            if (history[0].Count >= MinMeasurements)
                Decide(bpm);
        }

        private void Decide(double bpm)
        {
            // The octave the song runs at now. Half time shows one octave below it, double time at it.
            int octave = (int)Math.Clamp(Math.Round(Math.Log2(bpm / foldedBpm)) + 1, 1, Octaves.Length - 1);
            bool hasDrums = change[Octaves.Length] > -MaxQuieter && change[Octaves.Length + 1] > -MaxQuieter;
            var found = SongPart.Normal;
            if (hasDrums && change[octave - 1] < -(Part == SongPart.HalfTime ? StayChange : EnterChange))
                found = SongPart.HalfTime;
            else if (hasDrums && change[octave] > (Part == SongPart.DoubleTime ? StayChange : EnterChange))
                found = SongPart.DoubleTime;

            if (found == Part)
            {
                candidate = Part;
                candidateSeconds = 0;
                return;
            }
            if (found != candidate)
            {
                candidate = found;
                candidateSeconds = 0;
            }
            candidateSeconds += IntervalSeconds;
            if (candidateSeconds >= (Part == SongPart.Normal ? EnterSeconds : LeaveSeconds))
            {
                Part = candidate;
                candidateSeconds = 0;
            }
        }

        /// <summary>Copies the last seconds, average removed, single huge onsets limited and slightly blurred. Returns the average.</summary>
        private double Prepare(double[] source, long frameCount, double[] target)
        {
            double sum = 0, squares = 0;
            for (int i = 0; i < length; i++)
            {
                double value = source[(frameCount - length + i) % source.Length];
                sum += value;
                squares += value * value;
            }
            double mean = sum / length;
            double limit = mean + 4 * Math.Sqrt(Math.Max(squares / length - mean * mean, 1e-12));
            double At(int i) => Math.Min(source[(frameCount - length + Math.Clamp(i, 0, length - 1)) % source.Length], limit) - mean;
            for (int i = 0; i < length; i++)
                target[i] = 0.5 * At(i) + 0.25 * (At(i - 1) + At(i + 1));
            return mean;
        }

        /// <summary>How fast the rhythm is, seen from this tempo. Only differences matter.</summary>
        private double Speed(double tempo)
        {
            double beat = 60 / tempo * framesPerSecond;
            double speed = 0;
            for (int i = 0; i < curves.Length; i++)
            {
                for (int k = 0; k < Shifts.Length; k++)
                {
                    double shift = Shifts[k] * beat;
                    int lower = (int)shift;
                    double from = Correlation(curves[i], lower), to = Correlation(curves[i], lower + 1);
                    speed += Weights[i][k] * (from + (to - from) * (shift - lower));
                }
            }
            return speed;
        }

        private static double Correlation(double[] curve, int shift)
        {
            double product = 0, first = 1e-9, second = 1e-9;
            for (int i = shift; i < curve.Length; i++)
            {
                product += curve[i] * curve[i - shift];
                first += curve[i] * curve[i];
                second += curve[i - shift] * curve[i - shift];
            }
            return product / Math.Sqrt(first * second);
        }

        private static double Median(Queue<double> values)
        {
            double[] sorted = [.. values];
            Array.Sort(sorted);
            return sorted[sorted.Length / 2];
        }
    }
}
