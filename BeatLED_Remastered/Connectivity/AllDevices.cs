
using BeatLED_Remastered.Effects;

namespace BeatLED_Remastered.Connectivity
{
    /* Placeholder that represents all devices
     * Eg: Home -> All Devices list option
     * This will throw NotImplementedException for all members
     */
    public class AllDevices : BaseDevice
    {
        public override string DeviceType => "AllDevices";
        private static AllDevices? _instance;

        public AllDevices()
        {
        }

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
        public override string ID { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }
        public override string Name { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }
        public override DateTime CreationDate { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }

        public override string LogoPath => throw new NotImplementedException();

        public override IEffectConfig DeviceEffect { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }
        public override List<Segment> Segments { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }

        public override Type CreateDeviceForm => throw new NotImplementedException();

        public override Type DeviceManagerItem => throw new NotImplementedException();

        public override int LEDCount { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }
        
        public override bool Connect()
        {
            throw new NotImplementedException();
        }

        public override void Disconnect()
        {
            throw new NotImplementedException();
        }

        public override async Task SendData()
        {
            throw new NotImplementedException();
        }

        public override void Update()
        {
            throw new NotImplementedException();
        }
    }
}
