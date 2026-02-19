using BeatLED_Remastered.Connectivity;

namespace BeatLED_Remastered.Services
{
    public interface IDeviceService
    {
        public bool IsLooping { get; }
        public Task<List<IDevice>> DiscoverDevices();
        public Task<List<IDevice>> GetDevices();
        public void SaveDevices(List<IDevice> devices);
        public void SaveDevice(IDevice devices);
        public void DeleteDevice(IDevice device);
        public void AddDevice(IDevice device);
        public void StartLoops();
        public void StopLoops();
        public void LoadDevices();
        public List<DeviceData> GetAvailableDevices();
    }
}
