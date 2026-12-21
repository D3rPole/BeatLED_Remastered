using BeatLED_Remastered.Lighting.Fixtures;
using BeatLED_Remastered.Components.Elements.BeatmapPage;
using BeatmapPlayer.Beatsaber;

namespace BeatLED_Remastered.Connectivity.FixtureMappings;

public class LaserFixtureMapping : BaseFixtureMapping
{
    public bool ClipEdges { get; set; } = true;
    public float Blur { get; set; } = 5.0f;

    public override string Name => "Laser mapping";
    public override Type PositionComponent => typeof(LaserFixtureMapperPosition);

    public static List<Type> CompatibleFixtures = new List<Type>
    {
        typeof(LaserFixture)
    };

    public LaserFixtureMapping()
    {
    }

    public LaserFixtureMapping(BeatmapEventType beatmapEventType)
    {
        this.beatmapEventType = beatmapEventType;
    }
}
