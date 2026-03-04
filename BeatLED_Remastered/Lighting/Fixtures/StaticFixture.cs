using BeatmapPlayer.Beatsaber;

namespace BeatLED_Remastered.Lighting.Fixtures
{
    public class StaticFixture : BaseFixture
    {
        public StaticFixture(int lampCount, BeatmapEventType type) : base(lampCount, type) {

        }

        public override void ApplyEvent(BeatmapLightEvent beatmapEvent)
        {
            foreach (var lamp in Lamps)
            {
                lamp.ApplyEvent(beatmapEvent);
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
}
