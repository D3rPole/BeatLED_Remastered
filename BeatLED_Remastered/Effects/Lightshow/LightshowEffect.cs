using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Connectivity.FixtureMappings;
using BeatLED_Remastered.Effects.Beatmap;
using BeatLED_Remastered.Lighting;
using BeatLED_Remastered.Lighting.Fixtures;
using BeatLED_Remastered.Services;
using BeatmapPlayer.Beatsaber;
using BeatmapColor = BeatmapPlayer.Beatsaber.Color;
using BeatmapGradient = BeatmapPlayer.Beatsaber.Gradient;

namespace BeatLED_Remastered.Effects.Lightshow
{
    /// <summary>
    /// A lightshow like that of a beatmap, for any music. <see cref="LightshowDirector"/> writes it while the music
    /// plays, and it is shown on the fixture mappings made for beatmaps.
    /// </summary>
    public class LightshowEffect : SpectrumEffect
    {
        public override string Name => "Lightshow";
        public override string Description => "Writes a beatmap-like lightshow for any music and shows it on the fixture mappings";
        public override string Type => "Audio reactive";
        public override bool UsesFFT => true;
        public override bool UsesBeatDetection => true;
        public override bool UsesLookAhead => true;

        /// <summary>Environment whose fixtures and mappings are used.</summary>
        [EffectParameter]
        public string Environment { get { return field; } set { field = SetProperty(nameof(Environment), value); } }

        /// <summary>Let the trained <see cref="LightshowModel"/> decide what is lit instead of the rules.</summary>
        [EffectParameter]
        public bool UseModel { get { return field; } set { field = SetProperty(nameof(UseModel), value); } }

        public override Type ConfigComponent => typeof(LightshowConfig);
        public override Type EffectInstance => typeof(LightshowInstance);

        protected override ColorSpectrumLine[] DefaultColors =>
        [
            new(0, new(255, 20, 20)),
            new(0.3f, new(255, 0, 140)),
            new(0.6f, new(90, 40, 255)),
            new(0.8f, new(0, 110, 255)),
            new(1, new(0, 230, 200))
        ];

        public override void Initialize()
        {
            base.Initialize();
            Environment = DefaultEnvironment;
            UseModel = false;
        }

        public override IEffectConfig Clone()
        {
            var clone = (LightshowEffect)base.Clone();
            clone.Environment = Environment;
            clone.UseModel = UseModel;
            return clone;
        }

        internal const string DefaultEnvironment = "DefaultEnvironment";
    }

    public class LightshowInstance : SpectrumEffectInstance<LightshowEffect>
    {
        /// <summary>Mappers dim by about a quarter before a drop.</summary>
        private const double Dimming = 0.25;
        /// <summary>Brightness at which a lamp stays on, see <see cref="Lamp"/>.</summary>
        private const float HeldBrightness = Lamp.DefaultBrightness;

        private readonly LightshowService shows = Program.Services.GetRequiredService<LightshowService>();
        private LiveShow show;
        private readonly List<LightCue> cues = [];
        private long nextCue;
        private int drops;

        private string? environment;
        private List<BaseFixture> fixtures = [];
        private byte[] frame = [];
        private int[] visibleGroups = [];
        private List<BaseFixtureMapping> ownMappings = [];
        private (int Start, int Stop) ownRange;

        private double dim, dimPerSecond;
        private double scale;
        private double idleTime;

        protected override double Energy => show.Energy;
        // Counted when the drop is lit, which the EnergyService would notice too late.
        protected override int DropCount => drops;

        public LightshowInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device)
        {
            show = shows.Rules;
            nextCue = show.CueCount;
        }

        public override void Dispose() => shows.RemoveSegment(this);

        protected override void UpdateSources(double deltaSeconds)
        {
            if (environment != Effect.Environment)
            {
                environment = Effect.Environment;
                fixtures = EnvironmentItem.LoadFixtures(environment);
            }

            var wanted = Effect.UseModel && shows.Learned is { } learned ? learned : shows.Rules;
            if (show != wanted)
            {
                show = wanted;
                nextCue = show.CueCount;
                dim = dimPerSecond = 0;
            }

            cues.Clear();
            show.Read(ref nextCue, cues);
            foreach (var cue in cues)
                Apply(cue);
        }

        protected override void Animate(double deltaSeconds)
        {
            dim = Math.Min(dim + dimPerSecond * deltaSeconds, Dimming);
            // Calm parts already have fewer lights, so their brightness follows the energy only half as much as usual.
            scale = Effect.Brightness * Math.Sqrt(Light) * (1 - dim) * (1 - Idle);
            idleTime = System.Environment.TickCount64 / 1000.0; // the same for all segments

            if (frame.Length != device.LEDCount * 3)
                frame = new byte[device.LEDCount * 3];
            else
                Array.Clear(frame);

            foreach (var fixture in fixtures)
                fixture.Render();
            var mappings = GetMappings();
            foreach (var mapping in mappings)
            {
                mapping.SyncWithSegment(device.Segments);
                FixtureMappingRenderer.Render(frame, device.LEDCount, segment.Start, segment.Stop, mapping, fixtures, show);
            }
            UpdateVisibleGroups(mappings);
        }

        protected override RGB? GetColor(double position, int ledIndex)
        {
            int index = ledIndex * 3;
            if (index + 2 >= frame.Length)
                return null;
            var color = new RGB(frame[index], frame[index + 1], frame[index + 2]) * scale;
            if (Idle <= 0)
                return color;

            // Default state without music: the colors drift slowly along the segment.
            double wave = 0.5 + 0.5 * Math.Sin(2 * Math.PI * (0.6 * position - idleTime / 17));
            double swell = 0.5 + 0.2 * Math.Sin(2 * Math.PI * (position + idleTime / 11));
            return color + GetSpectrumColor(wave, swell * Idle);
        }

