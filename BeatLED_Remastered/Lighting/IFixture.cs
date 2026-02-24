using BeatmapPlayer.Beatsaber;

namespace BeatLED_Remastered.Lighting
{
    public interface IFixture
    {
        public Lamp[] Lamps { get; set; }
        public BeatmapEventType Type { get; set; }
        public void Update();
        public void ApplyEvent(BeatmapLightEvent beatmapEvent);
    }
}
