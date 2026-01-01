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
    }
}
