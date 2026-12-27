using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Lighting;
using BeatLED_Remastered.Services;

namespace BeatLED_Remastered.Effects
{
    /// <summary>
    /// Base of the effects that react to music: brightness, colors and how much they follow the song's energy.
    /// Abstract, so the effect registry does not list it.
    /// </summary>
    public abstract class SpectrumEffect : BaseEffect
    {
        [EffectParameter]
        public double Brightness { get { return field; } set { field = SetProperty(nameof(Brightness), value); } }

        /// <summary>How much the effect calms down and intensifies with the song: 0 not at all, 1 fully.</summary>
        [EffectParameter]
        public double EnergyAmount { get { return field; } set { field = SetProperty(nameof(EnergyAmount), value); } }
        public override bool UsesEnergy => true;

        [EffectParameter]
        public ColorSpectrum Spectrum
        {
            get { return field; }
            set
            {
                if (ReferenceEquals(field, value))
                    return;

                if (field is not null)
                    field.OnColorsChanged -= Spectrum_OnColorsChanged;

                field = SetProperty(nameof(Spectrum), value);
                if (field is not null)
                    field.OnColorsChanged += Spectrum_OnColorsChanged;
            }
        }

        /// <summary>
        /// Strength factor for an energy: 1 in usual parts, near 0 in calm and up to 2 in intense ones, depending
        /// on <see cref="EnergyAmount"/>.
        /// </summary>
        public double GetDrive(double energy) =>
            Math.Max(1 + Math.Clamp(EnergyAmount, 0, 1) * (2 * Stretch(energy) - 1), 0.15);

        /// <summary>
        /// Values of the drive at which the effect starts or stops doing something, in ascending order. They divide the
        /// energy meter into segments. Leave it empty if the effect only gets gradually stronger.
        /// </summary>
        protected virtual IEnumerable<double> DriveMarks => [];

        /// <summary>
        /// The energies from which on <see cref="GetDrive"/> reaches the <see cref="DriveMarks"/>: 0 if it always does
        /// with the current <see cref="EnergyAmount"/>, 1 if it never does.
        /// </summary>
        public IReadOnlyList<double> GetEnergyMarks()
        {
            double amount = Math.Clamp(EnergyAmount, 0, 1);
            return [.. DriveMarks.Select(drive =>
                drive <= 1 - amount ? 0 :
                drive > 1 + amount ? 1 :
                Unstretch(((drive - 1) / amount + 1) / 2))];
        }

        /// <summary>Brightness for an energy. Usual parts are dimmed too, which leaves room for the intense ones.</summary>
        public double GetLight(double energy)
        {
            double level = Stretch(energy);
            return Math.Pow(0.12 + 0.5 * level + 0.58 * level * level, Math.Clamp(EnergyAmount, 0, 1));
        }

        /// <summary>
        /// Spreads the energy over the whole range. Measured on 40 songs: half of the time it is between 0.55 and
        /// 0.77, intense parts reach 0.85 and calm ones go far down. So there is less room above the middle.
        /// </summary>
        private static double Stretch(double energy) =>
            Math.Clamp(0.5 + (energy > Middle ? StretchAbove : 1) * (energy - Middle), 0, 1);

        /// <summary>The energy for a level from <see cref="Stretch"/>.</summary>
        private static double Unstretch(double level) => Middle + (level - 0.5) / (level > 0.5 ? StretchAbove : 1);

        private const double Middle = 0.6;
        private const double StretchAbove = 2;

        /// <summary>The color stops a new effect starts with.</summary>
        protected abstract ColorSpectrumLine[] DefaultColors { get; }

        /// <summary>Sets the defaults. Overrides call the base first, then set their own parameters.</summary>
        public override void Initialize()
        {
            Brightness = 1;
            EnergyAmount = 0.8;
            if (Spectrum is null)
            {
                var spectrum = new ColorSpectrum();
                foreach (var stop in DefaultColors)
                    spectrum.Colors.Add(stop);
                Spectrum = spectrum;
            }
        }

        private void Spectrum_OnColorsChanged(object? sender, EventArgs args)
        {
            TriggerChange();
        }

        public override IEffectConfig Clone()
        {
            var clone = (SpectrumEffect)base.Clone();
            clone.Spectrum = Spectrum.Clone(); // otherwise both would edit the same colors
            return clone;
        }
    }

