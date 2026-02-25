using BeatLED_Remastered.Components.Elements.Devices.WLED;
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
    public class WLED : BaseDevice
    {
        public override string DeviceType => "WLED";
        public override string ID { get; set; }
        public override string Name { get; set; }
        public string IPAddress { get; set; }
        public ushort Port { get; set; }
        public override DateTime CreationDate { get; set; }
        public override Type CreateDeviceForm => typeof(CreateDevice);
        public override Type DeviceManagerItem => typeof(DeviceManagerItem);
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
        public override List<Segment> Segments { get; set; }

        [JsonIgnore]
        public byte[] LEDs { get; private set; }
        [JsonIgnore]
        public override string LogoPath { get => "WLED_ICON.png"; }
        public override IEffectConfig? DeviceEffect { get; set; }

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
        public override bool Connect()
        {
            return true;
        }

        public override void Disconnect()
        {

        }

        public override void SendData()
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

        public override void Update()
        {
            foreach (var segment in Segments)
            {
                IEffectConfig? effect = null;
                if (Home.globalEffect is not null)
                    effect = Home.globalEffect;
                if (this.DeviceEffect is not null)
                    effect = this.DeviceEffect;
                if (segment.Effect is not null)
                    effect = segment.Effect;
                if (effect is null)
                    continue;

                IEffectInstance? effectInstance = segment.EffectInstance;
                if (effectInstance is null)
                    continue;
                var colors = effectInstance.Render();
                for (int i = 0; i < segment.Length; i++)
                {
                    int ledIndex = segment.Start + i;
                    LEDs[ledIndex * 3] = colors[i * 3];
                    LEDs[ledIndex * 3 + 1] = colors[i * 3 + 1];
                    LEDs[ledIndex * 3 + 2] = colors[i * 3 + 2];
                }
            }
        }
    }
}
