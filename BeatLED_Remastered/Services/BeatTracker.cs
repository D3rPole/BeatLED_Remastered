using NAudio.Dsp;

namespace BeatLED_Remastered.Services
{
    /// <summary>
    /// Finds the tempo and the beats of live audio. Time is counted in samples, so the result does not
    /// depend on when or in which block sizes the audio arrives. Not thread safe.
    /// <para>
    /// 1. Onset curve: 100 times per second, how much new sound starts in any frequency band. Logarithmic,
    ///    so a quiet hi-hat or a chord change counts too, not only a loud kick.<br/>
    /// 2. Tempo: the onset curve of the last seconds is compared with itself, shifted by 1 to 8 beats of every
    ///    possible tempo. The tempo at which the rhythm repeats best wins, no matter how loud the single beats
    ///    are. Whether the music is really twice as fast as that is judged separately.<br/>
    /// 3. Beats: the onset curve is folded at that tempo to see where in the period the beats lie. A clock
    ///    running at the tempo is steered towards it and announces the beats, so they also continue through
    ///    a break or a missing kick. If the rhythm stays away for longer, the clock keeps the last tempo and
    ///    <see cref="IsLost"/> is set until a rhythm is found again. Only silence ends the beat.
    /// </para>
    /// </summary>
    public sealed class BeatTracker
    {
        public const double MinBpm = 70;
        public const double MaxBpm = 330;

        private const int FramesPerSecond = 100;
        private const int FFTLength = 2048;
        private const int BandCount = 36;
        /// <summary>Bands up to here (about 150 Hz) hold the kick and the bass.</summary>
        private const int LowBandCount = 6;
        /// <summary>Bands that hold most of a snare or clap (about 1 to 4 kHz).</summary>
        private const int FirstSnareBand = 14, LastSnareBand = 24;
        private const int HistoryLength = 12 * FramesPerSecond;
        /// <summary>Frames needed before the first estimate.</summary>
        private const int MinHistory = 4 * FramesPerSecond;
        private const int AnalysisInterval = FramesPerSecond / 5;
        private const double AnalysisSeconds = (double)AnalysisInterval / FramesPerSecond;

        /// <summary>Tempos up to here are judged on their own, faster ones by their half and <see cref="DoubleWeights"/>.</summary>
        private const double MaxPlainBpm = 200;
        /// <summary>Tempos from here on may also be recognized as the double of a slower one.</summary>
        private const double MinDoubledBpm = 176;
        /// <summary>Candidates per octave; about 0.5 % apart.</summary>
        private const double CandidatesPerOctave = 138.65;
        private const int CandidateCount = 311;
        /// <summary>Most music lies around this tempo; decides between a tempo and its half or double.</summary>
        private const double PreferredBpm = 150;
        private const double PreferenceWeight = 4;

        /// <summary>
        /// Shifts in beats at which the rhythm is compared with itself, and how much each one says about the
        /// tempo. Music repeats after 1, 2, 4 and 8 beats; repeating after a third of a beat instead means that
        /// the candidate is a multiple of 3/2 off, the most common mistake. The weights were fitted to 70 songs
        /// with known tempo (87 % right from a single look, also on 70 other songs).
        /// </summary>
        private static readonly (double Beats, double Weight)[] RepeatWeights =
        [
            (0.25, -1.2), (1.0 / 3, -1.3), (0.5, 1.0), (2.0 / 3, -2.6), (0.75, 1.7), (1, 4.4),
            (1.5, 2.3), (2, 4.4), (3, 3.3), (4, 4.4), (6, 2.8), (8, 5.8),
        ];

        /// <summary>
        /// Tells whether a rhythm is really twice as fast, which <see cref="RepeatWeights"/> cannot: a fast song also
        /// repeats at half its tempo, and there it lies closer to <see cref="PreferredBpm"/>. Shifts are in beats of
        /// the slower tempo. Its fractions say yes, as they are whole and half beats of the fast one. Fitted to
        /// 1200 songs, checked on 259 others.
        /// </summary>
        private static readonly (double Beats, double Weight)[] DoubleWeights =
        [
            (0.125, 4.2), (0.25, 4.5), (0.375, 2.8), (0.5, 3.9), (0.75, 2.4), (1, -1.7),
        ];
        /// <summary>The slower that tempo is, the more likely the music is twice as fast: log odds per octave, and where they start.
        /// Both are stricter than the fit: slow songs are far more common than fast ones, and reading them twice as fast
        /// is the worse mistake.</summary>
        private const double DoubleTempoWeight = -5.0, DoubleTempoCenter = 120, DoubleBias = -2.4;
        /// <summary>Single passages mislead here, so this is averaged for longer than the rest.</summary>
        private const double DoubleSeconds = 12;

