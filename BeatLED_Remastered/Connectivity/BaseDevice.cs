using BeatLED_Remastered.Effects;
using BeatLED_Remastered.Services;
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
        [JsonIgnore]
        public int CurrentRefreshRate
        {
            get; set
            {
                field = value;
                DataUpdated?.Invoke();
            }
        }
        [JsonIgnore]
        public bool IsRunning => Program.Services.GetService<DeviceService>()?.IsRunning ?? false;
        public int RefreshRate { get; set; } = 60; // Default 60
        public event Action DataUpdated;
        public void InvokeUpdatedData()
        {
            DataUpdated?.Invoke();
        }

        public abstract string LogoPath { get; }

        public abstract Type CreateDeviceForm { get; }

        public abstract Type DeviceManagerItem { get; }
        [JsonIgnore]
        public byte[] LEDs { get; protected set; }

        public abstract bool Connect();

        public abstract void Disconnect();

        public abstract Task SendData();

        public abstract void Update();

        // List of Mapping for each environment
        public Dictionary<string, List<BaseFixtureMapping>> FixtureMappings { get; set; } = new();

        public abstract int LEDCount { get; set; }
    }
}
