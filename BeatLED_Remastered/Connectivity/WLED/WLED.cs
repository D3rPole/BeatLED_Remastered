using BeatLED_Remastered.Effects;
using BeatLED_Remastered.Lighting;
using Newtonsoft.Json;
using System.Reflection.Metadata.Ecma335;

namespace BeatLED_Remastered.Connectivity.WLED
{
    public class WLED : IDevice
    {
        public string ID { get; set; }
        public string Name { get; set; }
        public string IPAddress { get; set; }
        public ushort Port { get; set; }
        public DateTime CreationDate { get; set; }
        public uint LEDCount
        {
            get
            {
                return ledCount;
            }
            set
            {
                LEDs = new(value);
                ledCount = value;
            }
        }
        private uint ledCount;
        public List<WLED.Segment> Segments { get; set; }

        [JsonIgnore]
        public LEDArray LEDs { get; private set; }
        [JsonIgnore]
        public string LogoPath { get => "WLED_ICON.png"; }
        public IEffect? DeviceEffect { get; set; }

        //[JsonIgnore]


        public WLED()
        {
        }

        public WLED(string name, string ipAddress, ushort port, uint ledCount)
        {
            ID = Guid.NewGuid().ToString();
            Segments = new();
            CreationDate = DateTime.Now;
            Name = name;
            IPAddress = ipAddress;
            Port = port;
            LEDCount = ledCount;
        }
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

        public class Segment
        {
            public int Start { get; set; }
            public int Stop { get; set; }
            public bool Reverse { get; set; }
            public int Length { get => Stop - Start; }
            public IEffect? Effect { get; set; }
        }
    }
}
