using BeatLED_Remastered.Connectivity.WLED;
using BeatLED_Remastered.Effects;
using BeatLED_Remastered.Effects.Static;
using System.ComponentModel;

namespace BeatLED_Remastered.Services
{
    public class EffectService : IEffectServive
    {
        public IEffect CreateEffect(EffectType effectType)
        {
            switch(effectType)
            {
                case EffectType.Static:
                    return new StaticEffect();
                default:
                    throw new NotImplementedException($"Effect type {effectType} is not implemented.");
            }
        }
    }
}
