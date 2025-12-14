using BeatLED_Remastered.Connectivity;

namespace BeatLED_Remastered.Configuration
{
    public class Config
    {
        public List<IDevice> Devices { get; set; }
        public GeneralConfig General { get; set; }
    }
}
