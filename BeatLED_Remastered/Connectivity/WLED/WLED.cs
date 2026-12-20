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
        public const int ChunkSize = 490;
        public override string DeviceType => "WLED";
        public override string ID { get; set; }
        public override string Name { get; set; }
        public string IPAddress { get; set; }
        public ushort Port { get; set; }
        public override DateTime CreationDate { get; set; }
        public override Type CreateDeviceForm => typeof(CreateDevice);
        public override Type DeviceManagerItem => typeof(DeviceManagerItem);
        public override int LEDCount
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
        private int ledCount;
        public override List<Segment> Segments { get; set; }
        [JsonIgnore]
        public override string LogoPath { get => "WLED_ICON.png"; }
        public override IEffectConfig? DeviceEffect { get; set; }

        public WLED()
        {
        }

        public WLED(string name, string ipAddress, ushort port, int ledCount)
        {
            ID = ipAddress; // so duplicates are not allowed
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

        public override async Task SendData()
        {
            using (UdpClient udpClient = new UdpClient(AddressFamily.InterNetwork))
            {
                try
                {
                    if (LEDs.Length == 0)
                        return;

                    if (LEDs.Length <= ChunkSize)
                    {
                        byte[] bytes = new byte[LEDs.Length + 2];
                        bytes[0] = 0x02;
                        bytes[1] = 0x01;
                        Array.Copy(LEDs, 0, bytes, 2, LEDs.Length);

                        await udpClient.SendAsync(bytes, bytes.Length, IPAddress, Port);
                    }
                    else
                    {
                        int chunks = (int)Math.Ceiling((double)LEDs.Length / ChunkSize);
                        for (int i = 0; i < chunks; i++)
                        {
                            int startIndex = i * ChunkSize;
                            int length = Math.Min(ChunkSize, LEDs.Length - startIndex);
                            byte[] chunk = new byte[length + 4];
                            ushort startIndexUInt16 = (ushort)startIndex;
                            chunk[0] = 4;                          // DNRGB
                            chunk[1] = 2;                          // Timeout 2 s
                            chunk[2] = (byte)(startIndex >> 8);    // High Byte
                            chunk[3] = (byte)(startIndex & 0xFF);  // Low Byte
                            Array.Copy(LEDs, startIndex, chunk, 4, length);
                            await udpClient.SendAsync(chunk, chunk.Length, IPAddress, Port);
                        }
                    }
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
                for (int i = 0; i < LEDs.Count(); i++)
                {
                    //    LEDs[i] = 0;
                }
                effectInstance.Render(LEDs);
            }
        }
    }
}
