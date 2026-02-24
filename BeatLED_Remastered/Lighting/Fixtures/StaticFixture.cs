using BeatmapPlayer.Beatsaber;

namespace BeatLED_Remastered.Lighting.Fixtures
{
    public class StaticFixture : IFixture
    {
        public Lamp[] Lamps { get; set; }
        public BeatmapEventType Type { get; set; }
        public StaticFixture(int lampCount, BeatmapEventType type)
        {
            Type = type;
            Lamps = new Lamp[lampCount];
            for (int i = 0; i < lampCount; i++)
            {
                Lamps[i] = new Lamp(Type, i);
            }
        }

        public void ApplyEvent(BeatmapLightEvent beatmapEvent)
        {
            foreach (var lamp in Lamps)
            {
                lamp.ApplyEvent(beatmapEvent);
            }
        }

        public void Update()
        {
            foreach (var lamp in Lamps)
            {
                lamp.Update();
            }
        }
    }
}
