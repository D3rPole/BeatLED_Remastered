using BeatLED_Remastered.Connectivity.WLED;
using BeatLED_Remastered.Effects;
using BeatLED_Remastered.Effects.Static;
using Microsoft.AspNetCore.Authentication.OAuth.Claims;
using System.ComponentModel;

namespace BeatLED_Remastered.Services;
public class EffectService
{
    // A registry of types: "Static" -> typeof(StaticEffect)
    private readonly Dictionary<string, Type> _effectRegistry;

    public EffectService()
    {
        // Automatically find all classes that implement IEffect and aren't abstract
        _effectRegistry = AppDomain.CurrentDomain.GetAssemblies()
            .SelectMany(s => s.GetTypes())
            .Where(p => typeof(IEffectConfig).IsAssignableFrom(p) && !p.IsInterface && !p.IsAbstract)
            .ToDictionary(t => t.Name.Replace("Effect", ""), t => t, StringComparer.OrdinalIgnoreCase);
    }

    // 1. Create instance by name (Modular replacement for the enum switch)
    public IEffectConfig? CreateEffect(string effectName)
    {
        if (_effectRegistry.TryGetValue(effectName, out var type))
        {
            return (IEffectConfig?)Activator.CreateInstance(type);
        }
        return null;
    }

    /// <summary>Creates an effect by its class name (e.g. "RainbowEffect").</summary>
    public IEffectConfig? CreateEffectOfType(string typeName)
    {
        var type = _effectRegistry.Values.FirstOrDefault(t => t.Name == typeName);
        return type is null ? null : (IEffectConfig?)Activator.CreateInstance(type);
    }

    // 2. Get list of available effects (Metadata only)
    public List<EffectMetadata> GetAvailableEffects()
    {
        var list = new List<EffectMetadata>();
        foreach (var type in _effectRegistry.Values)
        {
            var instance = (IEffectConfig?)Activator.CreateInstance(type);
            if (instance != null)
            {
                list.Add(new EffectMetadata(instance.Name, instance.Selectable, instance.Visible, instance.UsesFFT, instance.UsesBeatDetection, instance.UsesEnergy));
            }
        }
        return list;
    }
}

public record EffectMetadata(string Name, bool Selectable, bool Visible, bool UsesFFT, bool UsesBeatDetection, bool UsesEnergy);
