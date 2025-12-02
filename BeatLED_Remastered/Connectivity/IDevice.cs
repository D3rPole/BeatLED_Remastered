using BeatLED_Remastered.Lighting;

namespace BeatLED_Remastered.Connectivity
{
    public interface IDevice
    {
        public string ID { get; set; }
        public string Name { get; set; }
        public bool Connect();
        public void Disconnect();
        public void SendData();
    }
}
