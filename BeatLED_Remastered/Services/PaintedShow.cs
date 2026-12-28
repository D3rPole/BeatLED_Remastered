namespace BeatLED_Remastered.Services
{
    /// <summary>
    /// Finishes the pictures of the <see cref="LightshowPainter"/> where that one is weak: it often gets dark before a drop,
    /// does not follow a build-up, and in loud parts groups may stay on without any movement. Everything else is left as
    /// it is. Not thread safe, one call per picture.
    /// </summary>
    internal sealed class PaintedShow
    {
        private const int Groups = LightshowDirector.GroupCount, Slots = LightshowPainter.Slots;
        private const double FrameSeconds = 1.0 / LightshowFeatures.FramesPerSecond;
        /// <summary>A light below this counts as dark, and so long all may be dark before the glow comes.</summary>
        private const double DarkLevel = 0.12, DarkSeconds = 0.4;
        /// <summary>Hits closer than this do not count, or the lights would flicker.</summary>
        private const double MinHitSeconds = 0.1, HitFadeSeconds = 0.16;
        /// <summary>How much a steady group dims between the hits.</summary>
        private const double SteadyDepth = 0.6;
        private const double MaxLaserSpeed = 25;

        /// <param name="BuildUp">How much this is a build-up, 0..1, and how far it has come.</param>
        /// <param name="NoteSpeed">How fast a mapper would place the notes, 0..1.</param>
        /// <param name="Pitch">How high the music sounds, compared with the last seconds, 0..1.</param>
        /// <param name="HasSound">False in a pause of the music. That one may be dark.</param>
        /// <param name="SecondsSinceDrop">Large if there was none.</param>
        public readonly record struct Music(double BuildUp, double Progress, double NoteSpeed, double Pitch, double Energy,
            bool HasSound, bool IsHit, double SecondsSinceDrop);

        /// <summary>The color that each group had last, with its strongest part at 1.</summary>
        private readonly double[,] palette = new double[Groups, 3];
        private readonly bool[] hasColor = new bool[Groups];
        private readonly double[] hits = new double[Groups], before = new double[Groups], motion = new double[Groups], usual = new double[Groups];
        private double sinceHit = 1, darkSeconds, glow, buildUp, progress, silentSeconds, volume = 1;
        private int hitCount;

        /// <summary>For the lasers, in the units of a beatmap.</summary>
        public double LaserSpeed { get; private set; } = 3;

        /// <param name="colors">Red, green and blue of each light, 0..1. Changed in place.</param>
        public void Finish(float[] colors, Music music)
        {
            sinceHit += FrameSeconds;
            for (int group = 0; group < Groups; group++)
                hits[group] *= Math.Exp(-FrameSeconds / HitFadeSeconds);
            if (music.IsHit && sinceHit >= MinHitSeconds)
            {
                sinceHit = 0;
                hitCount++;
                for (int group = 0; group < Groups; group++)
                {
                    // Neighbours take turns.
                    if ((group + hitCount) % 2 == 0)
                        hits[group] = 1;
                }
            }
            buildUp = Follow(buildUp, music.BuildUp, music.BuildUp > buildUp ? 0.4 : 0.1);
            progress = buildUp < 0.05 ? music.Progress : Follow(progress, music.Progress, 0.5);

            double brightest = 0;
            for (int group = 0; group < Groups; group++)
                brightest = Math.Max(brightest, Learn(colors, group));
            darkSeconds = brightest < DarkLevel && music.HasSound ? darkSeconds + FrameSeconds : 0;
            glow = Follow(glow, darkSeconds > DarkSeconds ? 1 : 0, darkSeconds > 0 ? 0.4 : 0.25);

            AddMovement(colors, music);
            AddBuildUp(colors, music);
            AddGlow(colors, music);
            SetLaserSpeed(music);

            // The network paints on in silence, and its last picture stays while the music is paused.
            silentSeconds = music.HasSound ? 0 : silentSeconds + FrameSeconds;
            volume = Follow(volume, silentSeconds > 0.25 ? 0 : 1, silentSeconds > 0.25 ? 0.25 : 0.05);
            for (int i = 0; i < colors.Length; i++)
                colors[i] *= (float)volume;
        }

        /// <summary>Remembers color and movement of a group. Returns its brightest light.</summary>
        private double Learn(float[] colors, int group)
        {
            double sum = 0, best = 0;
            int bestAt = 0;
            for (int slot = 0; slot < Slots; slot++)
            {
                int at = (group * Slots + slot) * 3;
                double level = Math.Max(colors[at], Math.Max(colors[at + 1], colors[at + 2]));
                sum += level / Slots;
                if (level > best)
                    (best, bestAt) = (level, at);
            }
            if (best > 0.2)
            {
                double share = hasColor[group] ? 1 - Math.Exp(-FrameSeconds / 0.5) : 1;
                for (int part = 0; part < 3; part++)
                    palette[group, part] += (colors[bestAt + part] / best - palette[group, part]) * share;
                hasColor[group] = true;
            }
            motion[group] = Follow(motion[group], Math.Abs(sum - before[group]) / FrameSeconds, 1.5);
            usual[group] = Follow(usual[group], sum, 1);
            before[group] = sum;
            return best;
        }

        /// <summary>Groups that stay on in a loud part get dimmer between the hits.</summary>
        private void AddMovement(float[] colors, Music music)
        {
            double loud = Rise(music.Energy, 0.45, 0.65) * (1 - buildUp);
            if (loud <= 0)
                return;
            Span<double> still = stackalloc double[Groups];
            double all = 0, lit = 1e-6;
            for (int group = 0; group < Groups; group++)
            {
                double isLit = Rise(usual[group], 0.1, 0.3);
                still[group] = (1 - Rise(motion[group], 0.6, 1.8)) * isLit;
                all += still[group];
                lit += isLit;
            }
            all /= lit;
            for (int group = 0; group < Groups; group++)
            {
                // One steady group beside others that move is a look that mappers like.
                double amount = still[group] * (0.3 + 0.7 * all) * loud;
                float factor = (float)(1 - SteadyDepth * amount * (1 - hits[group]));
                for (int i = group * Slots * 3; i < (group + 1) * Slots * 3; i++)
                    colors[i] *= factor;
            }
        }

        /// <summary>The lights of each group fill up until the drop, brighter and paler, and jump with the hits, which come faster and faster.</summary>
        private void AddBuildUp(float[] colors, Music music)
        {
            if (buildUp < 0.01)
                return;
            double height = 0.15 + 0.85 * (0.65 * progress + 0.35 * music.Pitch * (0.5 + 0.5 * progress));
            double pale = 0.4 * progress * progress;
            for (int group = 0; group < Groups; group++)
            {
                double level = buildUp * (0.35 + 0.65 * progress) * (0.45 + 0.55 * hits[group]);
                for (int slot = 0; slot < Slots; slot++)
                {
                    double fill = Math.Clamp(height * Slots - slot, 0, 1);
                    for (int part = 0; part < 3; part++)
                    {
                        int at = (group * Slots + slot) * 3 + part;
                        double color = GetColor(group, part);
                        color += (1 - color) * pale;
                        colors[at] = (float)Math.Max(colors[at] * (1 - 0.8 * buildUp), color * level * fill);
                    }
                }
            }
        }

        /// <summary>In place of darkness a soft light in each group that moves with the pitch.</summary>
        private void AddGlow(float[] colors, Music music)
        {
            double amount = glow * (1 - buildUp);
            if (amount < 0.01)
                return;
            for (int group = 0; group < Groups; group++)
            {
                double level = amount * (0.25 + 0.35 * music.Energy + 0.15 * hits[group]);
                for (int slot = 0; slot < Slots; slot++)
                {
                    double distance = (slot - music.Pitch * (Slots - 1)) / 2;
                    double shape = Math.Exp(-distance * distance);
                    for (int part = 0; part < 3; part++)
                    {
                        int at = (group * Slots + slot) * 3 + part;
                        colors[at] = (float)Math.Max(colors[at], GetColor(group, part) * level * shape);
                    }
                }
            }
        }

        private void SetLaserSpeed(Music music)
        {
            double drive = 0.6 * music.Energy + 0.4 * music.NoteSpeed;
            double speed = 1 + 18 * drive * drive;
            speed += 9 * Math.Exp(-Math.Max(music.SecondsSinceDrop, 0) / 4);
            speed += (4 + 20 * progress - speed) * buildUp;
            LaserSpeed = Follow(LaserSpeed, Math.Clamp(speed, 1, MaxLaserSpeed), 0.3);
        }

        /// <summary>A group that was dark so far takes the color of another one.</summary>
        private double GetColor(int group, int part)
        {
            for (int i = 0; i < Groups; i++)
            {
                if (hasColor[(group + i) % Groups])
                    return palette[(group + i) % Groups, part];
            }
            return part == 2 ? 1 : 0.2;
        }

        private static double Follow(double value, double target, double seconds) => value + (target - value) * (1 - Math.Exp(-FrameSeconds / seconds));

        private static double Rise(double value, double from, double to)
        {
            double share = Math.Clamp((value - from) / (to - from), 0, 1);
            return share * share * (3 - 2 * share);
        }
    }
}
