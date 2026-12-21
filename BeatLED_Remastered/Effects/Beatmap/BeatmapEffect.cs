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

        private double laserRotationPosition;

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
                        case LaserFixtureMapping laserFixtureMapping:
                            RenderLaserMapping(buffer, laserFixtureMapping, fixture);
                            break;
                        
                    }
                }
            }
        }

        private void RenderLaserMapping(byte[] buffer, LaserFixtureMapping laserFixtureMapping, BaseFixture fixture)
        {
            if (fixture is not LaserFixture laserFixture)
                return;
            double angleStep = Math.PI * 2 / laserFixture.Lamps.Count();
            double middlePos = (segment.Start + segment.Stop) / 2;
            laserRotationPosition += 0.001 * laserFixture.LaserSpeed;
            for (int i = segment.Start; i < segment.Stop; i++)
            {
                if (i < laserFixtureMapping.StartIndex || i >= laserFixtureMapping.EndIndex)
                    continue;
                for(int j = 0; j < laserFixture.Lamps.Count(); j++)
                {
                    double pos = middlePos + (Math.Sin(j * angleStep + laserRotationPosition) * segment.Length / 2);
                    double mappingPosition = (i - laserFixtureMapping.StartIndex) / (double)Math.Max(laserFixtureMapping.Length - 1, 1);
                    double sourcePosition = TransformMappingPosition(laserFixtureMapping, mappingPosition);
                    double sourceIndex = laserFixtureMapping.StartIndex + sourcePosition * Math.Max(laserFixtureMapping.Length - 1, 0);
                    double distance = Math.Abs(sourceIndex - pos);
                    if(distance < laserFixtureMapping.Blur)
                    {
                        RGB color = laserFixture.Lamps[j].Color;
                        color = color * (1 - (distance / laserFixtureMapping.Blur));
                        AddBufferColor(buffer, i, color);
                    }
                }
            }
        }

        private void RenderStaticMapping(byte[] buffer, StaticFixtureMapping staticFixtureMapping, BaseFixture fixture)
        {
            for (int i = segment.Start; i < segment.Stop; i++)
            {
                if (i < staticFixtureMapping.StartIndex || i >= staticFixtureMapping.EndIndex)
                    continue;
                float position = (i - staticFixtureMapping.StartIndex) / (float)staticFixtureMapping.Length;
                position = (float)TransformMappingPosition(staticFixtureMapping, position);
                var color = fixture.GetColorAtPosition(position);
                AddBufferColor(buffer, i, color);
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
