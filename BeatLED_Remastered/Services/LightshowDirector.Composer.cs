namespace BeatLED_Remastered.Services
{
    /// <summary>
    /// The show that a <see cref="LightshowComposer"/> writes. It decides everything itself: which lights, how, and their
    /// colors. Only drops are found by the rules, as they know them for sure.
    /// </summary>
    public sealed partial class LightshowDirector
    {
        /// <summary>Lights that nothing happened to for so long go out.</summary>
        private const double MaxComposedHoldSeconds = 8;
        /// <summary>Moments per minute that light up, from no energy to all, and for <see cref="WildDropSeconds"/> after a drop. Mappers use about 200.</summary>
        private const double CalmPace = 80, LoudPace = 230, DropPace = 320;

        private LightshowComposer? composer;
        private long composedUntil;
        private readonly ComposedEvent[] lastComposed = new ComposedEvent[GroupCount];

        private bool HasModel => runner is not null || composer is not null || painter is not null;

        /// <summary>Writes the whole show if there is enough look-ahead, otherwise and with null it is <see cref="Model"/> or the rules. Takes effect with the next audio.</summary>
        public ComposerModel? ComposerModel { get; set; }

        /// <summary>Whether the composer writes the show. It cannot if none of its networks gets along with the look-ahead.</summary>
        private bool PrepareComposer(double secondsAhead)
        {
            int best = -1;
            for (int i = 0; i < ComposerModel?.NetworkCount; i++)
            {
                double tolerance = composer is not null && i == network ? ModelToleranceSeconds : 0;
                if (secondsAhead >= ComposerModel.GetAheadSeconds(i) + ModelReserveSeconds - tolerance)
                    best = i;
            }
            if (best < 0)
            {
                if (composer is not null)
                    StopModel();
                return false;
            }
            if (composer is not null && best == network)
                return true;

            StopModel();
            network = best;
            composedUntil = Position;
            Array.Clear(lastComposed);
            composer = new LightshowComposer(ComposerModel!, sampleRate, best, random);
            composer.Written += OnComposed;
            features = new LightshowFeatures(sampleRate);
            featuresStart = Position;
            NextComposedPart();
            features.Frame += (position, values) =>
            {
                composer!.SetGroups(groups);
                composer.Process(position + featuresStart, values);
            };
            return true;
        }

        /// <summary>
        /// Another part of the song gets another style, and the composer forgets what it has written before. Without this
        /// it repeats the same patterns for the whole song.
        /// </summary>
        private void NextComposedPart()
        {
            if (composer is null)
                return;
            double energy = GetEnergy(composedUntil);
            bool isWild = composedUntil >= lastDrop && composedUntil - lastDrop < ToSamples(WildDropSeconds);
            double loud = isWild ? 1 : Math.Clamp((energy - 0.4) / 0.4, 0, 1);
            composer.StartPart(new ComposerStyle(
                SingleLights: Between(0.45, 0.85),
                PerMinute: Between(300, 450) + 500 * loud,
                ColorCount: Between(3, 7),
                White: Between(0, 0.12),
                Staying: Between(0.2, 0.6),
                GroupsAtOnce: isWild ? Between(3.5, 5) : Between(1.3, 2) + 0.7 * loud,
                Repeating: Between(0.5, 0.8)), forgetsColors: random.NextDouble() < 0.6);

            double Between(double least, double most) => least + (most - least) * random.NextDouble();
        }

        private void OnComposed(long position, ReadOnlySpan<ComposedEvent> events, bool spins)
        {
            composedUntil = position;
            Decide(position); // drops
            double energy = GetEnergy(position);
            composer!.Pace = energy < 0.05 ? 0
                : position >= lastDrop && position - lastDrop < ToSamples(WildDropSeconds) ? DropPace : CalmPace + (LoudPace - CalmPace) * energy;
            long at = Snap(position);
            if (spins)
                Cue?.Invoke(new LightCue(at, CueKind.Spin, Value: random.Next(2)));
            for (int group = 0; group < events.Length; group++)
            {
                if (events[group].Slots != 0)
                    Send(at, group, events[group]);
            }
        }

        private void Send(long position, int group, ComposedEvent value)
        {
            var (kind, seconds) = value.Kind switch
            {
                ComposedKind.Off => (CueKind.Release, 0.12),
                ComposedKind.QuickFade => (CueKind.Fade, 0.25),
                ComposedKind.Fade => (CueKind.Fade, 0.6),
                ComposedKind.LongFade => (CueKind.Fade, 1.4),
                ComposedKind.Hold => (CueKind.Hold, 0),
                _ => (CueKind.Flash, 0.0)
            };
            if (value.Kind != ComposedKind.Off)
            {
                lastComposed[group] = value;
                lastLit = position;
                (heldSince[group], heldUntil[group]) = (position, position + ToSamples(MaxComposedHoldSeconds));
            }
            Cue?.Invoke(new LightCue(position, kind, group, Value: seconds, Composed: value));
        }

        /// <summary>All lights at once, in the colors that the composer used last.</summary>
        private void BurstComposed(long position)
        {
            foreach (int group in groups)
            {
                var last = lastComposed[group];
                if (last.Slots == 0)
                    last = lastComposed.FirstOrDefault(other => other.Slots != 0, new ComposedEvent(0, ComposedKind.Flash, ComposerModel.White, ComposerModel.White, 2, false));
                Send(position, group, last with { Slots = 0xFF, Kind = ComposedKind.Flash, Brightness = 2, IsAlone = false });
            }
        }
    }
}
