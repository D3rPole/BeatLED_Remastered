
using BeatLED_Remastered.Effects;

namespace BeatLED_Remastered.Connectivity
{
    /* Placeholder that represents all devices
     * Eg: Home -> All Devices list option
     * This will throw NotImplementedException for all members
     */
    public class AllDevices : IDevice
    {
        public string DeviceType => "AllDevices";
        private static AllDevices? _instance;
        public static AllDevices Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = new AllDevices();
                }
                return _instance;
            }
        }
        public string ID { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }
        public string Name { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }
        public DateTime CreationDate { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }

        public string LogoPath => throw new NotImplementedException();

        public IEffectConfig DeviceEffect { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }
        public List<Segment> Segments { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }

        public Type CreateDeviceForm => throw new NotImplementedException();

        public Type DeviceManagerItem => throw new NotImplementedException();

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
