using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Lighting;
using BeatLED_Remastered.Services;

namespace BeatLED_Remastered.Effects.BeatBlink
{
    /// <summary>Blinks the whole segment on every beat of <see cref="BpmService"/>. Dark while no tempo is found.</summary>
    public class BeatBlinkEffect : BaseEffect
    {
        public override string Name => "BeatBlink";
        public override string Description => "Blinks on every beat of the detected tempo";
        public override string Type => "Audio reactive";
        public override bool UsesBeatDetection => true;

        [EffectParameter]
        public RGB Color { get { return field; } set { field = SetProperty(nameof(Color), value); } }
        /// <summary>Seconds until a blink has faded out.</summary>
        [EffectParameter]
        public double Duration { get { return field; } set { field = SetProperty(nameof(Duration), value); } }

        public override Type ConfigComponent => typeof(BeatBlinkConfig);
        public override Type EffectInstance => typeof(BeatBlinkInstance);

        public override void Initialize()
        {
            Color = new RGB(255, 255, 255);
            Duration = 0.2;
        }
    }

    public class BeatBlinkInstance : BaseEffectInstance<BeatBlinkEffect>
    {
        private readonly BpmService bpmService;
        private int pendingBeats; // counted on the beat thread, consumed by the render loop
        private double level;
        private RGB frameColor = new();

        public BeatBlinkInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device)
        {
            bpmService = Program.Services.GetRequiredService<BpmService>();
            bpmService.Beat += OnBeat;
        }

        private void OnBeat(object? sender, BeatEventArgs e) => Interlocked.Increment(ref pendingBeats);

        protected override void BeginFrame(double deltaSeconds)
        {
            level = Interlocked.Exchange(ref pendingBeats, 0) > 0
                ? 1
                : Math.Max(0, level - deltaSeconds / Math.Max(Effect.Duration, 0.01));
            frameColor = Effect.Color * level;
        }

        protected override RGB? GetColor(double position, int ledIndex) => frameColor;

        public override void Dispose()
        {
            bpmService.Beat -= OnBeat;
        }
    }
}
