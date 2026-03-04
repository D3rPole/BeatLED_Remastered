using BeatLED_Remastered.Lighting.Fixtures;
using BeatmapPlayer.Beatsaber;

namespace BeatLED_Remastered.Connectivity.FixtureMappings;

public class StaticFixtureMapping : BaseFixtureMapping
{
    public static List<Type> CompatibleFixtures = new List<Type>
    {
        typeof(LaserFixture),
        typeof(StaticFixture)
    };

    public override string Name => "Static mapping";

    public StaticFixtureMapping() { }
    public StaticFixtureMapping(BeatmapEventType beatmapEventType)
    {
        this.beatmapEventType = beatmapEventType;
    }
}
