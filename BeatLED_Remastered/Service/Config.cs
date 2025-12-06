using BeatLED_Remastered.Connectivity;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Runtime.InteropServices.JavaScript;
using System.Xml.Linq;

namespace BeatLED_Remastered.Service
{
    public class Config : IConfig
    {
        public List<IDevice> Devices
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
        }
    }
}
