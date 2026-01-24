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
        public void Initialize();
        public IEffect Clone();
        public event Action OnChanged;
    }
}
