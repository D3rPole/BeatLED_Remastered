using BeatLED_Remastered.Effects;
using BeatLED_Remastered.Components.Elements.Devices.TestDevice;

namespace BeatLED_Remastered.Connectivity.TestDevice
{
    public class TestDevice : IDevice
    {
        public string DeviceType => "TestDevice";
        public string ID { get; set; }
        public string Name { get; set; }
        public DateTime CreationDate { get; set; }
        public IEffectConfig? DeviceEffect { get; set; }
        public List<Segment> Segments { get; set; }

        public string LogoPath { get => "WLED_ICON.png"; }

        public Type CreateDeviceForm => typeof(CreateDevice);

        public Type DeviceManagerItem => typeof(DeviceManagerItem);

        public bool Connect()
        {
            throw new NotImplementedException();
        }

        public void Disconnect()
        {
            throw new NotImplementedException();
        }

        public void SendData()
        {
            throw new NotImplementedException();
        }

        public void Update()
        {
            throw new NotImplementedException();
        }
    }
}
