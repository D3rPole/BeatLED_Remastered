using BeatLED_Remastered.Services;

namespace BeatLED_Remastered.Effects.Beat
{
    /// <summary>
    /// The beat as seen by one effect instance. Call <see cref="Update"/> once per frame.
    /// <para>
    /// It counts steps. Usually that is one per beat; calm parts run at half time (a step every second beat) and
    /// intense ones at double time (two steps per beat). So an effect gets slower and faster with the song but
    /// still arrives on the beat. With <see cref="FollowParts"/>, a half-time or double-time part of the song alone
    /// decides the speed.
    /// </para>
    /// </summary>
    public sealed class BeatClock
    {
        private const double FadeSeconds = 0.6;
        /// <summary>Drive at which the speed changes, and where it changes back (apart, so it does not flip on every beat).</summary>
        private const double ToDouble = 1.5, FromDouble = 1.25, ToHalf = 0.65, FromHalf = 0.72;
        /// <summary>A speed stays at least this long, except when a calm part ends in an intense one.</summary>
        private const int MinBeats = 8;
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
        private long speedSince;
        private SongPart part;

        /// <summary>Steps so far including the fraction to the next one. Never runs backwards, rests without a rhythm.</summary>
        public double Position { get; private set; }
        /// <summary>Number of the current step.</summary>
        public int Beat => (int)Math.Floor(Position);
        /// <summary>Way from the current step (0) to the next one (1).</summary>
        public double Phase => Position - Math.Floor(Position);
        /// <summary>True for exactly one frame per step.</summary>
        public bool IsBeat { get; private set; }
        /// <summary>Steps per beat: 0.5, 1 or 2.</summary>
        public double Speed { get; private set; } = 1;
        /// <summary>1 while a rhythm is running, fades to 0 without one. Multiply the brightness with it.</summary>
        public double Presence { get; private set; }

        /// <param name="getDrive">Turns the energy of the song into the strength of the effect, 1 is usual.</param>
        public void Update(double deltaSeconds, Func<double, double> getDrive)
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
                        double speed = ChooseSpeed(getDrive(now.Energy), FollowParts ? now.Part : SongPart.Normal);
                        // A part was already heard for seconds, so it takes over at once.
                        bool isJump = (Speed == 0.5 && speed == 2)
                            || (FollowParts && (now.Part != part || (Speed == 2 && bpmService.Bpm > MaxDoubledBpm)));
                        part = now.Part;
                        if (speed != Speed && (isJump || now.Beat - speedSince >= MinBeats))
                        {
                            Speed = speed;
                            speedSince = now.Beat;
                        }
                    }
                }

                double position = basePosition + (now.Beat - baseBeat + Math.Min(now.Phase, 0.9999)) * Speed;
                Position = isStarted ? Math.Max(Position, position) : position;
            }
            IsBeat = isStarted && Beat != previous;
            isStarted |= now.IsRunning;
            Presence = Math.Clamp(Presence + (now.IsRunning ? deltaSeconds : -deltaSeconds) / FadeSeconds, 0, 1);
        }

        private double ChooseSpeed(double drive, SongPart part)
        {
            if (part == SongPart.HalfTime)
                return 0.5;
            bool canDouble = bpmService.Bpm <= MaxDoubledBpm;
            if (part == SongPart.DoubleTime)
                return canDouble ? 2 : 1;
            if (canDouble && drive > (Speed == 2 ? FromDouble : ToDouble))
                return 2;
            return drive < (Speed == 0.5 ? FromHalf : ToHalf) ? 0.5 : 1;
        }

        /// <summary>Hit on the step that fades until the next one: 1 to nearly 0.</summary>
        public double Pulse(double speed = 4) => Math.Exp(-Phase * speed);
    }
}
