using BeatmapPlayer.Beatsaber;

namespace BeatLED_Remastered.Lighting.Fixtures;

public class LaserFixture : BaseFixture
{
    public float LaserSpeed { get; set; }
    private BeatmapEventType speedEvent { get; set; }
    public LaserFixture(int lampCount, BeatmapEventType type, BeatmapEventType speedEvent) : base(lampCount, type)
    {
        this.speedEvent = speedEvent;
    }
    public override void ApplyEvent(BeatmapLightEvent beatmapEvent)
    {
        if (Type == beatmapEvent.Type)
        {
            foreach (var lamp in Lamps)
            {
                lamp.ApplyEvent(beatmapEvent);
            }
            return;
        }
        if (speedEvent == beatmapEvent.Type)
        {
            if (beatmapEvent.LaserSpeed.HasValue)
            {
                LaserSpeed = beatmapEvent.LaserSpeed.Value;
            }
            return;
        }
    }

    public override void Render()
    {
        foreach (var lamp in Lamps)
        {
            lamp.Update();
        }
    }
}
