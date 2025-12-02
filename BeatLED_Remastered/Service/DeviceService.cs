using BeatLED_Remastered.Connectivity;

namespace BeatLED_Remastered.Service
{
    public class DeviceService : IDeviceService
    {
        public async Task<List<IDevice>> GetDevices()
        {
            List<IDevice> devices = new List<IDevice>();
            IDevice device = new WLED()
            {
                Name = "Test WLED Device",
                IPAddress = "1.1.1.1",
                Port = 80,
                LEDCount = 60
            };
            devices.Add(device);
            return devices;
        }

        public async void SaveDevices(List<IDevice> devices)
        {
            throw new NotImplementedException();
        }

        public async void SaveDevice(IDevice device)
        {
            throw new NotImplementedException();
        }

        public async Task<List<IDevice>> SearchDevices()
        {
            throw new NotImplementedException();
        }
    }
}
