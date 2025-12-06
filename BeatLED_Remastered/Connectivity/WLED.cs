using BeatLED_Remastered.Lighting;

namespace BeatLED_Remastered.Connectivity
{
    public class WLED : IDevice
    {
        public string ID { get; set; }
        public string Name { get; set; }
        public string IPAddress { get; set; }
        public int Port { get; set; }
        public DateTime CreationDate { get; set; }
        public int LEDCount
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
        private int ledCount;
        public LEDArray LEDs { get; private set; }

        public WLED()
        {
        }

        public WLED(string name, string ipAddress, int port, int ledCount)
        {
            ID = Guid.NewGuid().ToString();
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
    }
}
