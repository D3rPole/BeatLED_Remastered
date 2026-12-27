using BeatLED_Remastered.Lighting.Fixtures;
using BeatmapPlayer.Beatsaber;
using Microsoft.AspNetCore.Routing.Matching;
using Newtonsoft.Json;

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

        /// <summary>The fixtures of an environment, or of the default one if it is unknown.</summary>
        public static List<BaseFixture> LoadFixtures(string environment)
        {
            string path = Path.Combine("Environments", Path.GetFileName(environment) + ".json");
            if (!File.Exists(path))
                path = Path.Combine("Environments", "DefaultEnvironment.json");
            var items = JsonConvert.DeserializeObject<List<EnvironmentItem>>(File.ReadAllText(path)) ?? [];
            return items.ConvertAll(item => item.ToFixture());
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
