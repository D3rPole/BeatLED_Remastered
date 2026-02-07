using BeatLED_Remastered.Connectivity.WLED;
using BeatLED_Remastered.Effects;
using System.ComponentModel;
using System.Reflection;
using static BeatLED_Remastered.Services.EffectService;

namespace BeatLED_Remastered.Services
{
    public enum EffectType
    {
        [Description("No effect")]
        None,
        [Description("Static color")]
        Static,
        [Description("Rainbow")]
        Rainbow
    }
    public interface IEffectServive
    {
        public IEffectConfig? CreateEffect(string effectName);
        public List<EffectMetadata> GetAvailableEffects();
    }
}
