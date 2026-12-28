namespace BeatLED_Remastered.Services
{
    /// <summary>
    /// Everything else that BeatLED finds in the music, as further inputs for a painter: hits, triplets, parts, drops and
    /// build-ups. They are known some seconds late, so only the painter that works that much later can use them.
    /// </summary>
    public sealed partial class LightshowDirector
    {
        /// <summary>
        /// Inputs after those of <see cref="LightshowFeatures"/>. The model was trained with exactly these, so after any
        /// change here or in what they come from it has to be trained again.
        /// </summary>
        internal const int ExtraCount = 27;
        /// <summary>From here on a noise that starts counts as a hi-hat, if there is no drum.</summary>
        private const double MinHiHat = 0.3;

        /// <summary>Ranges of the <see cref="HitDetector"/> whose onsets are inputs. It has more by now.</summary>
        private const int ExtraRanges = 5;

        private readonly List<long> knownSections = [], knownDrops = [];

        /// <summary>For the training: the inputs of the painter, raised for each frame in order.</summary>
        internal event Action<long, float[]>? PainterFed;

        /// <param name="moment">The newest one that is known, about a second older than the position.</param>
        private void AddExtras(long position, LightshowBuildUps.Moment moment, Span<float> to)
        {
            to.Clear();
            long half = sampleRate / (2 * LightshowFeatures.FramesPerSecond);
            double beat = double.NaN;
            bool isDrum = false;
            for (int i = 0; i < notes.Count; i++)
            {
                var note = notes[i];
                if (note.Position - position > sampleRate)
                    break;
                if (note.Position <= position + half && !double.IsNaN(note.Beat))
                    beat = note.Beat + ToSeconds(position - note.Position) / note.Period;
                if (Math.Abs(note.Position - position) <= ToSamples(0.03))
                    isDrum |= note.Hit.IsDrum;
                if (note.Position < position - half || note.Position >= position + half)
                    continue;
                var hit = note.Hit;
                to[0] = Math.Max(to[0], (float)hit.Kick / 2);
                to[1] = Math.Max(to[1], (float)hit.Snare / 2);
                to[2] = Math.Max(to[2], (float)hit.Melody / 2);
                to[3] = Math.Max(to[3], (float)hit.Strength);
                if (IsTriplet(i))
                    to[10] = 1;
                if (IsInFill(i))
                    to[11] = 1;
            }
            for (int range = 0; range < ExtraRanges; range++)
                to[4 + range] = (float)hits.GetRise(range, position);
            if (!isDrum && hits.IsHiHat(position, MinHiHat))
                to[9] = to[4 + HitDetector.Noise];
            if (!double.IsNaN(beat))
            {
                to[12] = (float)Math.Sin(Math.PI / 2 * beat);
                to[13] = (float)Math.Cos(Math.PI / 2 * beat);
            }

            (double sinceSection, _) = Measure(knownSections);
            to[14] = sinceSection < 0.1 ? 1 : 0;
            to[15] = (float)Math.Exp(-sinceSection / 8);
            var (sinceDrop, untilDrop) = Measure(knownDrops);
            to[16] = (float)Math.Exp(-sinceDrop / 4);
            to[17] = (float)Math.Exp(-untilDrop / 4);
            to[18] = (float)GetEnergy(position);
            to[19] = (float)GetEnergy(position + 2 * sampleRate);
            to[20] = (float)GetEnergy(position + 6 * sampleRate);
            to[21] = beats.Part switch { SongPart.HalfTime => -1, SongPart.DoubleTime => 1, _ => 0 };
            to[22] = (float)moment.Chance;
            to[23] = (float)moment.Progress;
            to[24] = (float)moment.End;
            to[25] = (float)moment.Speed;
            to[26] = (float)Math.Clamp((hits.GetVolume(position, position + ToSamples(0.4)) - hits.GetVolume(position - ToSamples(0.4), position)) / 10, -1, 1);

            (double Since, double Until) Measure(List<long> events)
            {
                double since = 1000, until = 1000;
                foreach (long at in events)
                {
                    double seconds = ToSeconds(position - at);
                    if (seconds >= 0)
                        since = Math.Min(since, seconds);
                    else
                        until = Math.Min(until, -seconds);
                }
                return (since, until);
            }
        }

        private void Remember(List<long> events, long position)
        {
            events.Add(position);
            events.RemoveAll(at => at < position - ToSamples(60));
        }
    }
}
