using Microsoft.AspNetCore.Components;

namespace BeatLED_Remastered.Effects
{
    public interface IEffectConfig
    {
        public IEffect Effect { set; }
        public EventCallback<IEffect> EffectSettingsChanged { get; set; }
    }
}