        #region Mappings

        /// <summary>The mappings of the environment, otherwise those of another one, otherwise simple ones.</summary>
        private List<BaseFixtureMapping> GetMappings()
        {
            var all = device.FixtureMappings;
            if (all.TryGetValue(Effect.Environment, out var mappings) && mappings.Count > 0)
                return [.. mappings];
            if (all.TryGetValue(LightshowEffect.DefaultEnvironment, out mappings) && mappings.Count > 0)
                return [.. mappings];
            if (all.Values.FirstOrDefault(list => list.Count > 0) is { } other)
                return [.. other];

            if (ownMappings.Count == 0 || ownRange != (segment.Start, segment.Stop))
            {
                ownRange = (segment.Start, segment.Stop);
                ownMappings = CreateMappings(segment);
            }
            return ownMappings;
        }

        /// <summary>For devices without mappings: the five groups next to each other.</summary>
        private static List<BaseFixtureMapping> CreateMappings(Segment segment)
        {
            BaseFixtureMapping[] mappings =
            [
                new StaticFixtureMapping((BeatmapEventType)LightshowDirector.LeftLaser),
                new StaticFixtureMapping((BeatmapEventType)LightshowDirector.BackLights),
                new StaticFixtureMapping((BeatmapEventType)LightshowDirector.CenterLights),
                new StaticFixtureMapping((BeatmapEventType)LightshowDirector.Rings),
                new StaticFixtureMapping((BeatmapEventType)LightshowDirector.RightLaser),
            ];
            for (int i = 0; i < mappings.Length; i++)
            {
                mappings[i].StartIndex = segment.Start + segment.Length * i / mappings.Length;
                mappings[i].EndIndex = segment.Start + segment.Length * (i + 1) / mappings.Length;
            }
            return [.. mappings];
        }

        private void UpdateVisibleGroups(List<BaseFixtureMapping> mappings)
        {
            int[] groups = [.. mappings
                .Where(mapping => mapping.StartIndex < segment.Stop && mapping.EndIndex > segment.Start && mapping.Length > 0)
                .Where(mapping => fixtures.Any(fixture => fixture.Type == mapping.beatmapEventType))
                .Select(mapping => GetGroup(mapping.beatmapEventType)).Distinct().Order()];
            if (groups.SequenceEqual(visibleGroups))
                return;
            visibleGroups = groups;
            shows.SetVisibleGroups(this, groups);
        }

        /// <summary>Some environments have more than the five usual groups. These follow the laser on their side.</summary>
        private static int GetGroup(BeatmapEventType type) => type switch
        {
            BeatmapEventType.Light6 or BeatmapEventType.LightBpmChange => LightshowDirector.LeftLaser,
            BeatmapEventType.Light7 or BeatmapEventType.Light11 => LightshowDirector.RightLaser,
            _ => (int)type
        };

        #endregion

        #region Cues

        private void Apply(LightCue cue)
        {
            switch (cue.Kind)
            {
                case CueKind.Spin:
                    break; // counted by the service
                case CueKind.LaserSpeed:
                    foreach (var laser in fixtures.OfType<LaserFixture>())
                        laser.LaserSpeed = (float)cue.Value;
                    break;
                case CueKind.Dim:
                    dimPerSecond = Dimming / Math.Max(cue.Value, 0.05);
                    break;
                case CueKind.Drop:
                    dim = dimPerSecond = 0;
                    drops++;
                    break;
                default:
                    foreach (var fixture in fixtures.Where(fixture => GetGroup(fixture.Type) == cue.Group))
                        ApplyLight(fixture, cue);
                    break;
            }
        }

        private void ApplyLight(BaseFixture fixture, LightCue cue)
        {
            int count = fixture.Lamps.Length;
            if (cue.Spread == 0 || count == 1)
            {
                fixture.ApplyEvent(CreateEvent(fixture.Type, cue, cue.Color));
                return;
            }
            for (int i = 0; i < count; i++)
            {
                // Turns around at the ends of the colors, so there is no hard edge.
                double at = Math.Abs(cue.Color + cue.Spread * i / (count - 1));
                var lightEvent = CreateEvent(fixture.Type, cue, at > 1 ? 2 - at : at);
                lightEvent.LightIds = [i + 1]; // light ids count from 1
                fixture.ApplyEvent(lightEvent);
            }
        }

        private BeatmapLightEvent CreateEvent(BeatmapEventType type, LightCue cue, double at)
        {
            var rgb = Effect.Spectrum.GetColorAtPosition((float)Math.Clamp(at, 0, 1));
            var color = new BeatmapColor(rgb.R / 255f, rgb.G / 255f, rgb.B / 255f);
            var lightEvent = new BeatmapLightEvent { Type = type, Color = color };
            switch (cue.Kind)
            {
                case CueKind.Hold:
                    lightEvent.Action = BeatmapEventAction.ON;
                    break;
                case CueKind.Flash:
                    lightEvent.Action = BeatmapEventAction.FLASH;
                    break;
                default:
                    // The fade of a beatmap event always takes half a second, a gradient as long as needed.
                    lightEvent.Action = BeatmapEventAction.FADE;
                    lightEvent.Gradient = new BeatmapGradient
                    {
                        Duration = (long)(cue.Value * 1000),
                        StartColor = cue.Kind == CueKind.Release ? color * HeldBrightness : color,
                        EndColor = new BeatmapColor(0, 0, 0)
                    };
                    break;
            }
            return lightEvent;
        }

        #endregion
    }
}