        /// <summary>How much more likely another tempo has to be before it replaces the current one (log odds), and for how long.</summary>
        private const double SwitchMargin = 0.7, SwitchSeconds = 1;
        /// <summary>The same once a tempo has held for a while: fills and breaks should not throw it off.</summary>
        private const double SettledMargin = 1.5, SettledSwitchSeconds = 3, SettleSeconds = 15;
        /// <summary>How far back the position of the beats is judged. Without this the clock follows every fill.</summary>
        private const double EvidenceSeconds = 20;

        /// <summary>Repetition needed to accept a rhythm, and to keep it.</summary>
        private const double LockConfidence = 0.16, UnlockConfidence = 0.08;
        /// <summary>The same as <see cref="UnlockConfidence"/>, but once the rhythm has been clear: then a weak one means it is gone.</summary>
        private const double ClearUnlockConfidence = 0.12;
        /// <summary>
        /// Repetition from which tempo and beats are remembered. In a break they follow noise for some seconds before
        /// the tracker counts as lost; then it returns to these.
        /// </summary>
        private const double ClearConfidence = 0.35;
        /// <summary>How long the rhythm may stay away before the tracker counts as lost: for a new and for a settled tempo.</summary>
        private const double UnlockSeconds = 3, SettledUnlockSeconds = 8;
        /// <summary>Repetition, and for how long, that another tempo needs to replace the one kept while lost.</summary>
        private const double ReplaceConfidence = 0.3, ReplaceSeconds = 3;
        private const int PhaseBins = 64;
        /// <summary>Digital silence of this length ends the rhythm.</summary>
        private const int SilenceSeconds = 2;
        private const float SilenceLevel = 1e-5f;
        /// <summary>Time from a sound's start until it shows up in the onset curve.</summary>
        private const double OnsetDelaySeconds = 0.01;

        private readonly int sampleRate;
        private readonly int hop;
        private readonly double framesPerSecond;

        private readonly float[] window = new float[FFTLength];
        private readonly float[] samples = new float[FFTLength];
        private readonly Complex[] spectrum = new Complex[FFTLength];
        private int samplePosition;
        private int samplesUntilFrame;

        private readonly double[] bandEdges = new double[BandCount + 1];
        private double[] bands = new double[BandCount], bands1 = new double[BandCount], bands2 = new double[BandCount];
        private double loudness;

        // Ring buffers with one entry per frame.
        private readonly double[] onsets = new double[HistoryLength];
        private readonly double[] lowOnsets = new double[HistoryLength];
        private readonly double[] snareOnsets = new double[HistoryLength];
        private long frameCount;

        private readonly double[] candidates = new double[CandidateCount];
        private readonly double[] scores = new double[CandidateCount];
        // Per candidate: the score judged on its own, that of its half, and how likely the double of that half is.
        private readonly double[] plainScores = new double[CandidateCount];
        private readonly double[] halfScores = new double[CandidateCount];
        private readonly double[] doubleOdds = new double[CandidateCount];
        private double[] curve = [];
        private int challenger = -1;
        private double challengerSeconds;
        private double unlockedSeconds;
        private int foundInRow;
        private int silentSamples;

        private double phase;
        private bool isPhaseKnown;
        private double framesSinceBeat;
        private double offPhaseSeconds;
        /// <summary>Beat profile averaged over a long time, index = distance from the clock's beat.</summary>
        private readonly double[] evidence = new double[PhaseBins];
        private double evidenceSeconds;
        private double tempoSeconds;
        private double bpm;
        // Tempo and clock from when the rhythm was last clear. The clock runs on.
        private double clearBpm;
        private double clearPhase;

        private readonly PartTracker partTracker;
        private readonly double[][] partSources;
        private const int PartInterval = (int)(PartTracker.IntervalSeconds * FramesPerSecond);

        /// <summary>Raised for every beat, while <see cref="Process"/> runs.</summary>
        public event Action? Beat;

