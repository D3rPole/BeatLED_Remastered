using BeatLED_Remastered.Lighting;
using System.Security.Cryptography.X509Certificates;

namespace BeatLED_Remastered.Effects
{
    public interface IEffect
    {
        // Effect Name
        public string Name { get; }
        // Effect Description
        public string Description { get; }
        // Effect Type or Category
        public string Type { get; }
        // Configuration Component type
        public Type ConfigComponent { get; }
        // Render method
        public byte[] Render(Connectivity.WLED.WLED.Segment segment);
        // Created deep copy, will be called when someone changes effect settings on a single device / segment
        public IEffect Clone();
    }
}
