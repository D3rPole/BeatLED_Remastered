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

    public class BeatmapEffectInstance : BaseEffectInstance
    {
        private BeatmapService beatmapService;

        public BeatmapEffectInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device)
        {
            beatmapService = Program.Services.GetRequiredService<BeatmapService>();
        }

        ~BeatmapEffectInstance()
        {

        }

        BeatmapEffect? beatmapEffect
        {
            get
            {
                if (field == null)
                {
                    if (EffectConfig is BeatmapEffect effect)
                        field = effect;
                }
                return field;

            }
        }

        public override void Initialize()
        {

        }

        public override void Render(byte[] buffer)
        {
            if (segment is null)
                return;

            for(int i = segment.Start * 3; i < segment.Stop * 3; i++)
            {
                buffer[i] = 0;
            }
            if (beatmapEffect is null || beatmapService is null || beatmapService.Scene is null || beatmapService.Scene.Count() == 0)
                return;

            List<BaseFixtureMapping> bindings;
            if (!device.FixtureMappings.TryGetValue(beatmapService.currentEnvironment, out bindings))
            {
                if (!device.FixtureMappings.TryGetValue("DefaultEnvironment", out bindings))
                {
                    return;
                }
            }
            foreach (var binding in bindings)
            {
                // Linked mappings follow their device segment, including unsaved edits on the Devices page.
                binding.SyncWithSegment(device.Segments);
                FixtureMappingRenderer.Render(
                    buffer,
                    device.LEDCount,
                    segment.Start,
                    segment.Stop,
                    binding,
                    beatmapService.Scene,
                    beatmapService);
            }
        }
    }
}
