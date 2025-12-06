using BeatLED_Remastered.Connectivity;

namespace BeatLED_Remastered.Service
{
    public interface IDeviceService
    {
        public Task<List<IDevice>> SearchDevices();
        public Task<List<IDevice>> GetDevices();
        public void SaveDevices(List<IDevice> devices);
        public void SaveDevice(IDevice devices);
        public void DeleteDevice(IDevice device);
        public void NewDevice();

    }
}
