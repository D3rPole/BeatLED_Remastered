using BeatLED_Remastered.Services;

namespace BeatLED_Remastered.Effects.Beat
{
    /// <summary>
    /// The beat as seen by one effect instance. Call <see cref="Update"/> once per frame. All instances read the
    /// same <see cref="BpmService"/>, so everything derived from <see cref="Position"/> is in sync on all strips.
    /// </summary>
    public sealed class BeatClock
    {
        private const double FadeSeconds = 0.6;
        private readonly BpmService bpmService = Program.Services.GetRequiredService<BpmService>();
        private bool isStarted;

        /// <summary>Beats so far including the fraction to the next one. Never runs backwards, rests without a rhythm.</summary>
        public double Position { get; private set; }
        /// <summary>Number of the current beat.</summary>
        public int Beat => (int)Math.Floor(Position);
        /// <summary>Way from the current beat (0) to the next one (1).</summary>
        public double Phase => Position - Math.Floor(Position);
        /// <summary>True for exactly one frame per beat.</summary>
        public bool IsBeat { get; private set; }
        /// <summary>1 while a rhythm is running, fades to 0 without one. Multiply the brightness with it.</summary>
        public double Presence { get; private set; }

        public void Update(double deltaSeconds)
        {
            var now = bpmService.Position;
            int previous = Beat;
            if (now.IsRunning)
            {
                double position = now.Beat + Math.Min(now.Phase, 0.9999);
                Position = isStarted ? Math.Max(Position, position) : position;
            }
            IsBeat = isStarted && Beat != previous;
            isStarted |= now.IsRunning;
            Presence = Math.Clamp(Presence + (now.IsRunning ? deltaSeconds : -deltaSeconds) / FadeSeconds, 0, 1);
        }

        /// <summary>Hit on the beat that fades until the next one: 1 to nearly 0.</summary>
        public double Pulse(double speed = 4) => Math.Exp(-Phase * speed);
    }
}
