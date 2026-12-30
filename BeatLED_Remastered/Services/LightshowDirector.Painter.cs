namespace BeatLED_Remastered.Services
{
    /// <summary>
    /// The show of a <see cref="LightshowPainter"/>: a <see cref="CueKind.Paint"/> for each of its pictures, finished by a
    /// <see cref="PaintedShow"/> that knows the build-ups, drops and hits.
    /// </summary>
    public sealed partial class LightshowDirector
    {
        private const double DropFlashSeconds = 0.4;
        /// <summary>A build-up must be this sure, for so long, that its end is taken for a drop.</summary>
        internal const double SureBuildUp = 0.3, OverBuildUp = 0.16, MinBuildUpSeconds = 1.5;
        /// <summary>The music gets louder by at least this at the end of a build-up, in dB, or there is no drop.</summary>
        private const double MinDropJump = 2;
        /// <summary>The highest and lowest pitch are forgotten in this time.</summary>
        private const double PitchSeconds = 12;
        private const int LaserFrames = 10;

        /// <summary>What a picture needs to know about its moment besides the colors.</summary>
        private readonly record struct Sound(double Pitch, bool IsAudible);

        private LightshowModelRunner? painter;
        private LightshowModelRunner? buildUps;
        private int buildUpNetwork;
        private LightshowModel? usedPainter;
        private LightshowBuildUps.Moment newestMoment;
        private PaintedShow painted = new();
        /// <summary>The painter works later than it could if the build-ups need to hear more.</summary>
        private readonly Queue<(long Position, float[] Values)> unpainted = new();
        private readonly Queue<Sound> sounds = new();
        private readonly Queue<LightshowBuildUps.Moment> buildUpMoments = new();
        private double lowPitch, highPitch, pitch;
        private double buildUpChance, buildUpSeconds;
        private long buildUpDrop, paintedHit;
        private double paintedBeat = double.NaN;
        private int paintedFrames;

        /// <summary>Paints the lights if there is enough look-ahead, null for the others. Takes effect with the next audio.</summary>
        public LightshowModel? PainterModel { get; set; }
        /// <summary>Takes the place of the other painter where the look-ahead is long enough for all that it needs, null if there is none.</summary>
        internal LightshowModel? FullPainterModel { get; set; }
        /// <summary>Finds build-ups for the painter, null if there are none.</summary>
        public LightshowModel? BuildUpModel { get; set; }

        /// <summary>Whether build-ups are found now, which only the painter needs.</summary>
        internal bool HearsBuildUps => buildUps is not null;

        /// <summary>Whether the painter makes the show.</summary>
        private bool PreparePainter(double secondsAhead)
        {
            int best = FindNetwork(PainterModel, painter is null || usedPainter != PainterModel ? -1 : network, secondsAhead);
            if (best < 0)
            {
                if (painter is not null)
                    StopModel();
                return false;
            }
            int bestBuildUps = FindNetwork(BuildUpModel, buildUps is null ? -1 : buildUpNetwork, secondsAhead);
            var model = PainterModel!;
            if (FullPainterModel is not null && bestBuildUps > 0)
                (model, best) = (FullPainterModel, 0); // it can wait for what the other network hears
            if (painter is not null && model == usedPainter && best == network && bestBuildUps == (buildUps is null ? -1 : buildUpNetwork))
                return true;

            StopModel();
            network = best;
            usedPainter = model;
            var runner = new LightshowModelRunner(model, sampleRate, best);
            painter = runner;
            NextPaintedStyle();
            runner.Outputs += OnPainted;
            int wait = 0;
            LightshowModelRunner? listener = null;
            if (bestBuildUps >= 0)
            {
                buildUpNetwork = bestBuildUps;
                buildUps = listener = new LightshowModelRunner(BuildUpModel!, sampleRate, bestBuildUps);
                listener.Outputs += (_, outputs) => buildUpMoments.Enqueue(newestMoment = LightshowBuildUps.Moment.From(outputs));
                wait = Math.Max(BuildUpModel!.Networks[bestBuildUps].Delay - model.Networks[best].Delay, 0);
            }
            painted = new PaintedShow();
            newestMoment = LightshowBuildUps.Moment.None;
            (lowPitch, highPitch, pitch) = (0.3, 0.5, 0.4);
            (buildUpChance, buildUpSeconds, buildUpDrop, paintedHit) = (0, 0, 0, Position);
            features = new LightshowFeatures(sampleRate);
            featuresStart = Position;
            features.Frame += (position, values) =>
            {
                listener?.Process(position + featuresStart, values);
                var inputs = new float[model.InputCount];
                values.CopyTo(inputs, 0);
                unpainted.Enqueue((position + featuresStart, inputs));
                sounds.Enqueue(Listen(values));
                if (unpainted.Count > wait)
                {
                    var (due, late) = unpainted.Dequeue();
                    if (late.Length > LightshowFeatures.Count)
                        AddExtras(due, newestMoment, late.AsSpan(LightshowFeatures.Count));
                    PainterFed?.Invoke(due, late);
                    runner.Process(due, late);
                }
            };
            return true;
        }

        /// <summary>The network that hears the most of what the look-ahead allows, -1 if there is none.</summary>
        private static int FindNetwork(LightshowModel? model, int current, double secondsAhead)
        {
            int best = -1;
            for (int i = 0; i < model?.NetworkCount; i++)
            {
                double tolerance = i == current ? ModelToleranceSeconds : 0;
                if (secondsAhead >= model.GetAheadSeconds(i) + ModelReserveSeconds - tolerance)
                    best = i;
            }
            return best;
        }

        private void StopPainter()
        {
            painter = null;
            buildUps = null;
            unpainted.Clear();
            sounds.Clear();
            buildUpMoments.Clear();
        }

        private void OnPainted(long position, float[] outputs)
        {
            var moment = buildUpMoments.TryDequeue(out var heardMoment) ? heardMoment : LightshowBuildUps.Moment.None;
            var sound = sounds.TryDequeue(out var heardSound) ? heardSound : new Sound(0.5, true);
            FollowBuildUp(position, moment);
            Decide(position); // drops, and a new style with them

            bool isHit = IsPaintedHit(position, moment.Progress);

            float[] colors = LightshowPainter.ToColors(outputs);
            double sinceDrop = ToSeconds(position - lastDrop);
            painted.Finish(colors, new PaintedShow.Music(buildUpSeconds > 0 ? Math.Clamp((buildUpChance - 0.18) / 0.14, 0, 1) : 0, moment.Progress,
                moment.Speed, sound.Pitch, GetEnergy(position), sound.IsAudible, isHit, sinceDrop < 0 ? 1000 : sinceDrop));

            double flash = 1 - sinceDrop / DropFlashSeconds;
            if (flash is > 0 and <= 1)
            {
                for (int i = 0; i < colors.Length; i++)
                    colors[i] += (1 - colors[i]) * (float)flash;
            }
            Cue?.Invoke(new LightCue(position, CueKind.Paint, Painted: colors));
            if (paintedFrames++ % LaserFrames != 0)
                return;
            Cue?.Invoke(new LightCue(position, CueKind.LaserSpeed, Value: painted.LaserSpeed));
            if (buildUpSeconds > 0)
                Signal?.Invoke(new MusicSignal(position, MusicSignalKind.BuildUp, moment.Progress));
        }

        /// <summary>
        /// Whether the lights jump now: with the drums, but in a build-up on each beat, later on each half and quarter of it,
        /// as mappers place their notes there.
        /// </summary>
        private bool IsPaintedHit(long position, double progress)
        {
            bool isHit = false;
            double beat = double.NaN;
            foreach (var note in notes)
            {
                if (note.Position > position)
                    break;
                if (!double.IsNaN(note.Beat))
                    beat = note.Beat - drumOffset + ToSeconds(position - note.Position) / note.Period;
                isHit |= note.Position > paintedHit && note.Hit.Strength >= 0.3 && (note.Hit.IsDrum || buildUpSeconds > 0);
            }
            paintedHit = position;
            if (buildUpSeconds <= 0 || double.IsNaN(beat))
            {
                paintedBeat = double.NaN;
                return isHit;
            }
            int parts = progress < 0.45 ? 1 : progress < 0.75 ? 2 : 4;
            bool isNext = !(Math.Floor(beat * parts) <= Math.Floor(paintedBeat * parts));
            if (isNext || beat < paintedBeat - 1)
                paintedBeat = beat;
            return isNext;
        }

        /// <summary>The end of a clear build-up is a drop, also where the energy does not tell, as build-ups can be as loud.</summary>
        private void FollowBuildUp(long position, LightshowBuildUps.Moment moment)
        {
            const double frame = 1.0 / LightshowFeatures.FramesPerSecond;
            if (buildUpDrop > 0)
            {
                if (position < buildUpDrop)
                    return; // the lights rise until then
                if (Math.Abs(ToSeconds(position - lastDrop)) > 4)
                    Burst(position);
                (buildUpDrop, buildUpSeconds, buildUpChance) = (0, 0, 0);
                return;
            }
            buildUpChance += (moment.Chance - buildUpChance) * (1 - Math.Exp(-frame / 0.25));
            if (buildUpChance >= SureBuildUp)
                buildUpSeconds += frame;
            else if (buildUpChance < OverBuildUp && buildUpSeconds > 0)
            {
                if (buildUpSeconds >= MinBuildUpSeconds && FindBuildUpDrop(position) is { } drop)
                    buildUpDrop = Math.Max(drop, position + 1);
                else
                    buildUpSeconds = 0;
            }
        }

        /// <summary>The hit around the end of a build-up at which the music got louder the most.</summary>
        private long? FindBuildUpDrop(long end)
        {
            long? best = null;
            double most = MinDropJump;
            foreach (var note in notes)
            {
                if (note.Position < end - ToSamples(0.6) || note.Position > end + ToSamples(0.9) || !note.Hit.IsDrum)
                    continue;
                double jump = hits.GetVolume(note.Position, note.Position + ToSamples(0.3))
                    - hits.GetVolume(note.Position - ToSamples(0.4), note.Position - ToSamples(0.03));
                if (jump > most)
                    (best, most) = (note.Position, jump);
            }
            return best;
        }

        private Sound Listen(float[] values)
        {
            const int bands = 40;
            double sum = 1e-6, place = 0, all = 0;
            for (int band = 0; band < bands; band++)
            {
                double level = Math.Max(values[band] + values[band + bands] + 1, 0) / 2;
                all += level / bands;
                sum += level * level;
                place += level * level * band / (bands - 1);
            }
            place /= sum;
            const double frame = 1.0 / LightshowFeatures.FramesPerSecond;
            if (all > 0.08)
                pitch += (place - pitch) * (1 - Math.Exp(-frame / 0.15));
            lowPitch = Math.Min(pitch, lowPitch + (pitch - lowPitch) * frame / PitchSeconds);
            highPitch = Math.Max(pitch, highPitch + (pitch - highPitch) * frame / PitchSeconds);
            return new Sound(Math.Clamp((pitch - lowPitch) / Math.Max(highPitch - lowPitch, 0.12), 0, 1), all > 0.08);
        }

        private void NextPaintedStyle()
        {
            if (painter is not null)
                painter.Style = FixedStyle ?? random.Next(usedPainter!.StyleCount);
        }
    }
}
