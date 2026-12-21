using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Lighting;
using static BeatLED_Remastered.Connectivity.WLED.WLED;

namespace BeatLED_Remastered.Effects
{

    public abstract class BaseEffect : IEffectConfig
    {
        public virtual bool Selectable => true;
        public virtual bool Visible => true;
        public Guid? PresetId { get; set; }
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

        public event Action<EffectParameterChangedEventArgs> OnChanged;
        protected T SetProperty<T>(string field,T newValue)
        {
            // Trigger the change notification
            OnChanged?.Invoke(new EffectParameterChangedEventArgs(field, newValue));

            return newValue;
        }

        public void TriggerChange()
        {
            OnChanged?.Invoke(new EffectParameterChangedEventArgs(string.Empty, null));
        }

        public IEffectInstance CreateInstance(Segment segment, IDevice device)
        {
            if(device is AllDevices)
            {
                throw new InvalidOperationException("Cannot create an effect instance for AllDevices. Please create an instance for a specific device.");
            }
            object[] parameters = new object[] { segment, this, device };

            IEffectInstance? effect = (BaseEffectInstance?)Activator.CreateInstance(EffectInstance, parameters);
            return effect;
        }
    }

    public abstract class BaseEffectInstance : IEffectInstance
    {
        protected Segment segment { get; set; }
        protected BaseDevice device { get; set; }

        public IEffectConfig EffectConfig { get; }

        public BaseEffectInstance(Segment segment, IEffectConfig effectConfig, IDevice device)
        {
            EffectConfig = effectConfig;
            this.segment = segment;
            this.device = (BaseDevice)device; // let it crash if it's not the right type, we want to know about it
            Initialize();
        }

        public abstract void Render(byte[] buffer);

        public abstract void Initialize();

        public virtual void Dispose()
        {
        }

        protected void SetBufferColor(byte[] buffer, int index, RGB color)
        {
            if (index < 0 || index >= segment.Stop)
                return;
            int bufferIndex = index * 3;
            buffer[bufferIndex] = color.R;
            buffer[bufferIndex + 1] = color.G;
            buffer[bufferIndex + 2] = color.B;
        }

        protected void AddBufferColor(byte[] buffer, int index, RGB color)
        {
            if (index < 0 || index >= segment.Stop)
                return;
            int bufferIndex = index * 3;
            buffer[bufferIndex] = (byte)Math.Min(255, buffer[bufferIndex] + color.R);
            buffer[bufferIndex + 1] = (byte)Math.Min(255, buffer[bufferIndex + 1] + color.G);
            buffer[bufferIndex + 2] = (byte)Math.Min(255, buffer[bufferIndex + 2] + color.B);
        }
    }
}
