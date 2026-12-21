using BeatLED_Remastered.Components.Elements.BeatmapPage;
using BeatLED_Remastered.Lighting;
using BeatLED_Remastered.Lighting.Fixtures;
using BeatmapPlayer.Beatsaber;
using BeatLED_Remastered.Services;

namespace BeatLED_Remastered.Connectivity.FixtureMappings;

public enum RingKickDirection
{
    /// <summary>Use the direction from the event if the map sets one, otherwise a random one (like Beat Saber).</summary>
    Random,
    Forward,
    Backward
}

/// <summary>
/// Like a static mapping, but the fixture's colors glide along the LED range and wrap around its start.
/// Bound to a laser fixture it moves with the laser speed. Bound to any other fixture, every ring
/// rotation event kicks it to <see cref="KickSpeed"/>, after which it slowly coasts to a stop.
/// </summary>
public class RingFixtureMapping : BaseFixtureMapping
{
    public static List<Type> CompatibleFixtures = new List<Type>
    {
        typeof(LaserFixture),
        typeof(StaticFixture)
    };

    public override string Name => "Ring mapping";
    public override Type PositionComponent => typeof(RingFixtureMapperPosition);

    /// <summary>Speed right after a ring rotation event, in LEDs per second.</summary>
    public float KickSpeed { get; set; } = 120f;

    /// <summary>Seconds until the speed after a kick has halved.</summary>
    public float SlowdownHalfLife { get; set; } = 0.6f;

    public RingKickDirection KickDirection { get; set; } = RingKickDirection.Random;

    /// <summary>LEDs per second per unit of laser speed, used when bound to a laser fixture.</summary>
    public float LaserSpeedFactor { get; set; } = 8f;

    // Runtime motion state, shared by every segment/device rendering this mapping. Not saved
    // (Newtonsoft only serializes public members). Integrated over wall-clock time, so advancing
    // it from several render loops in the same frame moves it only once.
    private readonly object motionLock = new();
    private double offset; // LEDs
    private double velocity; // LEDs per second
    private int lastRingRotationCount = -1;

    public RingFixtureMapping() { }
    public RingFixtureMapping(BeatmapEventType beatmapEventType)
    {
        this.beatmapEventType = beatmapEventType;
    }

    /// <summary>Moves the pattern forward to now: kicks on new ring rotation events, then coasts.</summary>
    public override void PrepareFrame(BaseFixture fixture, BeatmapService beatmapService)
    {
        lock (motionLock)
        {
            double dt = ConsumeElapsedSeconds();

            if (fixture is LaserFixture laser)
            {
                // Follows the laser speed directly, no inertia.
                velocity = laser.LaserSpeed * LaserSpeedFactor;
                offset += velocity * dt;
            }
            else
            {
                // Coast with exponential slowdown: v(t) = v0 * 2^(-t / halfLife), integrated exactly.
                double halfLife = Math.Max(SlowdownHalfLife, 0.01);
                double decay = Math.Pow(0.5, dt / halfLife);
                offset += velocity * (1 - decay) * halfLife / Math.Log(2);
                velocity *= decay;

                // Kick once per new ring rotation event; the first call only takes over the current count.
                int ringRotationCount = beatmapService.RingRotationCount;
                if (lastRingRotationCount < 0 || ringRotationCount < lastRingRotationCount)
                    lastRingRotationCount = ringRotationCount;
                if (ringRotationCount > lastRingRotationCount)
                {
                    lastRingRotationCount = ringRotationCount;
                    velocity = KickSpeed * KickSign(beatmapService.LastRingDirection);
                }
            }

            int length = Math.Max(Length, 1);
            offset %= length;
            if (offset < 0)
                offset += length;
        }
    }

    /// <summary>The lamps stretched over the range like a static mapping, shifted by the offset and wrapped.</summary>
    public override RGB? GetColor(BaseFixture fixture, double position)
        => fixture.GetColorAtLoopPosition(position - offset / Math.Max(Length, 1));

    private int KickSign(int? ringDirection) => KickDirection switch
    {
        RingKickDirection.Forward => 1,
        RingKickDirection.Backward => -1,
        _ => ringDirection switch
        {
            0 => 1,
            1 => -1,
            _ => Random.Shared.Next(2) == 0 ? 1 : -1
        }
    };
}
