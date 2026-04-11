using BeatLED_Remastered.Effects;
using BeatLED_Remastered.Lighting;
using System.Text.Json.Serialization;

namespace BeatLED_Remastered.Connectivity
{
    public interface IDevice
    {
        public string DeviceType { get; }
        public string ID { get; set; }
        public string Name { get; set; }
        public DateTime CreationDate { get; set; }
        public IEffectConfig DeviceEffect { get; set; }
        public List<Segment> Segments { get; set; }
        public string LogoPath { get; }
        public int LEDCount { get; set; }
        public int CurrentRefreshRate { get; set; }
        public bool IsRunning { get; }
        public int RefreshRate { get; set; }
        public Type CreateDeviceForm { get; }
        public Type DeviceManagerItem { get; }
        public bool Connect();
        public void Update();
        public void Disconnect();
        public void SendData();
    }
}
