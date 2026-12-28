namespace BeatLED_Remastered.Services
{
    /// <summary>The show of a <see cref="LightshowPainter"/>: a <see cref="CueKind.Paint"/> for each of its pictures.</summary>
    public sealed partial class LightshowDirector
    {
        private const double DropFlashSeconds = 0.4;

        private LightshowModelRunner? painter;

        /// <summary>Paints the lights if there is enough look-ahead, null for the others. Takes effect with the next audio.</summary>
        public LightshowModel? PainterModel { get; set; }

        /// <summary>Whether the painter makes the show.</summary>
        private bool PreparePainter(double secondsAhead)
        {
            int best = -1;
            for (int i = 0; i < PainterModel?.NetworkCount; i++)
            {
                double tolerance = painter is not null && i == network ? ModelToleranceSeconds : 0;
                if (secondsAhead >= PainterModel.GetAheadSeconds(i) + ModelReserveSeconds - tolerance)
                    best = i;
            }
            if (best < 0)
            {
                if (painter is not null)
                    StopModel();
                return false;
            }
            if (painter is not null && best == network)
                return true;

            StopModel();
            network = best;
            var runner = new LightshowModelRunner(PainterModel!, sampleRate, best);
            painter = runner;
            NextPaintedStyle();
            runner.Outputs += (position, outputs) =>
            {
                Decide(position); // drops, and a new style with them
                float[] colors = LightshowPainter.ToColors(outputs);
                double flash = 1 - ToSeconds(position - lastDrop) / DropFlashSeconds;
                if (flash is > 0 and <= 1)
                {
                    for (int i = 0; i < colors.Length; i++)
                        colors[i] += (1 - colors[i]) * (float)flash;
                }
                Cue?.Invoke(new LightCue(position, CueKind.Paint, Painted: colors));
            };
            features = new LightshowFeatures(sampleRate);
            featuresStart = Position;
            features.Frame += (position, values) => runner.Process(position + featuresStart, values);
            return true;
        }

        private void NextPaintedStyle()
        {
            if (painter is not null)
                painter.Style = FixedStyle ?? random.Next(PainterModel!.StyleCount);
        }
    }
}
