using BeatLED_Remastered.Lighting;
using BeatLED_Remastered.Lighting.Fixtures;
using BeatLED_Remastered.Components.Elements.BeatmapPage;
using BeatmapPlayer.Beatsaber;

namespace BeatLED_Remastered.Connectivity.FixtureMappings;

/// <summary>Stretches the fixture's lamps over the mapping range.</summary>
public class StaticFixtureMapping : BaseFixtureMapping
{
    public static List<Type> CompatibleFixtures = new List<Type>
    {
        typeof(LaserFixture),
        typeof(StaticFixture)
    };

    public override string Name => "Static mapping";
    public override Type PositionComponent => typeof(StaticFixtureMapperPosition);

    public StaticFixtureMapping() { }
    public StaticFixtureMapping(BeatmapEventType beatmapEventType)
    {
        this.beatmapEventType = beatmapEventType;
    }

    public override RGB? GetColor(BaseFixture fixture, double position)
        => fixture.GetColorAtPosition((float)position);
}
