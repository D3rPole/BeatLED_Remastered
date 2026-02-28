using BeatmapPlayer.Beatsaber;

namespace BeatLED_Remastered.Lighting
{
    public interface IFixture
    {
        public Lamp[] Lamps { get; set; }
        public BeatmapEventType Type { get; set; }
        public void Render();
        public void ApplyEvent(BeatmapLightEvent beatmapEvent);
    }
}
