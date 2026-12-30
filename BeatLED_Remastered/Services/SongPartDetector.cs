using BeatLED_Remastered.Data;

namespace BeatLED_Remastered.Services
{
    /// <summary>A build-up or a drop, in seconds from the start of the song. Only a build-up has an end.</summary>
    public readonly record struct DetectedPart(TrainingMarkerKind Kind, double Start, double? End);

    /// <summary>
    /// Finds the build-ups and drops of a whole song, with the same network and trackers as the live lightshow
    /// (<see cref="LightshowBuildUps"/>, <see cref="EnergyTracker"/>) and much faster than real time.
    /// <para>
    /// As the whole song is known, it places the end of a build-up better than the live show: where the network is most
    /// sure of it, not where it is sure that it is over. On 62 maps not used for training, half of the ends are within
    /// 0.2 s of those in the notes, but the starts are 3 s off on average. 30 of 59 clear build-ups are found.
    /// </para>
    /// </summary>
    public static class SongPartDetector
    {
        /// <summary>Two drops closer than this are the same one, found in two ways. Within a build-up there is none.</summary>
        private const double SameDropSeconds = 4;
        /// <summary>The energy tells a drop up to this long after it happened, or just before its first hit.</summary>
        private const double DropDelaySeconds = 1.8, DropWaitSeconds = 1;
        /// <summary>The music gets louder by at least this at a drop, in dB.</summary>
        private const double MinDropJump = 2;
        /// <summary>Audio known after a hit before it is measured how much louder the music got.</summary>
        private const double HitDelaySeconds = 0.5;

        /// <summary>The end of a build-up moves to a drum hit so close to it.</summary>
        private const double SnapSeconds = 0.3;

        /// <param name="Jump">How much louder the music is after the hit, in dB.</param>
        private readonly record struct DrumHit(double Seconds, double Jump);

        private readonly record struct BuildUpFrame(double Seconds, LightshowBuildUps.Moment Moment);

        /// <param name="samples">The song in mono at its own sample rate.</param>
        public static List<DetectedPart> Find(float[] samples, int sampleRate, CancellationToken ct = default)
        {
            var frames = new List<BuildUpFrame>();
            var hits = new List<DrumHit>();
            var energyDrops = new List<double>();
            Listen(samples, sampleRate, frames, hits, energyDrops, ct);

            var parts = new List<DetectedPart>();
            foreach (var (start, end) in FindBuildUps(frames))
            {
                // A build-up leads to a drop. How much louder the music gets does not tell the real ones from the others.
                double drop = hits.Where(hit => Math.Abs(hit.Seconds - end) <= SnapSeconds)
                    .OrderBy(hit => Math.Abs(hit.Seconds - end)).Select(hit => hit.Seconds).FirstOrDefault(end);
                parts.Add(new(TrainingMarkerKind.BuildUp, start, drop));
                parts.Add(new(TrainingMarkerKind.Drop, drop, null));
            }
            foreach (double told in energyDrops)
            {
                double? drop = FindLoudest(hits, told - DropDelaySeconds, told - 0.1)
                    ?? hits.Where(hit => hit.Seconds >= told && hit.Seconds <= told + DropWaitSeconds).Select(hit => (double?)hit.Seconds).FirstOrDefault();
                if (drop is { } at && !parts.Any(part => at > part.Start - SameDropSeconds && at < (part.End ?? part.Start) + SameDropSeconds
                    && (part.Kind == TrainingMarkerKind.Drop || at > part.Start)))
                    parts.Add(new(TrainingMarkerKind.Drop, at, null));
            }
            return [.. parts.OrderBy(part => part.Start)];
        }

        private static void Listen(float[] samples, int sampleRate, List<BuildUpFrame> frames, List<DrumHit> found, List<double> drops, CancellationToken ct)
        {
            var beats = new BeatTracker(sampleRate);
            var energy = new EnergyTracker(sampleRate);
            var hits = new HitDetector(sampleRate);
            energy.Drop += () => drops.Add(ToSeconds(hits.Position));
            var waiting = new Queue<Hit>();
            hits.Found += hit =>
            {
                if (hit.IsDrum)
                    waiting.Enqueue(hit);
            };

            LightshowFeatures? features = null;
            if (LightshowBuildUps.Installed is { } model)
            {
                features = new LightshowFeatures(sampleRate);
                // The network that hears the most of what comes.
                var runner = new LightshowModelRunner(model, sampleRate, model.NetworkCount - 1);
                features.Frame += (position, values) => runner.Process(position, values);
                runner.Outputs += (position, outputs) => frames.Add(new(ToSeconds(position), LightshowBuildUps.Moment.From(outputs)));
            }

            int slice = sampleRate / 100;
            // Silence at the end, so everything before it is decided.
            double after = Math.Max(LightshowBuildUps.Installed is { } used ? used.GetAheadSeconds(used.NetworkCount - 1) : 0, HitDelaySeconds) + 0.5;
            long end = samples.Length + (long)(after * sampleRate);
            var silence = new float[slice];
            for (long at = 0; at < end; at += slice)
            {
                ct.ThrowIfCancellationRequested();
                var part = at + slice <= samples.Length ? samples.AsSpan((int)at, slice) : silence;
                beats.Process(part);
                energy.Process(part);
                hits.Process(part);
                features?.Process(part, beats, energy);
                while (waiting.TryPeek(out var hit) && ToSeconds(hits.Position - hit.Position) >= HitDelaySeconds)
                {
                    waiting.Dequeue();
                    found.Add(new(ToSeconds(hit.Position), GetJump(hit.Position)));
                }
            }

            double GetJump(long position) =>
                hits.GetVolume(position, position + ToSamples(0.4)) - hits.GetVolume(position - ToSamples(0.6), position - ToSamples(0.03));
            double ToSeconds(long position) => (double)position / sampleRate;
            long ToSamples(double seconds) => (long)(seconds * sampleRate);
        }

        private static List<(double Start, double End)> FindBuildUps(List<BuildUpFrame> frames)
        {
            const double frame = 1.0 / LightshowFeatures.FramesPerSecond;
            var found = new List<(double, double)>();
            double chance = 0;
            int first = -1;
            for (int i = 0; i < frames.Count; i++)
            {
                chance += (frames[i].Moment.Chance - chance) * (1 - Math.Exp(-frame / 0.25));
                if (first < 0 && chance >= LightshowDirector.SureBuildUp)
                    first = i;
                if (first >= 0 && (chance < LightshowDirector.OverBuildUp || i == frames.Count - 1))
                {
                    if ((i - first) * frame >= LightshowDirector.MinBuildUpSeconds)
                        found.Add((frames[first].Seconds, FindEnd(first, i)));
                    first = -1;
                }
            }
            return found;

            double FindEnd(int first, int last)
            {
                int from = Math.Max(first, last - (int)(1.5 / frame)), to = Math.Min(last + (int)(0.5 / frame), frames.Count);
                return frames.Take(from..to).MaxBy(moment => moment.Moment.End).Seconds;
            }
        }

        /// <summary>The hit at which the music got louder the most.</summary>
        private static double? FindLoudest(List<DrumHit> hits, double from, double to)
        {
            double? best = null;
            double most = MinDropJump;
            foreach (var hit in hits)
            {
                if (hit.Seconds < from || hit.Seconds > to || hit.Jump <= most)
                    continue;
                (best, most) = (hit.Seconds, hit.Jump);
            }
            return best;
        }
    }
}
