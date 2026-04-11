using BeatLED_Remastered.Effects;
using System.Text.Json.Serialization;

namespace BeatLED_Remastered.Connectivity
{
    public abstract class BaseDevice : IDevice
    {
        public abstract string DeviceType { get; }
        public abstract string ID { get; set; }
        public abstract string Name { get; set; }
        public abstract DateTime CreationDate { get; set; }
        public abstract IEffectConfig DeviceEffect { get; set; }
        public abstract List<Segment> Segments { get; set; }

        public int RefreshRate { get; set; } = 60; // Default 60

        public abstract string LogoPath { get; }

        public abstract Type CreateDeviceForm { get; }

        public abstract Type DeviceManagerItem { get; }
        [JsonIgnore]
        public byte[] LEDs { get; protected set; }

        public abstract bool Connect();

        public abstract void Disconnect();

        public abstract void SendData();

        public abstract void Update();

        // List of Mapping for each environment
        public Dictionary<string, List<BaseFixtureMapping>> FixtureMappings { get; set; } = new();

        public abstract int LEDCount { get; set; }
    }
}
