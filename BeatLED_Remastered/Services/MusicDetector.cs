using System.Diagnostics;

namespace BeatLED_Remastered.Services
{
    /// <summary>
    /// Tells whether any music is playing, so the effects can show their default state when there is none.
    /// <para>
    /// No music means: no steady rhythm and no sound or almost no energy, for a moment. A quiet part or a break within
    /// a song keeps its rhythm, so it does not count.
    /// </para>
    /// </summary>
    public sealed class MusicDetector(BpmService bpmService, EnergyService energyService)
    {
        /// <summary>Loopback delivers nothing while no sound plays.</summary>
        private const double SilenceAfterSeconds = 0.3;
        /// <summary>Energy goes to 0 in silence. The upper value ends the default state, so it does not flicker.</summary>
        private const double LowEnergy = 0.08, SoundEnergy = 0.12;
        /// <summary>Below this there is only noise too quiet to hear, in which the tracker may still find a rhythm.</summary>
        private const double NoiseEnergy = 0.02;
        private const double HoldSeconds = 2;
        /// <summary>A tempo is still kept, but its rhythm is lost or only noise is left. It may be a very quiet part, so wait longer.</summary>
        private const double LostHoldSeconds = 6;
        /// <summary>A sound shorter than this, like a notification, was no song: return to the default state sooner.</summary>
        private const double ShortSoundSeconds = 6, ShortHoldSeconds = 0.5;

        private readonly Lock sync = new();
        // Guarded by sync. Times are in seconds.
        private bool hasMusic;
        private double lastSound = double.NegativeInfinity;
        private double soundStart = double.NegativeInfinity;

        /// <summary>False if nothing is playing. Every render loop asks once per frame.</summary>
        public bool HasMusic
        {
            get
            {
                lock (sync)
                {
                    double now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
                    bool hasTempo = bpmService.Bpm > 0;
                    bool hasAudio = energyService.SecondsWithoutAudio <= SilenceAfterSeconds;
                    bool isQuiet = !hasAudio
                        || energyService.Energy < (hasMusic ? LowEnergy : SoundEnergy);
                    if (!isQuiet)
                    {
                        if (!hasMusic)
                            soundStart = now;
                        hasMusic = true;
                        lastSound = now;
                    }
                    else if (hasTempo && !bpmService.IsLost && energyService.Energy >= NoiseEnergy)
                    {
                        // A quiet part or a short break, as a rhythm is forgotten after 2 s of silence.
                        hasMusic = true;
                        if (hasAudio)
                            lastSound = now;
                    }
                    else if (hasMusic)
                    {
                        double hold = hasTempo ? LostHoldSeconds
                            : lastSound - soundStart < ShortSoundSeconds ? ShortHoldSeconds
                            : HoldSeconds;
                        hasMusic = now - lastSound < hold;
                    }
                    return hasMusic;
                }
            }
        }
    }
}
