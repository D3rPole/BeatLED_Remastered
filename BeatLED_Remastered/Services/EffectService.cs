using BeatLED_Remastered.Effects;
using BeatLED_Remastered.Effects.Static;

namespace BeatLED_Remastered.Services
{
    public class EffectService : IEffectServive
    {
        public List<IEffect> GetEffects() => new()
        {
            new StaticEffect()
        };
    }
}
