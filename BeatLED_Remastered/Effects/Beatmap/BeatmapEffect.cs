using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Effects.FFT;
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

        public BeatmapEffectInstance(Segment segment, IEffectConfig effectConfig) : base(segment, effectConfig)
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
            int i = 0;
            foreach(var fixture in beatmapService.Scene)
            {
                foreach(var lamp in fixture.Lamps)
                {
                    buffer[segment.Start * 3 + i * 3] = lamp.Color.R;
                    buffer[segment.Start * 3 + i * 3 + 1] = lamp.Color.G;
                    buffer[segment.Start * 3 + i * 3 + 2] = lamp.Color.B;
                    i++;
                    if (i >= segment.Length)
                        return;
                }
            }
        }
    }
}
