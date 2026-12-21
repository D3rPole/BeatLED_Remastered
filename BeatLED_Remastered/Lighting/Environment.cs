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
                    _ when type?.StartsWith("rings", StringComparison.OrdinalIgnoreCase) == true => EnvironmentType.Rings,
                    _ => EnvironmentType.Lights, // default to regular lights if type is unrecognized
                };
            }
        }

        public BaseFixture ToFixture()
        {
            BaseFixture fixture = EnvironmentType switch
            {
                EnvironmentType.RotatingLightsLeft => new LaserFixture(lightCount, (BeatmapEventType)id, BeatmapEventType.LightRotationLeft),
                EnvironmentType.RotatingLightsRight => new LaserFixture(lightCount, (BeatmapEventType)id, BeatmapEventType.LightRotationRight),
                _ => new StaticFixture(lightCount, (BeatmapEventType)id)
            };
            fixture.Name = name ?? string.Empty;
            fixture.FixtureKind = EnvironmentType;
            return fixture;
        }
    }
}
