namespace BeatLED_Remastered.Services
{
    public enum CueKind
    {
        /// <summary>Lights a group, which fades out over <see cref="LightCue.Value"/> seconds.</summary>
        Fade,
        /// <summary>Lights a group until its next cue.</summary>
        Hold,
        /// <summary>Like <see cref="Hold"/>, but it starts brighter.</summary>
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
    }

    /// <summary>One event of the live lightshow.</summary>
    /// <param name="Position">Sample at which it is due.</param>
    /// <param name="Group">Light group, numbered like the first five event types of a beatmap.</param>
    /// <param name="Color">Position 0..1 in the colors of the effect.</param>
    /// <param name="Spread">How far the color changes along the lights of the group.</param>
    public readonly record struct LightCue(long Position, CueKind Kind, int Group = 0, double Color = 0, double Spread = 0, double Value = 0);

    /// <summary>
    /// Writes a lightshow for live music, following rules measured on handmade beatmaps: snares nearly always change a
    /// light and more of it than kicks do, notes only count while the drums pause, hi-hats never. Sudden triplets are
    /// lit note by note, fast fills are thinned out. Loud parts get more lights and more groups. A new part of the song
    /// gets other groups and colors. Not thread safe, time is counted in samples.
    /// <para>
    /// It decides later than it listens if the sound is known early. Then it sees the first note of a triplet coming, and
    /// dims before a drop. Without look-ahead it lights each hit as soon as it is detected.
    /// </para>
    /// </summary>
    public sealed class LightshowDirector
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
        /// <summary>With more beats in triplets than this they are the normal rhythm of the song, or the tempo is wrong.</summary>
        private const double MaxTripletShare = 0.25;
        private const double FillSeconds = 0.17;
        private const int FillHits = 5;

