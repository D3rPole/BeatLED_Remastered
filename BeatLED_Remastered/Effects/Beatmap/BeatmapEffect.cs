using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Effects.FFT;
using BeatLED_Remastered.Lighting.Fixtures;
using BeatLED_Remastered.Services;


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

            List<FixtureBinding> bindings;
            if (!device.FixtureBindings.TryGetValue(beatmapService.currentEnvironment, out bindings))
            {
                if(!device.FixtureBindings.TryGetValue("DefaultEnvironment", out bindings))
                {
                    return;
                }
            }
            foreach(var binding in bindings)
            {
                if(binding.StartIndex < segment.Start && binding.EndIndex < segment.Start)
                    continue;
                if (binding.StartIndex > segment.Stop && binding.EndIndex > segment.Stop)
                    continue;
                RenderFixture(buffer, binding);
            }
        }

        private void RenderFixture(byte[] buffer, FixtureBinding binding)
        {
            beatmapService.Scene.ForEach(e =>
            {
                if (e.Type == binding.beatmapEventType)
                {
                    switch(e)
                    {
                        case StaticFixture staticFixture:
                            for(int i = 0; i < binding.Length; i++)
                            {
                                SetBufferColor(buffer, binding.StartIndex + i, staticFixture.GetColorAtPosition((i / (float)binding.Length)));
                            }
                            break;
                    }
                }
            });
        }
    }
}
