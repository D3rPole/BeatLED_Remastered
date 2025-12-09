using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Runtime.InteropServices.JavaScript;
using System.Xml.Linq;

namespace BeatLED_Remastered.Services
{
    public class ConfigService : IConfigService
    {
        /*public List<IDevice> Devices
        {
            get
            {
                string jsonString = File.ReadAllText("config.json");
                if(jsonString == null || jsonString == String.Empty)
                    return new List<IDevice>();

                var settings = new JsonSerializerSettings
                {
                    TypeNameHandling = TypeNameHandling.Objects
                };

                JObject json = JObject.Parse(jsonString);
                JToken? dataToken = json["Devices"];

                if (dataToken == null || dataToken.Type == JTokenType.Null)
                    return new List<IDevice>();

                var devices = dataToken.ToObject<List<IDevice>>(JsonSerializer.Create(settings));
                return devices ?? new List<IDevice>();
            }
            set
            {
                string jsonString = File.ReadAllText("config.json");

                var settings = new JsonSerializerSettings
                {
                    TypeNameHandling = TypeNameHandling.Objects,
                    Formatting = Formatting.Indented
                };

                JObject json = JObject.Parse(jsonString);
                JArray devices = JArray.FromObject(value, JsonSerializer.Create(settings));
                json["Devices"] = devices;

                jsonString = json.ToString();
                File.WriteAllText("config.json", jsonString);
            }
        }*/
        public Config Load()
        {
            try
            {
                if (!File.Exists("config.json"))
                    return new Config();
                string jsonString = File.ReadAllText("config.json");
                if (jsonString == null || jsonString == String.Empty)
                    return new Config();

                var settings = new JsonSerializerSettings
                {
                    TypeNameHandling = TypeNameHandling.Objects
                };

                var config = JsonConvert.DeserializeObject<Config>(jsonString, settings);
                return config ?? new Config();
            }
            catch (Exception ex)
            {
                Console.WriteLine("Error loading config: " + ex.Message);
                return new Config();
            }
        }

        public void Save(Config config)
        {
            try
            {
                var settings = new JsonSerializerSettings
                {
                    TypeNameHandling = TypeNameHandling.Objects,
                    Formatting = Formatting.Indented
                };
                string jsonString = JsonConvert.SerializeObject(config, settings);
                File.WriteAllText("config.json", jsonString);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Error saving config: " + ex.Message);
            }
        }
    }
}
