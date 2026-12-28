using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Lighting;
using System.Diagnostics;

namespace BeatLED_Remastered.Effects
{

    public abstract class BaseEffect : IEffectConfig
    {
        public virtual bool Selectable => true;
        public virtual bool Visible => true;
        public virtual bool UsesFFT => false;
        public virtual bool UsesBeatDetection => false;
        public virtual bool UsesEnergy => false;
        public virtual bool UsesLookAhead => false;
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

    /// <summary>
    /// Renders one segment. This class owns the LED loop and all buffer access: once per frame it calls
    /// <see cref="BeginFrame"/>, then <see cref="GetColor"/> for every LED of the segment.
    /// </summary>
    public abstract class BaseEffectInstance : IEffectInstance
    {
        /// <summary>Longest step an animation sees, so a pause or a hiccup does not make it jump.</summary>
        private const double MaxFrameSeconds = 0.25;

        private long lastFrameTimestamp;

        protected Segment segment { get; }
        protected BaseDevice device { get; }

        /// <summary>Distance between two neighbouring LEDs in positions. Anything narrower can fall between LEDs.</summary>
        protected double LedSpacing => 1.0 / Math.Max(PositionCount(segment.Length, segment.Mirror) - 1, 1);

        public IEffectConfig EffectConfig { get; }

        public BaseEffectInstance(Segment segment, IEffectConfig effectConfig, IDevice device)
        {
            EffectConfig = effectConfig;
            this.segment = segment;
            this.device = (BaseDevice)device; // let it crash if it's not the right type, we want to know about it
            Initialize();
        }

        public void Render(byte[] buffer)
        {
            long now = Stopwatch.GetTimestamp();
            double deltaSeconds = lastFrameTimestamp == 0
                ? 0
                : Math.Min(Stopwatch.GetElapsedTime(lastFrameTimestamp, now).TotalSeconds, MaxFrameSeconds);
            lastFrameTimestamp = now;

            BeginFrame(deltaSeconds);

            // Read once: the segment can be edited on the Devices page while it renders.
            int start = segment.Start;
            int length = segment.Length;
            bool reverse = segment.Reverse;
            bool mirror = segment.Mirror;
            int end = Math.Min(start + length, buffer.Length / 3);
            for (int ledIndex = Math.Max(start, 0); ledIndex < end; ledIndex++)
            {
                double position = GetPosition(ledIndex - start, length, reverse, mirror);
                GetColor(position, ledIndex)?.WriteToBuffer(buffer, ledIndex * 3);
            }
        }

        /// <summary>
        /// Mirror folds the segment at its center: both ends are 0.0, the center is 1.0. Reverse is applied
        /// afterwards, so a mirrored and reversed segment runs from the center (0.0) to both ends (1.0).
        /// Same order as in the fixture mappings.
        /// </summary>
        private static double GetPosition(int offset, int length, bool reverse, bool mirror)
        {
            if (mirror)
                offset = Math.Min(offset, length - 1 - offset);

            int count = PositionCount(length, mirror);
            double position = count > 1 ? offset / (double)(count - 1) : 0;
            return reverse ? 1 - position : position;
        }

        /// <summary>Number of different positions: a mirrored segment shows each one twice (except an odd center LED).</summary>
        private static int PositionCount(int length, bool mirror) => mirror ? (length + 1) / 2 : length;

        /// <summary>
        /// Called once per frame before the LEDs are drawn. Advance animations by
        /// <paramref name="deltaSeconds"/> here (0 on the first frame), never in <see cref="GetColor"/>.
        /// </summary>
        protected virtual void BeginFrame(double deltaSeconds) { }

        /// <summary>
        /// Color of one LED, or null to leave it as it is.
        /// </summary>
        /// <param name="position">Position along the segment, 0.0 (first LED) to 1.0 (last LED). Reverse and mirror are already applied.</param>
        /// <param name="ledIndex">
        /// Real index of the LED on the device (not relative to the segment, not reversed or mirrored), for effects that
        /// address physical LEDs, like the beatmap effect.
        /// </param>
        protected abstract RGB? GetColor(double position, int ledIndex);

        /// <summary>Called by the base constructor, i.e. before the constructor body of the derived class runs.</summary>
        public virtual void Initialize() { }

        public virtual void Dispose() { }
    }

    /// <summary>Effect instance with typed access to its configuration.</summary>
    public abstract class BaseEffectInstance<TEffect> : BaseEffectInstance where TEffect : class, IEffectConfig
    {
        protected TEffect Effect => (TEffect)EffectConfig;

        protected BaseEffectInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device) { }
    }
}
