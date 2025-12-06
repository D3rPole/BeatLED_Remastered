using BeatLED_Remastered.Connectivity;

namespace BeatLED_Remastered.Service
{
    public interface IConfig
    {
        public List<IDevice> Devices { get; set; }
    }
}
