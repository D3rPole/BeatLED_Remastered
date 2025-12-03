using BeatLED_Remastered.Connectivity;

namespace BeatLED_Remastered.Service
{
    public class DeviceService : IDeviceService
    {
        private readonly IConfiguration configuration;

        public DeviceService(IConfiguration configuration)
        {
            this.configuration = configuration;
        }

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
            configuration["Devices"] = System.Text.Json.JsonSerializer.Serialize(devices);
        }

        public async void SaveDevice(IDevice device)
        {
            var list = GetDevices();
            if(list.Result.Any(d => d.ID == device.ID))
            {
                var existingDevice = list.Result.First(d => d.ID == device.ID);
                list.Result.Remove(existingDevice);
            }
            list.Result.Add(device);
            SaveDevices(list.Result);
        }

        public async Task<List<IDevice>> SearchDevices()
        {
            throw new NotImplementedException();
        }

        public void DeleteDevice(IDevice device)
        {
            var list = GetDevices();
            if (list.Result.Any(d => d.ID == device.ID))
            {
                var existingDevice = list.Result.First(d => d.ID == device.ID);
                list.Result.Remove(existingDevice);
            }
            SaveDevices(list.Result);
        }
    }
}
