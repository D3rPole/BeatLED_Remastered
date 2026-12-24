using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Connectivity.FixtureMappings;
using BeatLED_Remastered.Effects.FFT;
using BeatLED_Remastered.Lighting;
using BeatLED_Remastered.Lighting.Fixtures;
using BeatLED_Remastered.Services;
using System.ComponentModel.DataAnnotations;
using System.Drawing;


namespace BeatLED_Remastered.Effects.Beatmap
{
    public class BeatmapEffect : BaseEffect
    {
        public override string Name => "Beatmap";

        public override string Description => "Beatmap";

        public override string Type => "Beatmap";

        public override Type ConfigComponent => typeof(BeatmapConfig);

        public override Type EffectInstance => typeof(BeatmapEffectInstance);
        public override bool Selectable => true;

        public override void Initialize()
        {

        }

        public override IEffectConfig Clone()
        {
            BeatmapEffect clone = (BeatmapEffect)base.Clone();
            return clone;
        }
    }

    /// <summary>
    /// Fixture mappings address real LEDs of the device and add up where they overlap, independent of the
    /// segment. So the frame is composed up front and the LEDs are looked up by their real index.
    /// </summary>
    public class BeatmapEffectInstance : BaseEffectInstance<BeatmapEffect>
    {
        private readonly BeatmapService beatmapService;
        private byte[] frame = [];

        public BeatmapEffectInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device)
        {
            beatmapService = Program.Services.GetRequiredService<BeatmapService>();
        }

        protected override void BeginFrame(double deltaSeconds)
        {
            if (frame.Length != device.LEDCount * 3)
                frame = new byte[device.LEDCount * 3];
            else
                Array.Clear(frame);

            if (beatmapService.Scene is null || beatmapService.Scene.Count() == 0)
                return;

            if (!device.FixtureMappings.TryGetValue(beatmapService.currentEnvironment, out var bindings) &&
                !device.FixtureMappings.TryGetValue("DefaultEnvironment", out bindings))
                return;

            foreach (var binding in bindings)
            {
                // Linked mappings follow their device segment, including unsaved edits on the Devices page.
                binding.SyncWithSegment(device.Segments);
                FixtureMappingRenderer.Render(
                    frame,
                    device.LEDCount,
                    segment.Start,
                    segment.Stop,
                    binding,
                    beatmapService.Scene,
                    beatmapService);
            }
        }

        protected override RGB? GetColor(double position, int ledIndex)
        {
            int index = ledIndex * 3;
            return index + 2 < frame.Length ? new RGB(frame[index], frame[index + 1], frame[index + 2]) : null;
        }
    }
}
