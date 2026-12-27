using BeatLED_Remastered.Data;
using BeatLED_Remastered.Effects;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using System.Reflection;

namespace BeatLED_Remastered.Configuration
{
    /// <summary>Named parameter sets per effect type, stored in the EffectPresets table.</summary>
    public class EffectPresets
    {
        public class Preset
        {
            public Guid Id { get; set; } = Guid.NewGuid();
            /// <summary>Effect class name the preset belongs to (e.g. "RainbowEffect").</summary>
            public string EffectType { get; set; } = string.Empty;
            public string Name { get; set; }
            /// <summary>The effect's [EffectParameter] properties as JSON.</summary>
            public string JsonData { get; set; }
            /// <summary>Presets are listed in creation order.</summary>
            public DateTime CreatedAt { get; set; } = DateTime.Now;

            /// <summary>The built-in preset with the settings of a new effect. It is not stored and cannot be changed.</summary>
            public bool IsDefault => Id == DefaultPresetId;

            public override bool Equals(object obj)
            {
                if (obj is Preset other)
                    return this.Id == other.Id;
                return false;
            }

            public override int GetHashCode() => Id.GetHashCode();
        }

        private static readonly Guid DefaultPresetId = new("6f0d3f0e-5a0b-4c39-9d5e-2b1c7a8e4d10");

        private static readonly JsonSerializerSettings parameterSettings = new()
        {
            ContractResolver = new PresetResolver(),
            TypeNameHandling = TypeNameHandling.Objects,
            Formatting = Formatting.Indented
        };

        private readonly IDbContextFactory<BeatLedDbContext> dbFactory;

        public EffectPresets(IDbContextFactory<BeatLedDbContext> dbFactory)
        {
            this.dbFactory = dbFactory;
        }

        public Preset AddPreset(IEffectConfig effect, string presetName)
        {
            var preset = new Preset
            {
                EffectType = effect.GetType().Name,
                Name = presetName,
                JsonData = JsonConvert.SerializeObject(effect, parameterSettings)
            };
            using var db = dbFactory.CreateDbContext();
            db.EffectPresets.Add(preset);
            db.SaveChanges();
            return preset;
        }

        /// <summary>The presets for the type of the effect: the built-in default first, then the saved ones.</summary>
        public List<Preset> GetPresets(IEffectConfig effect)
        {
            string effectType = effect.GetType().Name;
            using var db = dbFactory.CreateDbContext();
            return [CreateDefaultPreset(effect), .. db.EffectPresets.AsNoTracking()
                .Where(p => p.EffectType == effectType)
                .OrderBy(p => p.CreatedAt)];
        }

        /// <summary>Takes the values from a new effect, so they always match its Initialize().</summary>
        private static Preset CreateDefaultPreset(IEffectConfig effect) => new()
        {
            Id = DefaultPresetId,
            EffectType = effect.GetType().Name,
            Name = "Default",
            JsonData = JsonConvert.SerializeObject(Activator.CreateInstance(effect.GetType()), parameterSettings)
        };

        /// <summary>Whether the effect has exactly the settings of the preset.</summary>
        public bool Matches(IEffectConfig effect, Preset preset) =>
            JsonConvert.SerializeObject(effect, parameterSettings) == preset.JsonData;

        public bool PopulateEffect(IEffectConfig effect, Preset preset)
        {
            if (effect is null || preset is null || string.IsNullOrEmpty(preset.JsonData))
                return false;
            JsonConvert.PopulateObject(preset.JsonData, effect, parameterSettings);
            // Colors are changed in place, which raises no event by itself.
            (effect as BaseEffect)?.TriggerChange();
            return true;
        }

        public bool OverridePreset(IEffectConfig effect, Preset preset)
        {
            if (effect is null || preset is null || preset.IsDefault)
                return false;

            using var db = dbFactory.CreateDbContext();
            var stored = db.EffectPresets.FirstOrDefault(p => p.Id == preset.Id && p.EffectType == effect.GetType().Name);
            if (stored is null)
                return false;

            preset.JsonData = JsonConvert.SerializeObject(effect, parameterSettings);
            stored.JsonData = preset.JsonData;
            db.SaveChanges();
            return true;
        }
    }

    [AttributeUsage(AttributeTargets.Property)]
    public class EffectParameterAttribute : Attribute { }

    public class PresetResolver : DefaultContractResolver
    {
        protected override JsonProperty CreateProperty(MemberInfo member, MemberSerialization memberSerialization)
        {
            JsonProperty property = base.CreateProperty(member, memberSerialization);

            // Only serialize if the property has the [EffectParameter] attribute
            property.Ignored = !member.GetCustomAttributes(typeof(EffectParameterAttribute), true).Any();

            return property;
        }
    }
}
