using BeatLED_Remastered.Lighting;
using System.Security.Cryptography.X509Certificates;

namespace BeatLED_Remastered.Effects
{
    public interface IEffect
    {
        public string Name { get; }
        public string Description { get; }
        public string Type { get; }
        public int Length { get; }
        public Type ConfigComponent { get; }
        public LEDArray Render();
    }
}
