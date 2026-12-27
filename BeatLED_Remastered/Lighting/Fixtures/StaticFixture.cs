using BeatmapPlayer.Beatsaber;

namespace BeatLED_Remastered.Lighting.Fixtures
{
    public class StaticFixture : BaseFixture
    {
        public StaticFixture(int lampCount, BeatmapEventType type) : base(lampCount, type) {

        }

        public override void ApplyEvent(BeatmapLightEvent beatmapEvent)
        {
            // Some environments have a fixture without lamps, such as the rings of GreenDayEnvironment.
            if (beatmapEvent.Type != Type || Lamps.Length == 0)
                return;
            beatmapEvent.LightIds = beatmapEvent.LightIds?.Select(id => id%Lamps.Length).ToArray();
            foreach (var lamp in Lamps)
            {
                lamp.ApplyEvent(beatmapEvent);
            }
        }
    }
}