    /// <summary>
    /// Follows the energy of the song and offers drawing helpers. The brightness follows by itself; effects use
    /// <see cref="Drive"/> for size, number of things or the speed of free movement, never for the rhythm.
    /// </summary>
    public abstract class SpectrumEffectInstance<TEffect> : BaseEffectInstance<TEffect> where TEffect : SpectrumEffect
    {
        private const double DropSeconds = 0.5;
        /// <summary>Drive and light of the default state, whatever the energy settings are.</summary>
        private const double IdleDrive = 0.5, IdleLight = 0.5;
        private const double IdleInSeconds = 1.5, IdleOutSeconds = 0.6;

        private readonly MusicDetector musicDetector = Program.Services.GetRequiredService<MusicDetector>();
        private readonly EnergyService energyService = Program.Services.GetRequiredService<EnergyService>();
        private int seenDrops;
        private double dropFlash;
        private double light = 1;

        /// <summary>
        /// Strength factor from the song's energy right now, see <see cref="SpectrumEffect.GetDrive"/>.
        /// </summary>
        protected double Drive { get; private set; } = 1;
        /// <summary>True for one frame when the song drops (never if the effect does not follow the energy).</summary>
        protected bool IsDrop { get; private set; }

        /// <summary>
        /// How far the effect is in its default state, 0..1: calm, slow and dimmed, for when no music plays. The clock
        /// and the audio run on slowly in it, so most effects need nothing of their own.
        /// </summary>
        protected double Idle { get; private set; }
        /// <summary>Energy of the song right now, and the number of drops so far.</summary>
        protected virtual double Energy => energyService.Energy;
        protected virtual int DropCount => energyService.DropCount;
        /// <summary>Brightness from the energy of the song. <see cref="GetSpectrumColor"/> has it included.</summary>
        protected double Light => light;
        protected virtual bool IsIdle => !musicDetector.HasMusic;

        protected SpectrumEffectInstance(Segment segment, IEffectConfig effectConfig, IDevice device) : base(segment, effectConfig, device)
        {
            seenDrops = DropCount;
        }

        protected sealed override void BeginFrame(double deltaSeconds)
        {
            double amount = Math.Clamp(Effect.EnergyAmount, 0, 1);
            double energy = Energy;
            Idle = Math.Clamp(Idle + (IsIdle ? deltaSeconds / IdleInSeconds : -deltaSeconds / IdleOutSeconds), 0, 1);
            Drive = Blend(Effect.GetDrive(energy), IdleDrive);

            int drops = DropCount;
            IsDrop = drops != seenDrops && amount > 0;
            seenDrops = drops;
            dropFlash = IsDrop ? 1 : dropFlash * Math.Exp(-deltaSeconds / DropSeconds);

            light = Blend(Effect.GetLight(energy) * (1 + amount * dropFlash), IdleLight);

            UpdateSources(deltaSeconds);
            Animate(deltaSeconds);

            double Blend(double playing, double idle) => playing + (idle - playing) * Idle;
        }

        /// <summary>Brings the inputs (audio, beat) up to date, before <see cref="Animate"/>.</summary>
        protected virtual void UpdateSources(double deltaSeconds) { }

        /// <summary>Advances the animation by one frame.</summary>
        protected virtual void Animate(double deltaSeconds) { }

        /// <summary>Color of the effect's spectrum at 0..1, dimmed by <paramref name="intensity"/>, the brightness and the song's energy.</summary>
        protected RGB GetSpectrumColor(double spectrumPosition, double intensity) =>
            Effect.Spectrum.GetColorAtPosition((float)Math.Clamp(spectrumPosition, 0, 1)) * (Math.Max(intensity, 0) * Effect.Brightness * light);

        /// <summary>Folds the segment at its center: 0 in the middle, 1 at both ends.</summary>
        protected static double FromCenter(double position) => Math.Abs(2 * position - 1);

        /// <summary>Soft dot: 1 at the center, 0 from <paramref name="radius"/> on.</summary>
        protected static double Glow(double distance, double radius)
        {
            double value = Math.Max(0, 1 - Math.Abs(distance) / radius);
            return value * value * (3 - 2 * value);
        }
    }
}
