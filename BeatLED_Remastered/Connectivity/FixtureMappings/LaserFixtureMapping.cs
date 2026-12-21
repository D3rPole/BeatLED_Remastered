using BeatLED_Remastered.Lighting;
using BeatLED_Remastered.Lighting.Fixtures;
using BeatLED_Remastered.Components.Elements.BeatmapPage;
using BeatLED_Remastered.Services;
using BeatmapPlayer.Beatsaber;

namespace BeatLED_Remastered.Connectivity.FixtureMappings;

/// <summary>
/// Each lamp of a rotating laser fixture is a blurred dot that swings back and forth over the mapping
/// range (a rotating laser seen from the side), with the laser speed driving the rotation.
/// </summary>
public class LaserFixtureMapping : BaseFixtureMapping
{
    public bool ClipEdges { get; set; } = true;

    /// <summary>Radius of each laser dot, in LEDs.</summary>
    public float Blur { get; set; } = 5.0f;

    public override string Name => "Laser mapping";
    public override Type PositionComponent => typeof(LaserFixtureMapperPosition);

    public static List<Type> CompatibleFixtures = new List<Type>
    {
        typeof(LaserFixture)
    };

    /// <summary>Rotation in radians per second per unit of laser speed (0.001 per frame at 60 fps before).</summary>
    private const double RotationPerSpeed = 0.06;

    // Runtime state, not saved.
    private double rotation;
    private double[] lampPositions = [];

    public LaserFixtureMapping()
    {
    }

    public LaserFixtureMapping(BeatmapEventType beatmapEventType)
    {
        this.beatmapEventType = beatmapEventType;
    }

    public override void PrepareFrame(BaseFixture fixture, BeatmapService beatmapService)
    {
        if (fixture is not LaserFixture laser)
            return;
        rotation += ConsumeElapsedSeconds() * RotationPerSpeed * laser.LaserSpeed;

        int count = laser.Lamps.Length;
        double angleStep = Math.PI * 2 / Math.Max(count, 1);
        var positions = new double[count];
        for (int j = 0; j < count; j++)
            positions[j] = 0.5 + 0.5 * Math.Sin(j * angleStep + rotation);
        lampPositions = positions; // swapped whole, so other render threads never see a half-filled array
    }

    public override RGB? GetColor(BaseFixture fixture, double position)
    {
        var positions = lampPositions;
        if (fixture is not LaserFixture || positions.Length != fixture.Lamps.Length || Blur <= 0)
            return null;

        double ledsPerUnit = Math.Max(Length - 1, 1);
        RGB? result = null;
        for (int j = 0; j < positions.Length; j++)
        {
            double distance = Math.Abs(position - positions[j]) * ledsPerUnit;
            if (distance >= Blur)
                continue;
            RGB color = fixture.Lamps[j].Color * (1 - distance / Blur);
            result = result is null ? color : result + color;
        }
        return result;
    }
}