        /// <summary>Tempo in beats per minute, 0 until a steady rhythm is found. Kept while <see cref="IsLost"/>.</summary>
        public double Bpm => HasTempo ? bpm : 0;
        public bool HasTempo { get; private set; }
        /// <summary>The rhythm is not heard any more: tempo and beats just continue from before.</summary>
        public bool IsLost { get; private set; }
        /// <summary>How clearly the rhythm repeats, 0..1.</summary>
        public double Confidence { get; private set; }
        /// <summary>Position between the last beat (0) and the next one (1).</summary>
        public double Phase => HasTempo ? Math.Clamp(phase, 0, 1) : 0;

        /// <summary>Whether the current part feels half or twice as fast as the song usually does. The tempo stays the same.</summary>
        public SongPart Part => HasTempo && !IsLost ? partTracker.Part : SongPart.Normal;

        public BeatTracker(int sampleRate)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(sampleRate, 8000);
            this.sampleRate = sampleRate;
            hop = sampleRate / FramesPerSecond;
            framesPerSecond = (double)sampleRate / hop;
            samplesUntilFrame = hop;
            partTracker = new PartTracker(framesPerSecond, HistoryLength);
            partSources = [onsets, lowOnsets, snareOnsets];

            for (int i = 0; i < FFTLength; i++)
                window[i] = (float)(0.5 * (1 - Math.Cos(2 * Math.PI * i / FFTLength)));

            double top = Math.Min(14000, sampleRate * 0.45);
            for (int i = 0; i <= BandCount; i++)
            {
                // Mel scale: narrow bands in the bass, wide ones in the treble.
                double mel = Mel(30) + (Mel(top) - Mel(30)) * i / BandCount;
                bandEdges[i] = 700 * (Math.Pow(10, mel / 2595) - 1) * FFTLength / sampleRate;
            }

            for (int i = 0; i < CandidateCount; i++)
                candidates[i] = MinBpm * Math.Pow(2, i / CandidatesPerOctave);

            static double Mel(double frequency) => 2595 * Math.Log10(1 + frequency / 700);
        }

        /// <summary>Forgets everything, e.g. after a pause.</summary>
        public void Reset()
        {
            Array.Clear(samples);
            Array.Clear(bands);
            Array.Clear(bands1);
            Array.Clear(bands2);
            Array.Clear(onsets);
            Array.Clear(lowOnsets);
            Array.Clear(snareOnsets);
            Array.Clear(scores);
            Array.Clear(plainScores);
            Array.Clear(halfScores);
            Array.Clear(doubleOdds);
            samplePosition = 0;
            samplesUntilFrame = hop;
            frameCount = 0;
            loudness = 0;
            ForgetTempo();
        }

