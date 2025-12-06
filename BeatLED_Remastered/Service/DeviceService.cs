using BeatLED_Remastered.Connectivity;

namespace BeatLED_Remastered.Service
{
    public class DeviceService : IDeviceService
    {
        private readonly IConfig config;

        public DeviceService(IConfig config)
        {
            this.config = config;
        }

        public async Task<List<IDevice>> GetDevices()
        {
            return config.Devices.OrderBy(t => t.ID).ToList();
        }

        public async void SaveDevices(List<IDevice> devices)
        {
            config.Devices = devices;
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

        public async void NewDevice()
        {
            /* TODO different kind of devices */
            var devices = await GetDevices();
            devices.Add(new WLED("WLED Device", "127.0.0.1", 21324,10));
            SaveDevices(devices);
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
