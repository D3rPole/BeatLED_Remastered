using BeatLED_Remastered.Components.Pages;
using BeatLED_Remastered.Effects;
using BeatLED_Remastered.Lighting;
using Newtonsoft.Json;
using System.Net;
using System.Net.Sockets;
using System.Reflection.Metadata.Ecma335;
using System.Text;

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
                LEDs = new byte[value * 3];
                ledCount = value;
            }
        }
        private uint ledCount;
        public List<WLED.Segment> Segments { get; set; }

        [JsonIgnore]
        public byte[] LEDs { get; private set; }
        [JsonIgnore]
        public string LogoPath { get => "WLED_ICON.png"; }
        public IEffect? DeviceEffect { get; set; }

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
            return true;
        }

        public void Disconnect()
        {
            
        }

        public void SendData()
        {
            using (UdpClient udpClient = new UdpClient(AddressFamily.InterNetwork))
            {
                try
                {
                    byte[] bytes = new byte[LEDs.Length + 2];
                    bytes[0] = 0x02; 
                    bytes[1] = 0x01; 
                    Array.Copy(LEDs, 0, bytes, 2, LEDs.Length);

                    udpClient.Send(bytes, bytes.Length, IPAddress, Port);
                }
                catch (Exception e)
                {
                    // TODO: Handle exceptions (logging, user message)
                }
            }
        }

        public void Update()
        {
            foreach (var segment in Segments)
            {
                IEffect? effect = null;
                if (Home.globalEffect != null)
                    effect = Home.globalEffect;
                if (this.DeviceEffect != null)
                    effect = this.DeviceEffect;
                if(segment.Effect != null)
                    effect = segment.Effect;
                if (effect == null)
                    continue;

                var colors = effect.Render(segment);
                for (int i = 0; i < segment.Length; i++)
                {
                    int ledIndex = segment.Start + i;
                    LEDs[ledIndex * 3] = colors[i * 3];
                    LEDs[ledIndex * 3 + 1] = colors[i * 3 + 1];
                    LEDs[ledIndex * 3 + 2] = colors[i * 3 + 2];
                }
            }
        }

        public class Segment
        {
            public int Start { get; set; }
            public int Stop { get; set; }
            public bool Reverse { get; set; }
            public int Length { get => Stop - Start; }
            public IEffect? Effect { get; set; }

            private Services.FFT fft;
            /* TODO EITHER IMPLEMENT FFT HERE OR DO A BETTER EFFECT SYSTEM -> Problem same fft on every single segment leads to conflicts */
            private event EventHandler<double[]> fftUpdated;

            public event EventHandler<double[]> FFTUpdated
            {
                add
                {
                    if(fftUpdated == null)
                    {
                        fft = new Services.FFT();
                    }
                    fftUpdated += value;
                }
                remove
                {
                    fftUpdated -= value;
                }
            }
        }
    }
}
