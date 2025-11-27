using BeatLED_Remastered.Lighting;

namespace BeatLED_Remastered.Connectivity
{
    public class WS2812b : IDevice
    {
        public string Name { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }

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
