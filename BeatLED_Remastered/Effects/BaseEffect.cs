using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Lighting;
using static BeatLED_Remastered.Connectivity.WLED.WLED;

namespace BeatLED_Remastered.Effects
{
    public abstract class BaseEffect : IEffectConfig
    {
        public virtual bool Selectable => true;
        public virtual bool Visible => true;
        public abstract string Name { get; }

        public abstract string Description { get; }

        public abstract string Type { get; }

        public abstract Type ConfigComponent { get; }

        public abstract Type EffectInstance { get; }

        public BaseEffect() { Initialize(); }

        public virtual IEffectConfig Clone()
        {
            var clone = (IEffectConfig)MemberwiseClone();
            clone.Initialize();
            return clone;
        }

        public override string ToString()
        {
            return base.ToString() + GetHashCode();
        }

        public abstract void Initialize();

        public event Action OnChanged;
        protected T SetProperty<T>(T newValue)
        {
            // Trigger the change notification
            OnChanged?.Invoke();

            return newValue;
        }

        public void TriggerChange()
        {
            OnChanged?.Invoke();
        }

        public IEffectInstance CreateInstance(Segment segment)
        {
            object[] parameters = new object[] { segment, this };

            IEffectInstance? effect = (BaseEffectInstance?)Activator.CreateInstance(EffectInstance, parameters);
            return effect;
        }
    }

    public abstract class BaseEffectInstance : IEffectInstance
    {
        protected Segment segment { get; set; }

        public IEffectConfig EffectConfig { get; }

        public BaseEffectInstance(Segment segment, IEffectConfig effectConfig)
        {
            EffectConfig = effectConfig;
            this.segment = segment;
            Initialize();
        }

        public abstract void Render(byte[] buffer);

        public abstract void Initialize();
    }

}
