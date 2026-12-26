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
        private const int DNRGBChunkSize = 489;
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
        /// <summary>UDP packets needed for one frame.</summary>
        [JsonIgnore]
        public int PacketsPerFrame => LEDCount <= ChunkSize ? 1 : (LEDCount + DNRGBChunkSize - 1) / DNRGBChunkSize;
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
            if (LEDCount == 0)
                return;

            if (LEDCount > ushort.MaxValue + 1)
                throw new ArgumentOutOfRangeException(nameof(LEDCount), "DNRGB supports at most 65536 LEDs.");

            using (UdpClient udpClient = new UdpClient(AddressFamily.InterNetwork))
            {
                if (LEDCount <= ChunkSize)
                {
                    byte[] bytes = new byte[LEDs.Length + 2];
                    bytes[0] = 0x02;
                    bytes[1] = 0x01;
                    Array.Copy(LEDs, 0, bytes, 2, LEDs.Length);

                    await udpClient.SendAsync(bytes, bytes.Length, IPAddress, Port);
                }
                else
                {
                    int chunks = PacketsPerFrame;
                    for (int i = 0; i < chunks; i++)
                    {
                        int startLedIndex = i * DNRGBChunkSize;
                        int ledsInChunk = Math.Min(DNRGBChunkSize, LEDCount - startLedIndex);
                        int startByteIndex = startLedIndex * 3;
                        int byteLength = ledsInChunk * 3;
                        byte[] chunk = new byte[byteLength + 4];
                        chunk[0] = 4;                               // DNRGB
                        chunk[1] = 2;                               // Timeout 2 s
                        chunk[2] = (byte)(startLedIndex >> 8);      // High Byte
                        chunk[3] = (byte)(startLedIndex & 0xFF);    // Low Byte
                        Array.Copy(LEDs, startByteIndex, chunk, 4, byteLength);
                        await udpClient.SendAsync(chunk, chunk.Length, IPAddress, Port);
                    }
                }
            }
        }

        public override void Update()
        {
            // Snapshot: segments can be added or removed on the Devices page while the loop renders.
            foreach (var segment in Segments.ToArray())
            {
                try
                {
                    GetOrCreateEffectInstance(segment)?.Render(LEDs);
                }
                catch (Exception e)
                {
                    // E.g. a segment whose range is being edited past the LED count: skip it, keep the others.
                    Console.WriteLine($"Rendering segment {segment.Start} - {segment.Stop} of {Name} failed: {e.Message}");
                }
            }
        }
    }
}
