using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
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
        public override bool Selectable => false;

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

        public override byte[] Render()
        {
            return null;
        }
    }
}
