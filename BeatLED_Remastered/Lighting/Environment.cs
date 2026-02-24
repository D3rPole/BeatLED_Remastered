using BeatLED_Remastered.Lighting.Fixtures;
using BeatmapPlayer.Beatsaber;

namespace BeatLED_Remastered.Lighting
{
    public class Environment
    {
        public List<EnvironmentItem> Items { get; set; }
    }
    public class EnvironmentItem
    {
        public string name { get; set; }
        public string type { get; set; }
        public int id { get; set; }
        public int lightCount { get; set; }

        public IFixture ToFixture()
        {
            return new StaticFixture(lightCount,(BeatmapEventType)id);
        }
    }
}
