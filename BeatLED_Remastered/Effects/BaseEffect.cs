using BeatLED_Remastered.Lighting;
using static BeatLED_Remastered.Connectivity.WLED.WLED;

namespace BeatLED_Remastered.Effects
{
    public abstract class BaseEffect : IEffect
    {
        public abstract string Name { get; }

        public abstract string Description { get; }

        public abstract string Type { get; }

        public abstract Type ConfigComponent { get; }

        public abstract byte[] Render(Segment segment);
        public abstract void Initialize();
        public BaseEffect()
        {
            Initialize();
        }
        public virtual IEffect Clone()
        {
            var clone = (IEffect)MemberwiseClone();
            clone.Initialize();
            return clone;
        }

        public override string ToString()
        {
            return base.ToString() + GetHashCode();
        }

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
    }
}
