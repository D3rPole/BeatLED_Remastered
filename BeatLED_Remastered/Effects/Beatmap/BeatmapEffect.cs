using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Connectivity.FixtureMappings;
using BeatLED_Remastered.Effects.FFT;
using BeatLED_Remastered.Lighting;
using BeatLED_Remastered.Lighting.Fixtures;
using BeatLED_Remastered.Services;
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
                if (binding.StartIndex < segment.Start && binding.EndIndex < segment.Start)
                    continue;
                if (binding.StartIndex > segment.Stop && binding.EndIndex > segment.Stop)
                    continue;
                RenderFixture(buffer, binding);
            }
        }

        private void RenderFixture(byte[] buffer, BaseFixtureMapping mapping)
        {
            foreach (var fixture in beatmapService.Scene)
            {
                if (fixture.Type == mapping.beatmapEventType)
                {
                    switch (mapping)
                    {
                        case StaticFixtureMapping staticMapping:
                            RenderStaticMapping(buffer, staticMapping, fixture);
                            break;
                        
                    }
                }
            }
        }

        private void RenderStaticMapping(byte[] buffer, StaticFixtureMapping staticFixtureMapping, BaseFixture fixture)
        {
            for (int i = segment.Start; i < segment.Stop; i++)
            {
                if (i < staticFixtureMapping.StartIndex || i > staticFixtureMapping.EndIndex)
                    continue;
                float position = (i - staticFixtureMapping.StartIndex) / (float)staticFixtureMapping.Length;
                var color = fixture.GetColorAtPosition(position);
                SetBufferColor(buffer, i, color);
            }
        }
    }
}
