using BeatLED_Remastered.Connectivity;
using System.Text.Json.Serialization;

namespace BeatLED_Remastered.Configuration
{
    public class Config
    {
        public List<IDevice> Devices
        {
            get;
            set;
        }

        public GeneralConfig General
        {
            get;
            set;
        }

        public AudioConfig Audio
        {
            get;
            set;
        }

        public static Config NewConfig()
        {
            var config = new Config();
            config.Devices = new List<IDevice>();
            config.General = new GeneralConfig();
            config.Audio = new AudioConfig();
            return config; 
        }
    }
}
