using BeatLED_Remastered.Lighting;

namespace BeatLED_Remastered.Connectivity
{
    public class WLED : IDevice
    {
        public string Name { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }
        public string IPAddress { get; set; }
        public int Port { get; set; }
        public int LEDCount { get; set; }
        public bool Connect()
        {
            throw new NotImplementedException();
        }

        public void Disconnect()
        {
            throw new NotImplementedException();
        }

        public void SendData(LEDArray data)
        {
            throw new NotImplementedException();
        }
    }
}