        public void Process(ReadOnlySpan<float> audio)
        {
            foreach (float sample in audio)
            {
                silentSamples = Math.Abs(sample) < SilenceLevel ? silentSamples + 1 : 0;
                if (silentSamples == SilenceSeconds * sampleRate)
                    Reset();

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
            AddOnset();
            frameCount++;
            if (frameCount >= MinHistory && frameCount % AnalysisInterval == 0)
            {
                UpdateTempo();
                if (HasTempo && !IsLost)
                {
                    UpdatePhase();
                    if (Confidence >= ClearConfidence)
                        (clearBpm, clearPhase) = (bpm, phase);
                }
            }
            if (frameCount % PartInterval == 0)
            {
                if (HasTempo && !IsLost)
                    partTracker.Update(partSources, frameCount, bpm);
                else
                    partTracker.Leave();
            }
            AdvanceClock();
        }

        #region Onset curve

        private void AddOnset()
        {
            for (int i = 0; i < FFTLength; i++)
            {
                spectrum[i].X = samples[(samplePosition + i) % FFTLength] * window[i];
                spectrum[i].Y = 0;
            }
            FastFourierTransform.FFT(true, 11, spectrum);

            var next = bands2;
            double sum = 0;
            for (int band = 0; band < BandCount; band++)
            {
                next[band] = BandMagnitude(bandEdges[band], bandEdges[band + 1]);
                sum += next[band];
            }

            // Slow gain, so quiet playback gives the same curve as loud playback.
            double average = sum / BandCount;
            loudness = Math.Max(Math.Max(average, loudness * Math.Exp(-1 / (6 * framesPerSecond))), 1e-6);

            double onset = 0, low = 0, snare = 0;
            for (int band = 0; band < BandCount; band++)
            {
                next[band] = Math.Log(1 + 30 * next[band] / loudness);
                // Compared with the loudest neighbour two frames ago: vibrato and slides are no onsets.
                double before = bands1[band];
                if (band > 0) before = Math.Max(before, bands1[band - 1]);
                if (band < BandCount - 1) before = Math.Max(before, bands1[band + 1]);
                double rise = Math.Max(0, next[band] - before);
                onset += rise;
                if (band < LowBandCount)
                    low += rise;
                else if (band is >= FirstSnareBand and <= LastSnareBand)
                    snare += rise;
            }
            (bands2, bands1, bands) = (bands1, bands, next);

            int index = (int)(frameCount % HistoryLength);
            onsets[index] = onset / BandCount;
            lowOnsets[index] = low / LowBandCount;
            snareOnsets[index] = snare / (LastSnareBand - FirstSnareBand + 1);
        }

        private double BandMagnitude(double from, double to)
        {
            int first = (int)Math.Round(from), last = Math.Max((int)Math.Round(to), first + 1);
            double energy = 0;
            for (int i = first; i < last; i++)
                energy += spectrum[i].X * spectrum[i].X + spectrum[i].Y * spectrum[i].Y;
            return Math.Sqrt(energy / (last - first));
        }

        #endregion

        #region Tempo

        private void UpdateTempo()
        {
            curve = GetCurve(onsets, 6);
            double[] correlation = Autocorrelate(curve, (int)(8 * 60 / MinBpm * framesPerSecond) + 1);

            double smoothing = frameCount <= MinHistory ? 1 : 1 - Math.Exp(-AnalysisSeconds / 1.5);
            double doubleSmoothing = frameCount <= MinHistory ? 1 : 1 - Math.Exp(-AnalysisSeconds / DoubleSeconds);
            int best = 0;
            for (int i = 0; i < CandidateCount; i++)
            {
                double tempo = candidates[i];
                bool isPlain = tempo <= MaxPlainBpm;
                if (isPlain)
                    plainScores[i] += (Score(correlation, tempo) - plainScores[i]) * smoothing;
                scores[i] = isPlain ? plainScores[i] : double.NegativeInfinity;
                if (tempo >= MinDoubledBpm)
                {
                    halfScores[i] += (Score(correlation, tempo / 2) - halfScores[i]) * smoothing;
                    doubleOdds[i] += (DoubleOdds(correlation, tempo / 2) - doubleOdds[i]) * doubleSmoothing;
                    scores[i] = Math.Max(scores[i], halfScores[i] + doubleOdds[i]);
                }
                if (scores[i] > scores[best])
                    best = i;
            }

            if (IsLost)
            {
                FindAgain(correlation, best);
                return;
            }
            if (!HasTempo)
            {
                Confidence = Repetition(correlation, candidates[best]);
                if (!IsRhythm(Confidence))
                    return;
                HasTempo = true;
                SetTempo(best);
                return;
            }

            int current = FindPeakNear(bpm);
            Confidence += (Repetition(correlation, bpm) - Confidence) * smoothing;
            tempoSeconds += AnalysisSeconds;
            double settled = Math.Min(tempoSeconds / SettleSeconds, 1);
            // Counts down again instead of starting over, as noise lifts the confidence now and then.
            bool isWeak = Confidence < (clearBpm > 0 ? ClearUnlockConfidence : UnlockConfidence);
            unlockedSeconds = Math.Max(unlockedSeconds + (isWeak ? AnalysisSeconds : -AnalysisSeconds), 0);
            if (unlockedSeconds > UnlockSeconds + settled * (SettledUnlockSeconds - UnlockSeconds))
            {
                IsLost = true;
                if (clearBpm > 0)
                    (bpm, phase) = (clearBpm, clearPhase);
                foundInRow = 0;
                challenger = -1;
                return;
            }

            double margin = SwitchMargin + settled * (SettledMargin - SwitchMargin);
            double switchSeconds = SwitchSeconds + settled * (SettledSwitchSeconds - SwitchSeconds);
            // Another tempo has to be clearly better for a while, otherwise the estimate would flicker.
            if (scores[best] > scores[current] + margin && !IsSameTempo(candidates[best], bpm))
            {
                bool isSame = challenger >= 0 && IsSameTempo(candidates[best], candidates[challenger]);
                challengerSeconds = isSame ? challengerSeconds + AnalysisSeconds : 0;
                challenger = best;
                if (challengerSeconds >= switchSeconds)
                {
                    SetTempo(best);
                    return;
                }
            }
            else
            {
                challenger = -1;
            }

            double refined = Refine(curve, candidates[current]);
            bpm += (refined - bpm) * (1 - Math.Exp(-AnalysisSeconds / 0.7));
        }

        /// <summary>True once the repetition was high enough twice in a row.</summary>
        private bool IsRhythm(double repetition)
        {
            // With little audio, chance looks like rhythm more easily: ask for more.
            double required = LockConfidence * Math.Sqrt((double)HistoryLength / Math.Min(frameCount, HistoryLength));
            foundInRow = repetition >= required ? foundInRow + 1 : 0;
            return foundInRow >= 2;
        }

        /// <summary>Looks for a rhythm while the clock goes on at the old tempo, which wins if it fits about as well.</summary>
        private void FindAgain(double[] correlation, int best)
        {
            int current = FindPeakNear(bpm);
            bool isOld = scores[best] <= scores[current] + SwitchMargin || IsSameTempo(candidates[best], bpm);
            Confidence = Repetition(correlation, candidates[isOld ? current : best]);
            if (isOld)
            {
                challenger = -1;
                if (!IsRhythm(Confidence))
                    return;
            }
            else
            {
                // Noise repeats by chance now and then, but not clearly and at the same tempo for seconds.
                foundInRow = 0;
                bool isSame = challenger >= 0 && IsSameTempo(candidates[best], candidates[challenger]);
                challengerSeconds = isSame && Confidence >= ReplaceConfidence ? challengerSeconds + AnalysisSeconds : 0;
                challenger = best;
                if (challengerSeconds < ReplaceSeconds)
                    return;
            }

            IsLost = false;
            challenger = -1;
            challengerSeconds = unlockedSeconds = offPhaseSeconds = 0;
            if (isOld)
                ClearEvidence(); // the clock may have drifted, so judge the position of the beats anew
            else
                SetTempo(best);
        }

        private void SetTempo(int index)
        {
            double previous = bpm;
            bpm = Refine(curve, candidates[index]);
            tempoSeconds = 0;
            ClearEvidence();
            if (isPhaseKnown && IsSameTempo(bpm, 2 * previous))
                phase = Wrap(2 * phase); // every second beat stays where it was
            else
                isPhaseKnown = false; // set by the next phase estimate
            challenger = -1;
        }

        private static bool IsSameTempo(double a, double b) => Math.Abs(Math.Log(a / b)) < 0.04;

        private int FindPeakNear(double tempo)
        {
            int best = -1;
            for (int i = 0; i < CandidateCount; i++)
            {
                if (Math.Abs(Math.Log(candidates[i] / tempo)) < 0.03 && (best < 0 || scores[i] > scores[best]))
                    best = i;
            }
            return best;
        }

        /// <summary>
        /// The last seconds of an onset curve, oldest first: average removed, faded towards the past and
        /// with single huge onsets limited, so one crash does not outweigh the rhythm.
        /// </summary>
        private double[] GetCurve(double[] source, double memorySeconds)
        {
            int length = (int)Math.Min(frameCount, HistoryLength);
            var curve = new double[length];
            double sum = 0, weights = 0, squares = 0;
            for (int i = 0; i < length; i++)
            {
                double value = source[(frameCount - length + i) % HistoryLength];
                double weight = Math.Exp((i - length) / (memorySeconds * framesPerSecond));
                curve[i] = value;
                sum += weight * value;
                squares += weight * value * value;
                weights += weight;
            }
            double mean = sum / weights;
            double limit = mean + 4 * Math.Sqrt(Math.Max(squares / weights - mean * mean, 0));
            for (int i = 0; i < length; i++)
                curve[i] = (Math.Min(curve[i], limit) - mean) * Math.Exp((i - length) / (memorySeconds * framesPerSecond));
            return curve;
        }

        private static double[] Autocorrelate(double[] curve, int maxLag)
        {
            // Slightly blurred: people do not play exactly on the frame.
            var smooth = new double[curve.Length];
            for (int i = 0; i < curve.Length; i++)
                smooth[i] = 0.5 * curve[i] + 0.25 * (curve[Math.Max(i - 1, 0)] + curve[Math.Min(i + 1, curve.Length - 1)]);

            var result = new double[maxLag + 2];
            for (int lag = 0; lag < result.Length && lag < smooth.Length; lag++)
            {
                // Divided by the energy of both parts, so long lags are not at a disadvantage.
                double product = 0, first = 1e-12, second = 1e-12;
                for (int i = lag; i < smooth.Length; i++)
                {
                    product += smooth[i] * smooth[i - lag];
                    first += smooth[i] * smooth[i];
                    second += smooth[i - lag] * smooth[i - lag];
                }
                result[lag] = product / Math.Sqrt(first * second);
            }
            return result;
        }

        /// <summary>How likely a tempo is (log odds, only differences matter).</summary>
        private double Score(double[] correlation, double tempo)
        {
            double period = 60 / tempo * framesPerSecond;
            double octaves = Math.Log2(tempo / PreferredBpm);
            double score = -PreferenceWeight * octaves * octaves;
            foreach (var (beats, weight) in RepeatWeights)
                score += weight * CorrelationAt(correlation, beats * period);
            return score;
        }

        /// <summary>How likely the double of a tempo is compared with the tempo itself (log odds).</summary>
        private double DoubleOdds(double[] correlation, double tempo)
        {
            double period = 60 / tempo * framesPerSecond;
            double odds = DoubleBias + DoubleTempoWeight * Math.Log2(tempo / DoubleTempoCenter);
            foreach (var (beats, weight) in DoubleWeights)
                odds += weight * CorrelationAt(correlation, beats * period);
            return odds;
        }

        /// <summary>How well the curve repeats after 1, 2, 3 and 4 beats, 0..1.</summary>
        private double Repetition(double[] correlation, double tempo)
        {
            double period = 60 / tempo * framesPerSecond;
            double sum = 0;
            for (int beats = 1; beats <= 4; beats++)
                sum += CorrelationAt(correlation, beats * period);
            return Math.Clamp(sum / 4, 0, 1);
        }

        private double CorrelationAt(double[] correlation, double lag)
        {
            // Shortly after the start the long shifts are not covered yet; half the shift tells nearly the same.
            double longest = Math.Min(frameCount - framesPerSecond, correlation.Length - 2);
            while (lag > longest)
                lag /= 2;
            int lower = (int)lag;
            return correlation[lower] + (correlation[lower + 1] - correlation[lower]) * (lag - lower);
        }

        /// <summary>
        /// Exact tempo near a rough one: the one whose beats stay in step with the curve over the whole
        /// history. Much finer than whole frames would allow.
        /// </summary>
        private double Refine(double[] curve, double tempo)
        {
            const int Steps = 24;
            const double Range = 0.02;
            Span<double> power = stackalloc double[2 * Steps + 1];
            int best = 0;
            for (int i = 0; i < power.Length; i++)
            {
                power[i] = PulsePower(curve, tempo * (1 + Range * (i - Steps) / Steps));
                if (power[i] > power[best])
                    best = i;
            }

            double position = best;
            if (best > 0 && best < power.Length - 1)
            {
                double curvature = power[best - 1] - 2 * power[best] + power[best + 1];
                if (curvature < 0)
                    position += 0.5 * (power[best - 1] - power[best + 1]) / curvature;
            }
            return tempo * (1 + Range * (position - Steps) / Steps);
        }

        private double PulsePower(double[] curve, double tempo)
        {
            double power = 0;
            foreach (int harmonic in (ReadOnlySpan<int>)[1, 2, 4])
            {
                double step = 2 * Math.PI * harmonic * tempo / 60 / framesPerSecond;
                double cosStep = Math.Cos(step), sinStep = Math.Sin(step);
                double cos = 1, sin = 0, real = 0, imaginary = 0;
                foreach (double value in curve)
                {
                    real += value * cos;
                    imaginary += value * sin;
                    (cos, sin) = (cos * cosStep - sin * sinStep, sin * cosStep + cos * sinStep);
                }
                power += real * real + imaginary * imaginary;
            }
            return power;
        }

        private void ForgetTempo()
        {
            HasTempo = IsLost = false;
            partTracker.Reset();
            Confidence = 0;
            challenger = -1;
            foundInRow = 0;
            challengerSeconds = unlockedSeconds = offPhaseSeconds = 0;
            phase = clearPhase = clearBpm = 0;
            isPhaseKnown = false;
            ClearEvidence();
        }

        #endregion

        #region Beats

        private void ClearEvidence()
        {
            Array.Clear(evidence);
            evidenceSeconds = 0;
        }

        private void UpdatePhase()
        {
            // The bass counts extra: hi-hats often sit between the beats, kicks rarely do.
            var profile = new double[PhaseBins];
            Fold(GetCurve(onsets, 8), profile);
            Fold(GetCurve(lowOnsets, 8), profile);

            int best = 0;
            var smooth = new double[PhaseBins];
            for (int i = 0; i < PhaseBins; i++)
            {
                for (int k = -3; k <= 3; k++)
                    smooth[i] += profile[(i + k + PhaseBins) % PhaseBins] * (4 - Math.Abs(k));
                if (smooth[i] > smooth[best])
                    best = i;
            }

            double before = smooth[(best + PhaseBins - 1) % PhaseBins], after = smooth[(best + 1) % PhaseBins];
            double curvature = before - 2 * smooth[best] + after;
            double peak = best + (curvature < 0 ? 0.5 * (before - after) / curvature : 0);

            // The profile tells how long ago the beats were, in periods.
            double delay = OnsetDelaySeconds * bpm / 60;
            double target = Wrap(peak / PhaseBins + delay);

            if (!isPhaseKnown)
            {
                isPhaseKnown = true;
                phase = target;
                framesSinceBeat = phase * 60 / bpm * framesPerSecond;
                offPhaseSeconds = 0;
                return;
            }

            // Collect the profile relative to the clock: a plain average at first, later the last seconds count.
            evidenceSeconds = Math.Min(evidenceSeconds + AnalysisSeconds, EvidenceSeconds);
            double share = AnalysisSeconds / evidenceSeconds;
            double own = Wrap(phase - delay) * PhaseBins;
            int strongest = 0;
            for (int i = 0; i < PhaseBins; i++)
            {
                double bin = own + i;
                int lower = (int)bin;
                double value = smooth[lower % PhaseBins] + (smooth[(lower + 1) % PhaseBins] - smooth[lower % PhaseBins]) * (bin - lower);
                evidence[i] += (value - evidence[i]) * share;
                if (evidence[i] > evidence[strongest])
                    strongest = i;
            }

            double error = target - phase;
            error -= Math.Round(error);
            if (Math.Abs(error) < 0.15)
                phase += error * 0.2;

            // Move the clock only if the beats have been elsewhere for long, not just in this passage.
            double shift = (double)strongest / PhaseBins;
            shift -= Math.Round(shift);
            bool isElsewhere = Math.Abs(shift) >= 0.15 && evidence[strongest] > 1.3 * Math.Max(evidence[0], 0);
            offPhaseSeconds = isElsewhere ? offPhaseSeconds + AnalysisSeconds : 0;
            if (offPhaseSeconds > 2)
            {
                phase = Wrap(phase + shift);
                offPhaseSeconds = 0;
                ClearEvidence();
            }
        }

        /// <summary>Adds the curve to a profile over one beat; index = time before now, in periods.</summary>
        private void Fold(double[] curve, double[] profile)
        {
            double norm = 0;
            foreach (double value in curve)
                norm += value * value;
            if (norm <= 0)
                return;
            norm = 1 / Math.Sqrt(norm);

            double perFrame = bpm / 60 / framesPerSecond;
            for (int i = 0; i < curve.Length; i++)
            {
                double bin = Wrap((curve.Length - 1 - i) * perFrame) * PhaseBins;
                int lower = (int)bin % PhaseBins;
                double fraction = bin - Math.Floor(bin);
                profile[lower] += curve[i] * norm * (1 - fraction);
                profile[(lower + 1) % PhaseBins] += curve[i] * norm * fraction;
            }
        }

        private void AdvanceClock()
        {
            if (!HasTempo || !isPhaseKnown)
                return;

            clearPhase = Wrap(clearPhase + clearBpm / 60 / framesPerSecond);
            framesSinceBeat++;
            phase += bpm / 60 / framesPerSecond;
            if (phase < 1)
                return;

            phase -= 1;
            // A correction can move the clock back over a beat that was already announced.
            if (framesSinceBeat < 0.5 * 60 / bpm * framesPerSecond)
                return;
            framesSinceBeat = 0;
            Beat?.Invoke();
        }

        private static double Wrap(double value) => value - Math.Floor(value);

        #endregion
    }
}
