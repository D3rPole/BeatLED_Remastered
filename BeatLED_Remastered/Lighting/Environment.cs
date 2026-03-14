using BeatLED_Remastered.Lighting.Fixtures;
using BeatmapPlayer.Beatsaber;
using Microsoft.AspNetCore.Routing.Matching;

namespace BeatLED_Remastered.Lighting
{
    public enum EnvironmentType
    {
        Lights,
        RotatingLightsLeft,
        RotatingLightsRight,
        Rings
    }
    public class EnvironmentItem
    {
        public string name { get; set; }
        public string type { get; set; }
        public int id { get; set; }
        public int lightCount { get; set; }
        public EnvironmentType EnvironmentType
        {
            get
            {
                return type switch
                {
                    "lights" => EnvironmentType.Lights,
                    "lights_rotating_l" => EnvironmentType.RotatingLightsLeft,
                    "lights_rotating_r" => EnvironmentType.RotatingLightsRight,
                    "rings" => EnvironmentType.Rings,
                    _ => EnvironmentType.Lights, // default to regular lights if type is unrecognized
                };
            }
        }

        public BaseFixture ToFixture()
        {
            switch (EnvironmentType)
            {
                case EnvironmentType.Lights:
                    return new StaticFixture(lightCount, (BeatmapEventType)id);
                case EnvironmentType.RotatingLightsLeft:
                    return new LaserFixture(lightCount, (BeatmapEventType)id, BeatmapEventType.LightRotationLeft);
                case EnvironmentType.RotatingLightsRight:
                    return new LaserFixture(lightCount, (BeatmapEventType)id, BeatmapEventType.LightRotationRight);
                default:
                    return new StaticFixture(lightCount, (BeatmapEventType)id); // fallback to regular lights if type is unrecognized
            }
        }
    }
}
