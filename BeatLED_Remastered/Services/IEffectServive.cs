using BeatLED_Remastered.Connectivity.WLED;
using BeatLED_Remastered.Effects;
using System.ComponentModel;
using System.Reflection;
using static BeatLED_Remastered.Services.EffectService;

namespace BeatLED_Remastered.Services
{
    public enum EffectType
    {
        [Description("Static Color")]
        Static
    }
    public interface IEffectServive
    {
        public IEffect CreateEffect(EffectType effectType);
    }
}
