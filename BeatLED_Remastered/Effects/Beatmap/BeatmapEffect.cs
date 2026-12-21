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
                if (binding.StartIndex < segment.Start && binding.EndIndex < segment.Start)
                    continue;
                if (binding.StartIndex > segment.Stop && binding.EndIndex > segment.Stop)
                    continue;
                RenderFixture(buffer, binding);
            }
        }

        /// <summary>
        /// Generic renderer for every mapping type: walks the LEDs of the mapping range inside this segment,
        /// turns each into a position from 0 to 1 along the mapping, applies mirror and reverse, and asks
        /// the mapping for the color there. Mappings only describe their look along a plain strip.
        /// </summary>
        private void RenderFixture(byte[] buffer, BaseFixtureMapping mapping)
        {
            int length = mapping.Length;
            if (length <= 0)
                return;
            int start = Math.Max(segment.Start, mapping.StartIndex);
            int end = Math.Min(segment.Stop, mapping.EndIndex);

            foreach (var fixture in beatmapService.Scene)
            {
                if (fixture.Type != mapping.beatmapEventType || fixture.Lamps.Length == 0)
                    continue;

                mapping.PrepareFrame(fixture, beatmapService);
                for (int i = start; i < end; i++)
                {
                    // LED centers, so the range is symmetric: reverse/mirror map LED n exactly onto LED Length-1-n.
                    double position = (i - mapping.StartIndex + 0.5) / length;
                    var color = mapping.GetColor(fixture, TransformMappingPosition(mapping, position));
                    if (color is not null)
                        AddBufferColor(buffer, i, color);
                }
            }
        }

        private static double TransformMappingPosition(BaseFixtureMapping mapping, double position)
        {
            // Mirror first, then reverse: matches WLED, where a reversed mirrored segment
            // starts in the middle. Reversing first would cancel out against the mirror.
            if (mapping.Mirror)
                position = 1 - Math.Abs(2 * position - 1);
            if (mapping.Reverse)
                position = 1 - position;
            return position;
        }
    }
}
