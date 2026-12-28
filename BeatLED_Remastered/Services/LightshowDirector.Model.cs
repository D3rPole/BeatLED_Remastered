namespace BeatLED_Remastered.Services
{
    /// <summary>
    /// The part of the show that a trained <see cref="LightshowModel"/> decides: when which group changes, and whether it
    /// stays on. Colors come from the look of the song part, and drops are found by the rules, as without it.
    /// <para>
    /// The model judges every moment anew, so close calls could go one way in this bar and the other way in the next.
    /// To keep the show regular, the last bars have a say in them.
    /// </para>
    /// </summary>
    public sealed partial class LightshowDirector
    {
        /// <summary>Look-ahead that a network needs beyond what it wants to hear: to calculate, and audio that arrives in bursts.</summary>
        private const double ModelReserveSeconds = 0.25;
        /// <summary>The look-ahead varies a little. Only with so much less does another network take over.</summary>
        private const double ModelToleranceSeconds = 0.1;
        private const double ModelGapSeconds = 0.09;
        /// <summary>How much the last bars count: in log odds for a moment, as a share for a group.</summary>
        private const double UsualWeight = 2, UsualGroupWeight = 0.5, UsualMemory = 0.35;
        /// <summary>
        /// Equal hits have equal chances for several groups. How much a fixed preference of each beat of the bar adds, so
        /// that they take turns, and how close to the best a group must be to change with it. In loud music, like a drop,
        /// closeness does not matter: there everything that the model wants may light up.
        /// </summary>
        private const double AccentWeight = 0.3, Closeness = 0.8;
        /// <summary>
        /// Many styles light one or two groups nearly always. On a strip the others would then stay dark, so this much of
        /// the difference between the groups is taken away.
        /// </summary>
        private const double Evenness = 0.85;
        private const double AverageMemory = 0.03;
        private const int FirstMomentsUntilUse = 16, MaxMomentsUntilUse = 256;
        /// <summary>How far a color must lean to one side to change it, and how much a group is preferred, compared with the bar before.</summary>
        private const double ColorMargin = 0.15, SameGroupBonus = 0.12;
        /// <summary>The music is loud from here on, see <see cref="loud"/>.</summary>
        private const double WildLoudness = 0.6;
        /// <summary>So long after a drop, groups are not held back for being lit more often than the others either.</summary>
        private const double WildDropSeconds = 12;
        /// <summary>Limit of a style that never turns the rings.</summary>
        private const double NoSpins = 50;
        /// <summary>Longest time that a group stays on.</summary>
        private const double MaxHoldSeconds = 4;
        /// <summary>A hit found this close to a moment tells exactly when it is.</summary>
        private const double SnapSeconds = 0.035;
        /// <summary>A moment is where the model is more certain than so many frames around it.</summary>
        private const int PeakFrames = 2;

        private sealed record Moment(long Position, double Beat, double Period, double Any, double Spin, float[] Changes, float[] Levels, float[] Stays, float[] Colors);

        private LightshowFeatures? features;
        private LightshowModelRunner? runner;
        private int network;
        private bool isModelAhead;
        private long featuresStart;
        private int style;
        /// <summary>Beats of the frames that the model has not judged yet.</summary>
        private readonly Queue<(double Beat, double Period)> frameBeats = new();
        private readonly List<Moment> moments = [];
        private int undecidedMoment;
        private long lastModelLit = long.MinValue / 2;
        private readonly int[] darkFrames = new int[GroupCount];

        /// <summary>How often each quarter beat of a bar was lit lately, and with which groups.</summary>
        private readonly double[] usual = new double[PatternLength];
        private readonly double[,] usualGroups = new double[PatternLength, GroupCount], usualColors = new double[PatternLength, GroupCount];
        /// <summary>What each quarter beat of the last bar had: the groups, and which of the two colors (-1, 1, or 0 for none).</summary>
        private readonly bool[,] lastGroups = new bool[PatternLength, GroupCount];
        private readonly int[,] lastSides = new int[PatternLength, GroupCount];
        /// <summary>Averages of this song, and those in use: they only change now and then, or groups would swap at any time.</summary>
        private readonly double[] averageGroups = new double[GroupCount], averageColors = new double[GroupCount],
            usedGroups = new double[GroupCount], usedColors = new double[GroupCount];
        private int momentsSinceUse, momentsUntilUse;
        private bool hasAverages;
        private long usualStep = long.MaxValue;
        private bool isStepLit;
        /// <summary>Which groups each beat of a bar prefers, -0.5..0.5, and the look they were made for.</summary>
        private readonly double[,] accents = new double[PatternLength / 4, GroupCount];
        private Look? accentLook;

        /// <summary>Decides what is lit when, null for the rules. Takes effect with the next audio.</summary>
        public LightshowModel? Model { get; set; }

        /// <summary>Style of the model for all songs, null for another one with each song.</summary>
        internal int? FixedStyle { get; set; }

        private void PrepareModel(double secondsAhead)
        {
            if (PreparePainter(secondsAhead) || PrepareComposer(secondsAhead))
                return;
            if (Model is null)
            {
                if (runner is not null)
                    StopModel();
                return;
            }
            // The one that hears the most of what the look-ahead allows.
            int best = 0;
            for (int i = 1; i < Model.NetworkCount; i++)
            {
                double tolerance = runner is not null && i == network ? ModelToleranceSeconds : 0;
                if (secondsAhead >= Model.GetAheadSeconds(i) + ModelReserveSeconds - tolerance)
                    best = i;
            }
            if (runner is not null && best == network)
                return;

            StopModel();
            network = best;
            isModelAhead = best > 0;
            runner = new LightshowModelRunner(Model, sampleRate, best);
            runner.Frame += OnFrame;
            features = new LightshowFeatures(sampleRate);
            featuresStart = Position;
            features.Frame += (position, values) =>
            {
                double period = beats.HasTempo ? 60 / beats.Bpm : 0.5;
                position += featuresStart;
                frameBeats.Enqueue((beats.HasTempo ? beatCount + beats.Phase - ToSeconds(Position - position) / period : double.NaN, period));
                runner.Process(position, values);
            };
            PickStyle();
        }

        /// <summary>Forgets everything the model has heard.</summary>
        private void StopModel()
        {
            features = null;
            runner = null;
            composer = null;
            painter = null;
            frameBeats.Clear();
            moments.Clear();
            undecidedMoment = 0;
            ForgetUsual();
        }

        private void PickStyle()
        {
            if (Model is null || runner is null)
                return;
            style = FixedStyle ?? random.Next(Model.StyleCount);
            runner.Style = style;
            hasAverages = false;
            ForgetUsual();
        }

        private void OnFrame(LightshowFrame frame)
        {
            var (beat, period) = frameBeats.Dequeue();
            moments.Add(new Moment(frame.Position, beat, period, frame.Any, frame.Spin, frame.Changes.ToArray(), frame.Levels.ToArray(),
                frame.Stays.ToArray(), frame.Colors.ToArray()));
        }

        private void DecideFrames()
        {
            // Live every frame counts, so a moment starts with the first frame that is clear enough.
            int after = isModelAhead ? PeakFrames : 0;
            for (; undecidedMoment < moments.Count - after; undecidedMoment++)
            {
                Decide(moments[undecidedMoment].Position); // parts and drops
                DecideFrame(undecidedMoment);
            }
            int old = undecidedMoment - 2 * PeakFrames;
            if (old > 50)
            {
                moments.RemoveRange(0, old);
                undecidedMoment -= old;
            }
        }

        private void DecideFrame(int index)
        {
            var moment = moments[index];
            double beat = moment.Beat - drumOffset;
            UpdateUsual(beat);
            ReleaseDark(moment);

            for (int i = Math.Max(index - PeakFrames, 0); isModelAhead && i <= Math.Min(index + PeakFrames, moments.Count - 1); i++)
            {
                if (moments[i].Any > moment.Any || (moments[i].Any == moment.Any && i < index))
                    return;
            }

            long step = double.IsNaN(beat) ? 0 : (long)Math.Round(beat * 4);
            bool isOnGrid = !double.IsNaN(beat) && Math.Abs(beat * 4 - step) < 0.3;
            int place = ToPlace(step);
            var limits = runner!.Limits;
            double limit = limits.Any + UsualWeight * (isOnGrid ? 0.5 - usual[place] : double.IsNaN(beat) ? 0 : 0.25);
            if (moment.Any < limit)
                return;

            long position = Snap(moment.Position);
            // The drop has lit everything already.
            if (Math.Min(position - lastModelLit, Math.Abs(position - lastLit)) < ToSamples(ModelGapSeconds))
                return;

            if (isOnGrid && step == usualStep)
                isStepLit = true;
            LightGroups(moment, index, position, isOnGrid ? place : -1, limits.Group);
            lastModelLit = lastLit = position;

            double spinBeat = double.IsNaN(beat) ? ToSeconds(position) * 2 : beat;
            // Some styles never turn the rings. The rules then say when.
            bool hasSpins = limits.Spin < NoSpins;
            bool isSpin = hasSpins ? Highest(index, frame => frame.Spin) > limits.Spin : double.IsNaN(beat) || (isOnGrid && step % 4 == 0);
            if (isSpin && (spinBeat - lastSpinBeat > (hasSpins ? 0.9 : look.SpinBeats - 0.3) || spinBeat < lastSpinBeat))
            {
                lastSpinBeat = spinBeat;
                Cue?.Invoke(new LightCue(position, CueKind.Spin, Value: look.SpinDirection));
            }
        }

        private double Highest(int index, Func<Moment, double> get)
        {
            double highest = double.NegativeInfinity;
            for (int i = Math.Max(index - PeakFrames, 0); i <= Math.Min(index + PeakFrames, moments.Count - 1); i++)
                highest = Math.Max(highest, get(moments[i]));
            return highest;
        }

        private long Snap(long position)
        {
            long nearest = position, distance = ToSamples(SnapSeconds);
            for (int i = notes.Count - 1; i >= 0 && notes[i].Position >= position - distance; i--)
            {
                if (notes[i].IsClear && Math.Abs(notes[i].Position - position) <= distance)
                    (nearest, distance) = (notes[i].Position, Math.Abs(notes[i].Position - position));
            }
            return nearest;
        }

        private void LightGroups(Moment moment, int index, long position, int place, double limit)
        {
            Span<double> chances = stackalloc double[GroupCount];
            for (int group = 0; group < GroupCount; group++)
            {
                // Groups that nobody sees give their part to one that can be seen.
                int seen = groups.Contains(group) ? group : groups[group % groups.Length];
                double chance = 1 / (1 + Math.Exp(-Highest(index, frame => frame.Changes[group])));
                chances[seen] = Math.Max(chances[seen], chance);
            }

            UpdateAccents();
            double average = 0;
            foreach (int group in groups)
            {
                double memory = hasAverages ? AverageMemory : 1;
                averageGroups[group] += (chances[group] - averageGroups[group]) * memory;
                averageColors[group] += (moment.Colors[group] - averageColors[group]) * memory;
            }
            if (!hasAverages || (momentsSinceUse >= momentsUntilUse && place <= 0))
            {
                averageGroups.CopyTo(usedGroups, 0);
                averageColors.CopyTo(usedColors, 0);
                // Soon at first, when little is known.
                momentsUntilUse = hasAverages ? Math.Min(2 * momentsUntilUse, MaxMomentsUntilUse) : FirstMomentsUntilUse;
                momentsSinceUse = 0;
                hasAverages = true;
            }
            momentsSinceUse++;
            foreach (int group in groups)
                average += usedGroups[group] / groups.Length;
            Span<double> plain = stackalloc double[GroupCount];
            chances.CopyTo(plain);
            foreach (int group in groups)
            {
                chances[group] -= Evenness * (usedGroups[group] - average);
                if (place < 0)
                    continue;
                double before = usualGroups[place, group];
                usualGroups[place, group] = before < 0 ? chances[group] : before + (chances[group] - before) * UsualMemory;
                if (before >= 0)
                    chances[group] += (before - chances[group]) * UsualGroupWeight;
                chances[group] += AccentWeight * accents[place / 4, group] + (lastGroups[place, group] ? SameGroupBonus : 0);
            }

            double best = double.NegativeInfinity;
            foreach (int group in groups)
                best = Math.Max(best, chances[group]);
            bool isDrop = position >= lastDrop && position - lastDrop < ToSamples(WildDropSeconds);
            double least = isDrop || loud > WildLoudness ? limit : Math.Max(limit, Closeness * best);
            for (int group = 0; place >= 0 && group < GroupCount; group++)
                lastGroups[place, group] = false;
            foreach (int group in groups)
            {
                // The moment is lit, so at least the likeliest group is.
                if (chances[group] < least && chances[group] < best && !(isDrop && plain[group] >= limit))
                    continue;
                if (place >= 0)
                    lastGroups[place, group] = true;
                bool holds = moment.Stays[group] > 0;
                double color = PickColor(moment, group, place);
                // Switching on what is on already cannot be seen.
                bool isAgain = holds && heldUntil[group] > position && Math.Abs(heldColor[group] - color) < 0.1;
                if (holds)
                    (heldSince[group], heldUntil[group], heldColor[group]) = (position, position + ToSamples(MaxHoldSeconds), color);
                darkFrames[group] = 0;
                Send(new LightCue(position, isAgain ? CueKind.Flash : holds ? CueKind.Hold : CueKind.Fade, group, color, look.Spread,
                    Math.Clamp(1.3 * moment.Period, 0.35, 0.9))); // dark again before the next one, or that is hard to see
            }
        }

        /// <summary>One of the two colors of the look. Those between them would differ too little to be seen.</summary>
        private double PickColor(Moment moment, int group, int place)
        {
            double side = moment.Colors[group] - usedColors[group];
            if (place >= 0)
            {
                double before = usualColors[place, group];
                side = usualColors[place, group] = double.IsNaN(before) ? side : before + (side - before) * UsualMemory;
                if (Math.Abs(side) < ColorMargin)
                    side = lastSides[place, group] != 0 ? lastSides[place, group] : accents[place / 4, group];
                lastSides[place, group] = side > 0 ? 1 : -1;
            }
            return side > 0 ? look.SnareColor : look.KickColor;
        }

        /// <summary>Another look also has other preferences.</summary>
        private void UpdateAccents()
        {
            if (accentLook == look)
                return;
            accentLook = look;
            for (int group = 0; group < GroupCount; group++)
            {
                // Every second beat the same in half of the cases, like kick and snare.
                bool isShort = random.NextDouble() < 0.5;
                for (int beat = 0; beat < accents.GetLength(0); beat++)
                    accents[beat, group] = isShort && beat >= 2 ? accents[beat - 2, group] : random.NextDouble() - 0.5;
            }
        }

        /// <summary>Switches held groups off once the model has seen them dark for a moment.</summary>
        private void ReleaseDark(Moment moment)
        {
            foreach (int group in groups)
            {
                darkFrames[group] = heldUntil[group] > 0 && moment.Levels[group] < 0.2 ? darkFrames[group] + 1 : 0;
                if (darkFrames[group] < 5 || moment.Position - heldSince[group] < ToSamples(0.25))
                    continue;
                darkFrames[group] = 0;
                Release(group, moment.Position, 0.3);
            }
        }

        private void UpdateUsual(double beat)
        {
            if (double.IsNaN(beat))
            {
                ForgetUsual();
                return;
            }
            long step = (long)Math.Round(beat * 4);
            if (usualStep == long.MaxValue || Math.Abs(step - usualStep) > 2 * PatternLength)
            {
                ForgetUsual();
                usualStep = step;
            }
            for (; usualStep < step; usualStep++)
            {
                int place = ToPlace(usualStep);
                usual[place] += ((isStepLit ? 1 : 0) - usual[place]) * UsualMemory;
                isStepLit = false;
            }
        }

        private void ForgetUsual()
        {
            Array.Fill(usual, 0.5);
            for (int place = 0; place < PatternLength; place++)
            {
                for (int group = 0; group < GroupCount; group++)
                {
                    (usualGroups[place, group], usualColors[place, group]) = (-1, double.NaN);
                    (lastGroups[place, group], lastSides[place, group]) = (false, 0);
                }
            }
            usualStep = long.MaxValue;
            isStepLit = false;
        }
    }
}
