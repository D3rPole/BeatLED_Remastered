namespace BeatLED_Remastered.Services
{
    public enum CueKind
    {
        /// <summary>Lights a group, which fades out over <see cref="LightCue.Value"/> seconds.</summary>
        Fade,
        /// <summary>Lights a group until its next cue.</summary>
        Hold,
        /// <summary>Like <see cref="Hold"/>, but it starts brighter. Also for a group that is still on.</summary>
        Flash,
        /// <summary>Fades a held group out over <see cref="LightCue.Value"/> seconds.</summary>
        Release,
        /// <summary>Kicks the rings in the direction <see cref="LightCue.Value"/> (0 or 1).</summary>
        Spin,
        /// <summary>Sets the speed of both rotating lasers to <see cref="LightCue.Value"/>, as in a beatmap.</summary>
        LaserSpeed,
        /// <summary>A drop comes in <see cref="LightCue.Value"/> seconds: dim everything until then.</summary>
        Dim,
        /// <summary>The music drops: end of the dimming.</summary>
        Drop,
        /// <summary>Sets all lights to the colors in <see cref="LightCue.Painted"/>, until the next one.</summary>
        Paint,
    }

    /// <summary>One event of the live lightshow.</summary>
    /// <param name="Position">Sample at which it is due.</param>
    /// <param name="Group">Light group, numbered like the first five event types of a beatmap.</param>
    /// <param name="Color">Position 0..1 in the colors of the effect.</param>
    /// <param name="Spread">How far the color changes along the lights of the group.</param>
    /// <param name="Composed">What to light exactly and in which color, if a <see cref="LightshowComposer"/> wrote this. Color and spread are not used then.</param>
    /// <param name="Painted">For <see cref="CueKind.Paint"/>: red, green and blue of each light, 0..1, see <see cref="LightshowPainter"/>.</param>
    public readonly record struct LightCue(long Position, CueKind Kind, int Group = 0, double Color = 0, double Spread = 0, double Value = 0,
        ComposedEvent? Composed = null, float[]? Painted = null);

    /// <summary>
    /// Writes a lightshow for live music, following rules measured on handmade beatmaps: snares nearly always change a
    /// light and more of it than kicks do, notes only count while the drums pause, hi-hats never. Sudden triplets are
    /// lit note by note, fast fills are thinned out. Loud parts get more lights and more groups. A new part of the song
    /// gets other groups and colors. Not thread safe, time is counted in samples.
    /// <para>
    /// It decides later than it listens if the sound is known early. Then it sees the first note of a triplet coming, and
    /// dims before a drop. Without look-ahead it lights each hit as soon as it is detected.
    /// </para>
    /// <para>With a <see cref="Model"/>, that one decides instead when which group changes, and with a <see cref="ComposerModel"/> everything but drops.</para>
    /// </summary>
    public sealed partial class LightshowDirector
    {
        public const int BackLights = 0, Rings = 1, LeftLaser = 2, RightLaser = 3, CenterLights = 4;
        public const int GroupCount = 5;

        /// <summary>Which group mappers give the snare: out of 64 maps with a clear choice.</summary>
        private static readonly int[] SnareWeights = [21, 18, 10, 6, 9];

        private const double DimSeconds = 2;
        /// <summary>Longest time that a hit waits for the ones after it.</summary>
        private const double MaxWaitSeconds = 1;
        /// <summary>Time that deciding may take before the sound is heard: detection, and audio that arrives in bursts.</summary>
        private const double ReserveSeconds = 0.25;
        /// <summary>A drop is noticed up to this long after it happened.</summary>
        private const double DropDelaySeconds = 1.8;
        /// <summary>The energy reacts this much later than the music.</summary>
        private const double EnergyDelaySeconds = 0.4;

        private const double TripletTolerance = 0.12;
        private const int TripletRun = 5;
        /// <summary>With more beats in triplets than this they are the normal rhythm of the song, or the tempo is wrong.</summary>
        private const double MaxTripletShare = 0.25;
        // The usual rhythm: a bar in quarters of a beat, each remembers whether it had a drum hit lately.
        private const int PatternLength = 16;
        private const double PatternMemory = 0.35, PatternWeight = 0.4;
        /// <summary>With drums on more of the beats than this they are steady.</summary>
        private const double SteadyShare = 0.88;
        /// <summary>So many missed beats in a row are filled in while the drums are steady.</summary>
        private const int MaxFilledBeats = 3;
        private const double FillSeconds = 0.17;
        private const int FillHits = 5;

        // New part: the average of the last seconds against the time before.
        private const int LevelsPerSecond = 20;
        private const int NewLevels = 2 * LevelsPerSecond, OldLevels = 6 * LevelsPerSecond;
        private const double NewSectionDistance = 4.5;
        /// <summary>A new part is noticed so long after it started.</summary>
        private const double SectionDelaySeconds = 1.5;
        /// <summary>The drums must not have been missing for longer when their beats are lit without a hit.</summary>
        private const double MaxFillLateSeconds = 5.2;
        private const int MinSectionBeats = 16, MaxSectionBeats = 128;

        private const double MemorySeconds = 4;

        /// <param name="Beat">Beats counted so far, with fraction. NaN without a tempo.</param>
        /// <param name="Period">Length of a beat in seconds.</param>
        private sealed record Note(Hit Hit, double Beat, double Period)
        {
            public long Position => Hit.Position;
            /// <summary>Clear enough to be part of a rhythm.</summary>
            public bool IsClear => Hit.Strength >= 0.3 && (Hit.IsDrum || Hit.Melody >= 1);
        }

        /// <summary>What a part of the song looks like. The arrays are in the order in which their groups take turns.</summary>
        private sealed record Look(int[] Snare, int[] Kick, int[] Melody, double KickColor, double SnareColor, double Spread,
            int PatternBeats, int SwapBeats, double HoldChance, int SpinBeats, int SpinDirection);

        private readonly int sampleRate;
        private readonly Random random;
        private readonly HitDetector hits;
        private readonly BeatTracker beats;
        private readonly EnergyTracker energy;

        private readonly List<Note> notes = [];
        private int undecided;
        private long beatCount;

        private readonly double[][] levels = new double[NewLevels + OldLevels][];
        /// <summary>Long enough for the longest look-ahead.</summary>
        private readonly double[] energies = new double[12 * LevelsPerSecond];
        private long levelCount;

        private int[] groups = [BackLights, Rings, LeftLaser, RightLaser, CenterLights];
        private int songSnare;
        private Look look = null!; // set by StartSong
        private bool isSectionDue;
        private double sectionBeat = double.NaN;
        /// <summary>Where new parts start that are known but not decided yet. The model decides many seconds later.</summary>
        private readonly Queue<long> sections = new();
        private double sectionSeconds;

        /// <summary>When each lit group goes out, 0 while it is not held.</summary>
        private readonly long[] heldUntil = new long[GroupCount], heldSince = new long[GroupCount];
        private readonly double[] heldColor = new double[GroupCount];
        private long lastLit = long.MinValue / 2, lastDrum = long.MinValue / 2;
        /// <summary>The next drum hit in this time is the drop.</summary>
        private long burstFrom, burstUntil = long.MinValue;
        private long lastDrop = long.MinValue / 2;
        private double lastLitStrength;
        private int step;
        private double lastSpinBeat = double.NegativeInfinity;
        private double lastSpeedBeat = double.NegativeInfinity;
        private double tripletShare;

        private readonly double[] patternHits = new double[PatternLength], patternSnares = new double[PatternLength];
        private long patternStep = long.MaxValue;
        private double patternHit, patternSnare;
        /// <summary>Where in the counted beats the drums are, as a direction and as a part of a beat.</summary>
        private System.Numerics.Complex drumPlace;
        private double drumOffset;
        private bool isSteady;
        /// <summary>Which of two beats has the snare, -1 if there is none.</summary>
        private int snareBeat = -1;
        private Note? lastSteady;
        private double steadyVolume, steadyDrum;
        private int filledBeats;
        /// <summary>How loud the music is, 0..1. Changes with the bars only, so equal hits look the same.</summary>
        private double loud;
        private double loudBeat = double.NaN;
        private long heard;
        private bool isAhead;

        /// <summary>Raised while <see cref="Process"/> runs. Cues may be due in any order, and some at once.</summary>
        public event Action<LightCue>? Cue;
        /// <summary>Raised while <see cref="Process"/> runs with what was heard, whether it lights something or not. In any order, like the cues.</summary>
        public event Action<MusicSignal>? Signal;
        /// <summary>Raised with the position at which a new part of the song gets another look.</summary>
        internal event Action<long>? NewSection;

        /// <summary>Samples processed so far.</summary>
        public long Position => hits.Position;

        /// <summary>The light groups that can be seen. The jobs are given to these only.</summary>
        public IReadOnlyList<int> Groups
        {
            get => groups;
            set
            {
                int[] next = [.. value.Where(group => group is >= 0 and < GroupCount).Distinct().Order()];
                if (next.Length == 0 || next.SequenceEqual(groups))
                    return;
                groups = next;
                StartSong();
            }
        }

        public LightshowDirector(int sampleRate, Random? random = null)
        {
            this.sampleRate = sampleRate;
            this.random = random ?? new Random();
            hits = new HitDetector(sampleRate);
            beats = new BeatTracker(sampleRate);
            energy = new EnergyTracker(sampleRate);
            hits.Found += OnHit;
            beats.Beat += () => beatCount++;
            energy.Drop += OnDrop;
            for (int i = 0; i < levels.Length; i++)
                levels[i] = new double[4];
            StartSong();
        }

        /// <summary>Tells that no sound arrived for a while: the next song may be another one.</summary>
        public void Pause()
        {
            beats.Reset();
            energy.Pause();
            notes.Clear();
            undecided = 0;
            levelCount = 0;
            tripletShare = 0;
            burstUntil = long.MinValue;
            lastDrop = long.MinValue / 2;
            ForgetPattern();
            (drumPlace, drumOffset, steadyVolume, loudBeat) = (default, 0, 0, double.NaN);
            StopModel();
            StartSong();
        }

        /// <param name="secondsAhead">Time until the end of this audio is heard, 0 when listening live.</param>
        /// <param name="isPause">The music was paused and this is the silence after it.</param>
        public void Process(ReadOnlySpan<float> audio, double secondsAhead, bool isPause = false)
        {
            if (!isPause)
                PrepareModel(secondsAhead);
            heard = Position + audio.Length - (long)(Math.Max(secondsAhead, 0) * sampleRate);
            int slice = sampleRate / 100;
            int levelInterval = sampleRate / LevelsPerSecond;
            for (; audio.Length > 0; audio = audio[Math.Min(slice, audio.Length)..])
            {
                var part = audio[..Math.Min(slice, audio.Length)];
                long before = Position;
                beats.Process(part);
                energy.Process(part);
                hits.Process(part); // last, as a hit is placed on the current beat
                features?.Process(part, beats, energy);
                if (before / levelInterval != Position / levelInterval)
                    AddLevel();
            }

            double wait = Math.Clamp(secondsAhead - ReserveSeconds, 0, MaxWaitSeconds);
            isAhead = wait >= 0.3;
            if (painter is not null)
                return; // did so with each picture
            if (composer is not null)
                Decide(composedUntil);
            else if (runner is not null)
                DecideFrames();
            else
                Decide(Position - (long)(wait * sampleRate));
        }

        /// <summary>Energy of the music at a position. As far as the sound is known, it does not lag behind.</summary>
        public double GetEnergy(long position)
        {
            long level = (long)((position + EnergyDelaySeconds * sampleRate) * LevelsPerSecond / sampleRate);
            long newest = Position * LevelsPerSecond / sampleRate;
            long age = Math.Clamp(newest - level, 0, Math.Max(Math.Min(levelCount, energies.Length) - 1, 0));
            return levelCount == 0 ? energy.Energy : energies[(levelCount - 1 - age) % energies.Length];
        }

        private long ToSamples(double seconds) => (long)(seconds * sampleRate);
        private double ToSeconds(long samples) => (double)samples / sampleRate;

        private void OnHit(Hit hit)
        {
            double period = beats.HasTempo ? 60 / beats.Bpm : 0.5;
            double beat = beats.HasTempo
                ? beatCount + beats.Phase - ToSeconds(hits.Position - hit.Position) / period
                : double.NaN;
            notes.Add(new Note(hit, beat, period));
        }

        #region Deciding

        private void Decide(long until)
        {
            for (; undecided < notes.Count && notes[undecided].Position <= until; undecided++)
            {
                FillBeats(notes[undecided].Position);
                Decide(undecided);
            }
            FillBeats(until);

            for (int group = 0; group < GroupCount; group++)
            {
                if (heldUntil[group] > 0 && heldUntil[group] <= until)
                    Release(group, heldUntil[group], 0.4);
            }

            int old = notes.FindIndex(note => note.Position > until - ToSamples(MemorySeconds));
            if (old > 0 && old <= undecided)
            {
                notes.RemoveRange(0, old);
                undecided -= old;
            }
        }

        private void Decide(int index)
        {
            // Beats are counted from the drums from here on: the tracker may count between them.
            var note = notes[index];
            UpdateDrumPlace(note);
            note = note with { Beat = note.Beat - drumOffset };
            var hit = note.Hit;
            bool isOnBeat = IsOnGrid(note, 1), isOnHalf = IsOnGrid(note, 2);

            UpdateLoudness(note);
            UpdateSection(note, isOnBeat);
            UpdatePattern(note);

            // The beat only decides close calls.
            double limit = double.IsNaN(note.Beat) ? 1 : isOnBeat ? 0.85 : isOnHalf ? 1 : 1.15;
            limit += GetSurprise(note);
            bool isSnare = hit.Snare >= limit, isKick = hit.Kick >= limit;
            if (isSteady && isOnBeat && (isSnare || isKick || hit.Strength >= 0.35))
            {
                // A distorted kick sounds like a snare, too. The one that differs from the other beats is the snare.
                isSnare = IsSnareBeat(note);
                isKick = !isSnare;
                KeepSteady(note);
            }
            else if (isSteady && hit.Kick + hit.Snare < 0.6 * steadyDrum)
                isSnare = isKick = false; // the bass between the kicks
            double sinceLit = ToSeconds(note.Position - lastLit);
            bool drumsPause = note.Position - lastDrum > ToSamples(Math.Max(1.5 * note.Period, 0.7));
            if (isSnare || isKick)
                lastDrum = note.Position;

            bool isTriplet = IsTriplet(index);
            tripletShare += ((isTriplet ? 1 : 0) - tripletShare) * 0.005;
            RaiseSignals(hit, isKick, isSnare, isTriplet);
            if (note.Position >= burstFrom && note.Position <= burstUntil && (hit.IsDrum || isSnare || isKick))
            {
                Burst(note.Position);
                return;
            }
            if (HasModel)
                return;

            if (isTriplet)
            {
                if (sinceLit >= 0.06)
                    LightTriplet(note, isSnare);
                return;
            }

            double minGap = IsInFill(index) && hit.Strength < 1.3 * lastLitStrength ? 0.2 : 0.09;
            if (sinceLit < minGap)
                return;
            if (isSnare)
                LightSnare(note);
            else if (isKick && (loud > 0.5 || isOnBeat || (isOnHalf && loud > 0.2) || double.IsNaN(note.Beat)))
                LightKick(note);
            else if (drumsPause && hit.Melody >= 1 && sinceLit >= 0.45 * note.Period && (isOnBeat || isOnHalf))
                LightMelody(note);
        }

        private void RaiseSignals(Hit hit, bool isKick, bool isSnare, bool isTriplet)
        {
            if (Signal is null)
                return;
            Raise(isKick, MusicSignalKind.Kick);
            Raise(isSnare, MusicSignalKind.Snare);
            Raise(hit.HiHat >= 1, MusicSignalKind.HiHat);
            Raise(hit.Melody >= 1 && !isKick && !isSnare, MusicSignalKind.Melody);
            Raise(isTriplet, MusicSignalKind.Triplet);

            void Raise(bool isHeard, MusicSignalKind kind)
            {
                if (isHeard)
                    Signal(new MusicSignal(hit.Position, kind));
            }
        }

        #region Usual rhythm

        private void UpdateLoudness(Note note)
        {
            double beat = double.IsNaN(note.Beat) ? ToSeconds(note.Position) * 2 : note.Beat;
            double now = Math.Clamp((GetEnergy(note.Position) - 0.4) / 0.4, 0, 1);
            // The energy compares with the rest of the song, so music that is loud all the time looks calm to it.
            if (isSteady)
                now = Math.Max(now, 0.5);
            if (beat - loudBeat < 3.5 && beat >= loudBeat && Math.Abs(now - loud) < 0.35)
                return;
            // Small changes are none, or it would jump to and fro around a limit.
            if (double.IsNaN(loudBeat) || Math.Abs(now - loud) > 0.2)
                loud = now;
            loudBeat = beat;
        }

        private void UpdateDrumPlace(Note note)
        {
            if (double.IsNaN(note.Beat) || GetDrum(note.Hit) < 0.8)
                return;
            var place = System.Numerics.Complex.FromPolarCoordinates(note.Hit.Strength, 2 * Math.PI * note.Beat);
            drumPlace += (place - drumPlace) * 0.06;
            double offset = drumPlace.Phase / (2 * Math.PI);
            double change = offset - drumOffset;
            change -= Math.Round(change);
            if (drumPlace.Magnitude > 0.4 && Math.Abs(change) > 0.06)
                drumOffset += change;
        }

        private static double GetDrum(Hit hit) => Math.Max(hit.Kick, hit.Snare);

        private static long ToStep(Note note) => (long)Math.Round(note.Beat * 4);
        private static int ToPlace(long step) => (int)((step % PatternLength + PatternLength) % PatternLength);

        private void UpdatePattern(Note note)
        {
            if (double.IsNaN(note.Beat))
            {
                ForgetPattern();
                return;
            }
            long step = ToStep(note);
            if (patternStep == long.MaxValue || Math.Abs(step - patternStep) > 2 * PatternLength)
            {
                ForgetPattern();
                patternStep = step;
            }
            for (; patternStep < step; patternStep++)
            {
                int place = ToPlace(patternStep);
                patternHits[place] += ((patternHit >= 0.8 ? 1 : 0) - patternHits[place]) * PatternMemory;
                if (patternHit > 0)
                    patternSnares[place] += (patternSnare - patternSnares[place]) * PatternMemory;
                patternHit = patternSnare = 0;
                if (place % 4 == 0)
                {
                    double share = (patternHits[0] + patternHits[4] + patternHits[8] + patternHits[12]) / 4;
                    UpdateSnareBeats();
                    isSteady = share > (isSteady ? SteadyShare - 0.2 : SteadyShare);
                }
            }
            if (step == patternStep)
            {
                patternHit = Math.Max(patternHit, GetDrum(note.Hit));
                patternSnare = Math.Max(patternSnare, note.Hit.Snare);
            }
        }

        private void ForgetPattern()
        {
            Array.Fill(patternHits, 0.5);
            Array.Fill(patternSnares, 0.5);
            patternStep = long.MaxValue;
            patternHit = patternSnare = 0;
            isSteady = false;
            snareBeat = -1;
            steadyDrum = 0;
            lastSteady = null;
        }

        /// <summary>
        /// Music repeats itself, so a hit where there usually is one is likely real, and any other has to be clearer.
        /// </summary>
        private double GetSurprise(Note note) =>
            double.IsNaN(note.Beat) ? 0 : (0.5 - patternHits[ToPlace(ToStep(note))]) * PatternWeight * (isSteady ? 2 : 1);

        /// <summary>
        /// Finds the beats with a snare, every second one, by comparing them with the others. Once found they are kept
        /// until the difference is nearly gone, so kicks and snares do not trade their lights by chance.
        /// </summary>
        private void UpdateSnareBeats()
        {
            double difference = (patternSnares[4] + patternSnares[12] - patternSnares[0] - patternSnares[8]) / 2;
            int stronger = difference > 0 ? 1 : 0;
            if (Math.Abs(difference) > 0.25)
                snareBeat = stronger;
            else if (Math.Abs(difference) < 0.1 || snareBeat != stronger)
                snareBeat = -1;
        }

        private bool IsSnareBeat(Note note) => snareBeat >= 0 && ToPlace((long)Math.Round(note.Beat) * 4) / 4 % 2 == snareBeat;

        private void KeepSteady(Note note)
        {
            lastSteady = note;
            filledBeats = 0;
            steadyDrum += (note.Hit.Kick + note.Hit.Snare - steadyDrum) * 0.2;
            double volume = hits.GetVolume(note.Position, note.Position + ToSamples(0.1));
            steadyVolume = steadyVolume == 0 ? volume : steadyVolume + (volume - steadyVolume) * 0.2;
        }

        /// <summary>
        /// Lights the beats whose hit was not detected, as long as the drums are steady and the music does not get
        /// quieter. It takes look-ahead: live it would be too late.
        /// </summary>
        private void FillBeats(long until)
        {
            while (!HasModel && isSteady && isAhead && lastSteady is { } last && filledBeats < MaxFilledBeats)
            {
                long next = last.Position + ToSamples(last.Period);
                if (next + ToSamples(0.15 * last.Period) >= until)
                    return;
                if (Position - next > ToSamples(MaxFillLateSeconds) || hits.GetVolume(next, next + ToSamples(0.1)) < steadyVolume - 4)
                {
                    lastSteady = null;
                    return;
                }
                filledBeats++;
                lastSteady = new Note(last.Hit with { Position = next }, last.Beat + 1, last.Period);
                if (Math.Abs(next - lastLit) < ToSamples(0.15 * last.Period))
                    continue;
                lastDrum = next;
                if (IsSnareBeat(lastSteady))
                    LightSnare(lastSteady);
                else
                    LightKick(lastSteady);
            }
        }

        #endregion

        private static bool IsOnGrid(Note note, int parts)
        {
            double place = note.Beat * parts;
            return Math.Abs(place - Math.Round(place)) < 0.13 * parts;
        }

        /// <summary>
        /// Whether a hit is part of a run of notes a third of a beat apart. One of five may be missing, as not every note
        /// is detected. Live, only the ones before it are known, so three in a row have to do.
        /// </summary>
        private bool IsTriplet(int index)
        {
            var note = notes[index];
            if (double.IsNaN(note.Beat) || !note.IsClear || tripletShare > MaxTripletShare)
                return false;

            const int reach = TripletRun - 1;
            double third = note.Period / 3;
            Span<bool> isPlayed = stackalloc bool[2 * reach + 1];
            Span<int> between = stackalloc int[2 * reach + 1];
            isPlayed[reach] = true;
            for (int direction = -1; direction <= 1; direction += 2)
            {
                for (int i = index + direction; i >= 0 && i < notes.Count; i += direction)
                {
                    double place = ToSeconds(notes[i].Position - note.Position) / third;
                    int nearest = (int)Math.Round(place);
                    if (Math.Abs(nearest) > reach)
                        break;
                    if (!notes[i].IsClear)
                        continue;
                    if (Math.Abs(place - nearest) <= TripletTolerance + 0.005 / third)
                        isPlayed[reach + nearest] = true;
                    else
                        between[reach + nearest]++;
                }
            }

            if (index == notes.Count - 1 && isPlayed[reach - 1] && isPlayed[reach - 2] && between[reach - 1] == 0)
                return true;
            for (int start = 0; start <= reach; start++)
            {
                int played = 0, others = 0;
                for (int i = start; i < start + TripletRun; i++)
                {
                    played += isPlayed[i] ? 1 : 0;
                    others += between[i];
                }
                if (played >= TripletRun - 1 && others <= (played == TripletRun ? 3 : 0))
                    return true;
            }
            return false;
        }

        private bool IsInFill(int index)
        {
            if (!notes[index].Hit.IsDrum)
                return false;
            return 1 + Count(-1) + Count(1) >= FillHits;

            int Count(int direction)
            {
                int count = 0;
                long last = notes[index].Position;
                for (int i = index + direction; i >= 0 && i < notes.Count && count < FillHits; i += direction)
                {
                    if (Math.Abs(notes[i].Position - last) > ToSamples(FillSeconds))
                        break;
                    if (!notes[i].Hit.IsDrum)
                        continue;
                    last = notes[i].Position;
                    count++;
                }
                return count;
            }
        }

        #endregion

        #region Lighting

        private void LightSnare(Note note)
        {
            bool isBig = look.Snare.Length > 1 && loud > 0.4;
            Light(note, isBig ? look.Snare : look.Snare[..1], look.SnareColor, isFlash: loud > 0.7 && note.Hit.Strength > 0.8 && GetStep(note) % 16 == 4);
            Spin(note);
        }

        private void LightKick(Note note)
        {
            // In calm parts always the same group, otherwise they take turns.
            int turn = loud < 0.3 ? 0 : (int)(GetStep(note) / 4 % look.Kick.Length);
            // With nothing but kicks the main group pulses with all of them, and the others take turns.
            bool isAlone = isSteady && loud > 0.4 && snareBeat < 0;
            Light(note, isAlone && look.Kick[turn] != look.Snare[0] ? [look.Kick[turn], look.Snare[0]] : [look.Kick[turn]], look.KickColor, isFlash: false);
        }

        private void LightMelody(Note note)
        {
            int group = look.Melody[step++ % look.Melody.Length];
            Mark(note);
            Send(new LightCue(note.Position, CueKind.Fade, group, Middle(0.3 * (step % 3)), look.Spread, Math.Clamp(3 * note.Period, 0.8, 2.2)));
        }

        /// <summary>The notes run through the groups, so each one can be seen.</summary>
        private void LightTriplet(Note note, bool isSnare)
        {
            int group = look.Melody[step++ % look.Melody.Length];
            Mark(note);
            Send(new LightCue(note.Position, CueKind.Fade, group, isSnare ? look.SnareColor : Middle(0.5 * (step % 2)), look.Spread, 0.35));
        }

        /// <summary>A color between the two of the look.</summary>
        private double Middle(double part) => look.KickColor + (look.SnareColor - look.KickColor) * part;

        private void Light(Note note, int[] lit, double color, bool isFlash)
        {
            long place = GetStep(note);
            if (place / 4 % look.SwapBeats == look.SwapBeats - 1)
                color = look.KickColor + look.SnareColor - color;
            // Fading and holding are equally common in beatmaps. Calm parts fade here, loud ones hold.
            bool holds = isFlash || look.HoldChance < loud;

            Mark(note);
            for (int group = 0; group < GroupCount; group++)
            {
                if (heldUntil[group] > 0 && !lit.Contains(group) && loud < 0.7)
                    Release(group, note.Position, 0.3);
            }
            foreach (int group in lit)
            {
                // Switching on what is on already cannot be seen.
                bool isAgain = holds && heldUntil[group] > note.Position && Math.Abs(heldColor[group] - color) < 0.1;
                if (holds)
                {
                    heldSince[group] = note.Position;
                    heldUntil[group] = note.Position + ToSamples(Math.Clamp((2 + loud) * note.Period, 0.6, 2));
                    heldColor[group] = color;
                }
                double seconds = isSteady ? Math.Clamp(1.6 * note.Period, 0.4, 2) : Math.Clamp((3 - loud) * note.Period, 0.6, 2);
                Send(new LightCue(note.Position, isFlash || isAgain ? CueKind.Flash : holds ? CueKind.Hold : CueKind.Fade, group, color, look.Spread, seconds));
            }
        }

        private void Mark(Note note)
        {
            lastLit = note.Position;
            lastLitStrength = note.Hit.Strength;
        }

        private void Release(int group, long position, double seconds)
        {
            heldUntil[group] = 0;
            if (composer is not null)
            {
                Cue?.Invoke(new LightCue(Math.Max(position, heldSince[group]), CueKind.Release, group, Value: seconds, Composed: ComposedEvent.AllOff));
                return;
            }
            Cue?.Invoke(new LightCue(Math.Max(position, heldSince[group]), CueKind.Release, group, heldColor[group], look.Spread, seconds));
        }

        private void Send(LightCue cue)
        {
            if (cue.Kind == CueKind.Fade)
                heldUntil[cue.Group] = 0;
            Cue?.Invoke(cue);
        }

        /// <summary>Place in the repeating pattern in quarters of a beat, so a pattern looks the same each time.</summary>
        private long GetStep(Note note)
        {
            long place = double.IsNaN(note.Beat) ? step++ * 4 : (long)Math.Round(note.Beat * 4);
            int length = look.PatternBeats * 4;
            return (place % length + length) % length;
        }

        private void Spin(Note note)
        {
            double beat = double.IsNaN(note.Beat) ? ToSeconds(note.Position) * 2 : note.Beat;
            if (beat - lastSpinBeat < look.SpinBeats - 0.3 && beat >= lastSpinBeat)
                return;
            lastSpinBeat = beat;
            Cue?.Invoke(new LightCue(note.Position, CueKind.Spin, Value: look.SpinDirection));
        }

        #endregion

        #region Parts and drops

        private void StartSong()
        {
            sections.Clear();
            songSnare = PickWeighted(groups);
            NextLook();
            PickStyle();
        }

        private int PickWeighted(int[] from)
        {
            int number = random.Next(from.Sum(group => SnareWeights[group]));
            return from.First(group => (number -= SnareWeights[group]) < 0);
        }

        /// <summary>Gives the groups new jobs and colors. The snare mostly keeps its group for the whole song.</summary>
        private void NextLook()
        {
            NextComposedPart();
            NextPaintedStyle();
            if (random.NextDouble() < 0.3)
                songSnare = PickWeighted(groups);
            int[] others = [.. groups.Where(group => group != songSnare)];
            random.Shuffle(others);
            if (others.Length == 0)
                others = [songSnare];

            // The two lasers belong together, so they take turns with the kicks if one of them has that job.
            int[] kick = others[0] is LeftLaser or RightLaser && others.Contains(LeftLaser + RightLaser - others[0])
                ? [others[0], LeftLaser + RightLaser - others[0]]
                : [.. others.Take(2)];
            int[] melody = [.. groups.Where(group => group != kick[0] || groups.Length < 3)];
            random.Shuffle(melody);

            // Somewhere else in the colors than before, and the two far apart.
            double from = look is null ? random.NextDouble() : look.KickColor + 0.25 + 0.5 * random.NextDouble();
            from -= Math.Floor(from);
            double to = from + (from < 0.5 ? 1 : -1) * (0.35 + 0.15 * random.NextDouble());
            int patternBeats = 4 << random.Next(3);
            // The colors trade places on the last of so many beats: regular, or it looks random.
            int swapBeats = random.Next(4) switch { 0 => 2, 1 => 4, 2 => 8, _ => int.MaxValue };

            look = new Look([songSnare, .. others.Where(group => !kick.Contains(group)).Take(1)], kick, melody, from, to,
                random.NextDouble() < 0.5 ? 0 : 0.15 + 0.2 * random.NextDouble(), patternBeats, swapBeats,
                0.25 + 0.5 * random.NextDouble(), 2 << random.Next(2), look is null ? 0 : 1 - look.SpinDirection);
            isSectionDue = false;
            sectionBeat = double.NaN;
            if (!HasModel)
                sectionSeconds = 0;
            lastSpeedBeat = double.NegativeInfinity;
        }

        private void UpdateSection(Note note, bool isOnBeat)
        {
            double beat = double.IsNaN(note.Beat) ? ToSeconds(note.Position) * 2 : note.Beat;
            if (double.IsNaN(sectionBeat) || beat < sectionBeat)
                sectionBeat = beat;
            bool isBar = isOnBeat && (long)Math.Round(beat) % 4 == 0;
            while (sections.TryPeek(out long start) && note.Position >= start)
            {
                sections.Dequeue();
                isSectionDue = true;
            }
            bool isHeard = isSectionDue;
            if (beat - sectionBeat >= MaxSectionBeats && isBar)
                isSectionDue = true; // only for a change of the look
            // A change is noticed some seconds late, so it waits for the next bar only.
            if (isSectionDue && (isBar || double.IsNaN(note.Beat)))
            {
                NextLook();
                sectionBeat = beat;
                NewSection?.Invoke(note.Position);
                if (isHeard)
                    Signal?.Invoke(new MusicSignal(note.Position, MusicSignalKind.Section));
            }

            if (painter is not null)
                return; // sets the speed with its pictures
            if (beat - lastSpeedBeat >= 8 || beat < lastSpeedBeat)
            {
                lastSpeedBeat = beat;
                Cue?.Invoke(new LightCue(note.Position, CueKind.LaserSpeed, Value: 1 + Math.Round(6 * (!HasModel ? energy.Energy : GetEnergy(note.Position)) + 3 * random.NextDouble())));
            }
        }

        private void AddLevel()
        {
            energies[levelCount % energies.Length] = energy.Energy;
            energy.Measured.CopyTo(levels[levelCount % levels.Length]);
            levelCount++;
            sectionSeconds += 1.0 / LevelsPerSecond;
            if (levelCount % 5 != 0 || levelCount < levels.Length || energy.Energy < 0.05)
                return;

            double distance = 0;
            for (int value = 0; value < 4; value++)
            {
                double now = 0, before = 0;
                for (int i = 1; i <= levels.Length; i++)
                {
                    double level = levels[(levelCount - i) % levels.Length][value];
                    if (i <= NewLevels)
                        now += level / NewLevels;
                    else
                        before += level / OldLevels;
                }
                distance += (now - before) * (now - before) * (value == 3 ? 0.25 : 1);
            }
            double minSeconds = MinSectionBeats * (beats.HasTempo ? 60 / beats.Bpm : 0.5);
            if (Math.Sqrt(distance / 4) <= NewSectionDistance || sectionSeconds < minSeconds)
                return;
            if (!HasModel)
            {
                isSectionDue = true;
                return;
            }
            sections.Enqueue(Position - ToSamples(SectionDelaySeconds));
            Remember(knownSections, Position - ToSamples(SectionDelaySeconds));
            sectionSeconds = 0;
        }

        private void OnDrop()
        {
            long now = Position;
            var found = FindDrop(now);
            Remember(knownDrops, found ?? now);
            if (found is { } drop && drop > heard)
            {
                long start = Math.Max(drop - ToSamples(DimSeconds), heard);
                if (painter is null)
                    Cue?.Invoke(new LightCue(start, CueKind.Dim, Value: ToSeconds(drop - start)));
                if (undecided > 0 && notes[undecided - 1].Position >= drop)
                    Burst(drop); // its turn is over, but it was not heard yet
                else
                    (burstFrom, burstUntil) = (drop, drop + sampleRate);
                return;
            }
            // Too late. On the next hit, or the lights would jump beside the music.
            (burstFrom, burstUntil) = (now, now + sampleRate);
        }

        /// <summary>The hit of the last moments at which the music got louder the most.</summary>
        private long? FindDrop(long now)
        {
            long? best = null;
            double most = 2; // dB
            foreach (var note in notes)
            {
                if (now - note.Position > ToSamples(DropDelaySeconds) || now - note.Position < ToSamples(0.1) || !note.Hit.IsDrum)
                    continue;
                double jump = hits.GetVolume(note.Position, Math.Min(note.Position + ToSamples(0.4), now))
                    - hits.GetVolume(note.Position - ToSamples(0.6), note.Position - ToSamples(0.03));
                if (jump > most)
                    (best, most) = (note.Position, jump);
            }
            return best;
        }

        /// <summary>All groups at once, and a new look from here on.</summary>
        private void Burst(long position)
        {
            burstUntil = long.MinValue;
            lastDrop = position;
            NextLook();
            while (sections.TryPeek(out long start) && start < position + ToSamples(2))
                sections.Dequeue(); // the drop itself
            Cue?.Invoke(new LightCue(position, CueKind.Drop));
            Signal?.Invoke(new MusicSignal(position, MusicSignalKind.Drop));
            Cue?.Invoke(new LightCue(position, CueKind.Spin, Value: look.SpinDirection));
            if (painter is not null)
                return; // flashes in its pictures
            if (composer is not null)
            {
                BurstComposed(position);
                return;
            }
            long until = position + ToSamples(1);
            for (int i = 0; i < groups.Length; i++)
            {
                int group = groups[i];
                (heldSince[group], heldUntil[group]) = (position, until);
                heldColor[group] = i % 2 == 0 ? look.SnareColor : look.KickColor;
                Cue?.Invoke(new LightCue(position, CueKind.Flash, group, heldColor[group], look.Spread));
            }
            lastLit = position;
            lastLitStrength = 1;
        }

        #endregion
    }
}
