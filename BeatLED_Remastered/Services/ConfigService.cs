using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using NAudio.CoreAudioApi;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Runtime.InteropServices.JavaScript;
using System.Xml.Linq;

namespace BeatLED_Remastered.Services
{
    public class ConfigService
    {
        public readonly static string AppDataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BeatLED");
        public MMDevice GetMMDevice()
        {
            Config config = GetConfig();
            MMDeviceEnumerator deviceEnumerator = new MMDeviceEnumerator();
            try
            {
                MMDevice device = deviceEnumerator.GetDevice(config.Audio.CaptureDeviceId);
                if(device.State != DeviceState.Active)
                    throw new Exception("Device not active");
                return device;
            }
            catch
            {
                var device = deviceEnumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Console);
                if(device != null)
                {
                    Update(current => current.Audio.CaptureDeviceId = device.ID);
                    return device;
                }
                return null;
            }
        }

        public Config GetConfig()
        {
            try
            {
                if (!File.Exists(AppDataFolder + "\\config.json"))
                    return Config.NewConfig();
                string jsonString = File.ReadAllText(AppDataFolder + "\\config.json");
                if (jsonString is null || jsonString == string.Empty)
                    return Config.NewConfig();

                var settings = new JsonSerializerSettings
                {
                    TypeNameHandling = TypeNameHandling.Objects
                };

                var config = JsonConvert.DeserializeObject<Config>(jsonString, settings);
                if (config.General == null)
                    config.General = new();
                if (config.Devices == null)
                    config.Devices = new();
                if (config.Audio == null)
                    config.Audio = new();
                return config ?? Config.NewConfig();
            }
            catch (Exception ex)
            {
                Console.WriteLine("Error loading config: " + ex.Message);
                return Config.NewConfig();
            }
        }

        private static readonly object saveLock = new();

        /// <summary>
        /// Re-reads the current config file, applies <paramref name="change"/> and saves it.
        /// Use this instead of saving a config read earlier, so a component only writes the part it owns
        /// and cannot overwrite newer changes made elsewhere (e.g. Settings overwriting device edits).
        /// </summary>
        public void Update(Action<Config> change)
        {
            lock (saveLock)
            {
                var config = GetConfig();
                change(config);
                Save(config);
            }
        }

        public void Save(Config config)
        {
            try
            {
                if (config.General == null)
                    config.General = new();
                if (config.Devices == null)
                    config.Devices = new();
                if (config.Audio == null)
                    config.Audio = new();
                var settings = new JsonSerializerSettings
                {
                    TypeNameHandling = TypeNameHandling.Objects,
                    Formatting = Formatting.Indented
                };
                string jsonString = JsonConvert.SerializeObject(config, settings);
                File.WriteAllText(AppDataFolder + "\\config.json", jsonString);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Error saving config: " + ex.Message);
            }
        }
    }
}
