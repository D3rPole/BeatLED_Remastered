using BeatLED_Remastered.Services;

namespace BeatLED_Remastered.Effects.Beat
{
    /// <summary>
    /// The beat as seen by one effect instance. Call <see cref="Update"/> once per frame.
    /// <para>
    /// It counts steps, one per beat of the detected tempo. The energy of the song never changes that: it is not reliable
    /// enough to decide between half and double time. Only <see cref="FollowParts"/> would.
    /// </para>
    /// </summary>
    public sealed class BeatClock
    {
        private const double FadeSeconds = 0.6;
        /// <summary>No double time above this tempo: the steps would come too fast to see, and flash unpleasantly.</summary>
        private const double MaxDoubledBpm = 205;

        /// <summary>
        /// Whether <see cref="SongPart"/> sets the speed. Off, because the detection still misses most parts and reports
        /// wrong ones, which would show on the lights. The settings panel shows the part either way.
        /// </summary>
        private static readonly bool FollowParts = false;

        private readonly BpmService bpmService = Program.Services.GetRequiredService<BpmService>();
        private bool isStarted;
        private long lastBeat;
        // The current speed counts from here.
        private long baseBeat;
        private double basePosition;

        /// <summary>Steps so far including the fraction to the next one. Never runs backwards, rests without a rhythm.</summary>
        public double Position { get; private set; }
        /// <summary>Number of the current step.</summary>
        public int Beat => (int)Math.Floor(Position);
        /// <summary>Way from the current step (0) to the next one (1).</summary>
        public double Phase => Position - Math.Floor(Position);
        /// <summary>True for exactly one frame per step.</summary>
        public bool IsBeat { get; private set; }
        /// <summary>Steps per beat: 1, or 0.5 and 2 in the parts of <see cref="FollowParts"/>.</summary>
        public double Speed { get; private set; } = 1;
        /// <summary>1 while a rhythm is running, fades to 0 without one. Multiply the brightness with it.</summary>
        public double Presence { get; private set; }

        public void Update(double deltaSeconds)
        {
            var now = bpmService.Position;
            int previous = Beat;
            if (now.IsRunning)
            {
                if (!isStarted)
                {
                    basePosition = baseBeat = lastBeat = now.Beat;
                }
                else if (now.Beat != lastBeat)
                {
                    lastBeat = now.Beat;
                    double reached = basePosition + (now.Beat - baseBeat) * Speed;
                    // Only change between two steps, or half time would leave the beat.
                    if (reached == Math.Floor(reached))
                    {
                        basePosition = reached;
                        baseBeat = now.Beat;
                        Speed = FollowParts ? GetSpeed(now.Part) : 1;
                    }
                }

                double position = basePosition + (now.Beat - baseBeat + Math.Min(now.Phase, 0.9999)) * Speed;
                Position = isStarted ? Math.Max(Position, position) : position;
            }
            IsBeat = isStarted && Beat != previous;
            isStarted |= now.IsRunning;
            Presence = Math.Clamp(Presence + (now.IsRunning ? deltaSeconds : -deltaSeconds) / FadeSeconds, 0, 1);
        }

        private double GetSpeed(SongPart part) => part switch
        {
            SongPart.HalfTime => 0.5,
            SongPart.DoubleTime when bpmService.Bpm <= MaxDoubledBpm => 2,
            _ => 1,
        };

        /// <summary>Hit on the step that fades until the next one: 1 to nearly 0.</summary>
        public double Pulse(double speed = 4) => Math.Exp(-Phase * speed);
    }
}