        // New part: the average of the last seconds against the time before.
        private const int LevelsPerSecond = 20;
        private const int NewLevels = 2 * LevelsPerSecond, OldLevels = 6 * LevelsPerSecond;
        private const double NewSectionDistance = 4.5;
        private const int MinSectionBeats = 16, MaxSectionBeats = 64;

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
            int PatternBeats, bool[] Swaps, double HoldChance, int SpinBeats, int SpinDirection);

        private readonly int sampleRate;
        private readonly Random random;
        private readonly HitDetector hits;
        private readonly BeatTracker beats;
        private readonly EnergyTracker energy;

        private readonly List<Note> notes = [];
        private int undecided;
        private long beatCount;

        private readonly double[][] levels = new double[NewLevels + OldLevels][];
        private readonly double[] energies = new double[4 * LevelsPerSecond];
        private long levelCount;

        private int[] groups = [BackLights, Rings, LeftLaser, RightLaser, CenterLights];
        private int songSnare;
        private Look look = null!; // set by StartSong
        private bool isSectionDue;
        private double sectionBeat = double.NaN;
        private double sectionSeconds;

        /// <summary>When each lit group goes out, 0 while it is not held.</summary>
        private readonly long[] heldUntil = new long[GroupCount], heldSince = new long[GroupCount];
        private readonly double[] heldColor = new double[GroupCount];
        private long lastLit = long.MinValue / 2, lastDrum = long.MinValue / 2;
        /// <summary>The next drum hit in this time is the drop.</summary>
        private long burstFrom, burstUntil = long.MinValue;
        private double lastLitStrength;
        private int step;
        private double lastSpinBeat = double.NegativeInfinity;
        private double lastSpeedBeat = double.NegativeInfinity;
        private double tripletShare;
        private long heard;

        /// <summary>Raised while <see cref="Process"/> runs. Cues may be due in any order, and some at once.</summary>
        public event Action<LightCue>? Cue;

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
            StartSong();
        }

        /// <param name="secondsAhead">Time until the end of this audio is heard, 0 when listening live.</param>
        public void Process(ReadOnlySpan<float> audio, double secondsAhead)
        {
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
                if (before / levelInterval != Position / levelInterval)
                    AddLevel();
            }

            double wait = Math.Clamp(secondsAhead - ReserveSeconds, 0, MaxWaitSeconds);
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
                Decide(undecided);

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
            var note = notes[index];
            var hit = note.Hit;
            double loud = Math.Clamp((energy.Energy - 0.4) / 0.4, 0, 1);
            bool isOnBeat = IsOnGrid(note, 1), isOnHalf = IsOnGrid(note, 2);

            UpdateSection(note, isOnBeat);

            // The beat only decides close calls.
            double limit = double.IsNaN(note.Beat) ? 1 : isOnBeat ? 0.75 : isOnHalf ? 0.95 : 1.15;
            bool isSnare = hit.Snare >= limit, isKick = hit.Kick >= limit;
            double sinceLit = ToSeconds(note.Position - lastLit);
            bool drumsPause = note.Position - lastDrum > ToSamples(Math.Max(1.5 * note.Period, 0.7));
            if (isSnare || isKick)
                lastDrum = note.Position;

            bool isTriplet = IsTriplet(index);
            tripletShare += ((isTriplet ? 1 : 0) - tripletShare) * 0.02;
            if (note.Position >= burstFrom && note.Position <= burstUntil && (hit.IsDrum || isSnare || isKick))
            {
                Burst(note.Position);
                return;
            }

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
                LightSnare(note, loud);
            else if (isKick && (loud > 0.5 || isOnBeat || (isOnHalf && loud > 0.2) || double.IsNaN(note.Beat)))
                LightKick(note, loud);
            else if ((drumsPause || loud > 0.6) && hit.Melody >= 1 && sinceLit >= 0.45 * note.Period && (isOnBeat || isOnHalf || hit.Strength >= 0.5))
                LightMelody(note, loud);
        }

        private static bool IsOnGrid(Note note, int parts)
        {
            double place = note.Beat * parts;
            return Math.Abs(place - Math.Round(place)) < 0.13 * parts;
        }

        /// <summary>
        /// Whether a hit is one of at least four evenly spaced ones, a third of a beat apart. Live, only the ones before
        /// it are known, so three have to do.
        /// </summary>
        private bool IsTriplet(int index)
        {
            var note = notes[index];
            if (double.IsNaN(note.Beat) || !note.IsClear || tripletShare > MaxTripletShare)
                return false;

            double third = note.Period / 3;
            int before = Count(-1), after = Count(1);
            return before + after >= 3 || (before == 2 && index == notes.Count - 1);

            int Count(int direction)
            {
                int count = 0;
                long last = note.Position;
                for (int i = index + direction; i >= 0 && i < notes.Count && count < 6; i += direction)
                {
                    if (!notes[i].IsClear)
                        continue;
                    double distance = Math.Abs(ToSeconds(notes[i].Position - last));
                    if (Math.Abs(distance - third) > TripletTolerance * third + 0.005)
                        break;
                    last = notes[i].Position;
                    count++;
                }
                return count;
            }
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

        private void LightSnare(Note note, double loud)
        {
            bool isBig = look.Snare.Length > 1 && (note.Hit.Strength > 0.75 || loud > 0.7);
            Light(note, isBig ? look.Snare : look.Snare[..1], look.SnareColor, loud, isFlash: isBig && note.Hit.Strength > 0.95 && GetStep(note) % 16 == 4);
            Spin(note);
        }

        private void LightKick(Note note, double loud)
        {
            // In calm parts always the same group, otherwise they take turns.
            int turn = loud < 0.3 ? 0 : (int)(GetStep(note) / 4 % look.Kick.Length);
            Light(note, [look.Kick[turn]], look.KickColor, loud, isFlash: false);
        }

        private void LightMelody(Note note, double loud)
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

        private void Light(Note note, int[] lit, double color, double loud, bool isFlash)
        {
            long place = GetStep(note);
            if (look.Swaps[place % look.Swaps.Length])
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
                if (holds)
                {
                    heldSince[group] = note.Position;
                    heldUntil[group] = note.Position + ToSamples(Math.Clamp((2 + loud) * note.Period, 0.6, 2));
                    heldColor[group] = color;
                }
                double seconds = Math.Clamp((3 - loud) * note.Period, 0.6, 2);
                Send(new LightCue(note.Position, isFlash ? CueKind.Flash : holds ? CueKind.Hold : CueKind.Fade, group, color, look.Spread, seconds));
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
            songSnare = PickWeighted(groups);
            NextLook();
        }

        private int PickWeighted(int[] from)
        {
            int number = random.Next(from.Sum(group => SnareWeights[group]));
            return from.First(group => (number -= SnareWeights[group]) < 0);
        }

        /// <summary>Gives the groups new jobs and colors. The snare mostly keeps its group for the whole song.</summary>
        private void NextLook()
        {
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
            var swaps = new bool[patternBeats * 4];
            for (int i = 0; i < swaps.Length; i += 4)
                swaps[i] = random.NextDouble() < 0.2;

            look = new Look([songSnare, .. others.Where(group => !kick.Contains(group)).Take(1)], kick, melody, from, to,
                random.NextDouble() < 0.5 ? 0 : 0.15 + 0.2 * random.NextDouble(), patternBeats, swaps,
                0.25 + 0.5 * random.NextDouble(), 2 << random.Next(2), look is null ? 0 : 1 - look.SpinDirection);
            isSectionDue = false;
            sectionBeat = double.NaN;
            sectionSeconds = 0;
            lastSpeedBeat = double.NegativeInfinity;
        }

        private void UpdateSection(Note note, bool isOnBeat)
        {
            double beat = double.IsNaN(note.Beat) ? ToSeconds(note.Position) * 2 : note.Beat;
            if (double.IsNaN(sectionBeat) || beat < sectionBeat)
                sectionBeat = beat;
            bool isBar = isOnBeat && (long)Math.Round(beat) % 4 == 0;
            if (beat - sectionBeat >= MaxSectionBeats && isBar)
                isSectionDue = true;
            // A change is noticed some seconds late, so it waits for the next bar only.
            if (isSectionDue && (isBar || double.IsNaN(note.Beat)))
            {
                NextLook();
                sectionBeat = beat;
            }

            if (beat - lastSpeedBeat >= 8 || beat < lastSpeedBeat)
            {
                lastSpeedBeat = beat;
                Cue?.Invoke(new LightCue(note.Position, CueKind.LaserSpeed, Value: 1 + Math.Round(6 * energy.Energy + 3 * random.NextDouble())));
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
            if (Math.Sqrt(distance / 4) > NewSectionDistance && sectionSeconds >= minSeconds)
                isSectionDue = true;
        }

        private void OnDrop()
        {
            long now = Position;
            if (FindDrop(now) is { } drop && drop > heard)
            {
                long start = Math.Max(drop - ToSamples(DimSeconds), heard);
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
            NextLook();
            Cue?.Invoke(new LightCue(position, CueKind.Drop));
            Cue?.Invoke(new LightCue(position, CueKind.Spin, Value: look.SpinDirection));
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
