using BeatLED_Remastered.Lighting;
using System.Text.Json.Serialization;

namespace BeatLED_Remastered.Connectivity
{

    [JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
    [JsonDerivedType(typeof(WLED), "WLED")]
    public interface IDevice
    {
        public string ID { get; set; }
        public string Name { get; set; }
        public bool Connect();
        public void Disconnect();
        public void SendData();
    }
}
