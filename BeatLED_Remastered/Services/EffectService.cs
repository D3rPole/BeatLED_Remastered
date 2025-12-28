using BeatLED_Remastered.Connectivity.WLED;
using BeatLED_Remastered.Effects;
using BeatLED_Remastered.Effects.Static;
using System.ComponentModel;

namespace BeatLED_Remastered.Services
{
    /*public class EffectService : IEffectServive
    {
        /*public IEffect? CreateEffect(EffectType effectType)
        {
            switch(effectType)
            {
                case EffectType.Static:
                    return new StaticEffect();
                case EffectType.None:
                    return null;
                default:
                    throw new NotImplementedException($"Effect type {effectType} is not implemented.");
            }
        }
    }*/
    public class EffectService : IEffectServive
    {
        // A registry of types: "Static" -> typeof(StaticEffect)
        private readonly Dictionary<string, Type> _effectRegistry;

        public EffectService()
        {
            // Automatically find all classes that implement IEffect and aren't abstract
            _effectRegistry = AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(s => s.GetTypes())
                .Where(p => typeof(IEffect).IsAssignableFrom(p) && !p.IsInterface && !p.IsAbstract)
                .ToDictionary(t => t.Name.Replace("Effect", ""), t => t, StringComparer.OrdinalIgnoreCase);
        }

        // 1. Create instance by name (Modular replacement for the enum switch)
        public IEffect? CreateEffect(string effectName)
        {
            if (_effectRegistry.TryGetValue(effectName, out var type))
            {
                return (IEffect?)Activator.CreateInstance(type);
            }
            return null;
        }

        // 2. Get list of available effects (Metadata only)
        public List<EffectMetadata> GetAvailableEffects()
        {
            var list = new List<EffectMetadata>();
            foreach (var type in _effectRegistry.Values)
            {
                // Create a temporary instance to read the Name/Icon
                // Or use Custom Attributes if you don't want to instantiate here
                var instance = (IEffect?)Activator.CreateInstance(type);
                if (instance != null)
                {
                    list.Add(new EffectMetadata(instance.Name));
                }
            }
            return list;
        }
    }

    public record EffectMetadata(string Name);
}
