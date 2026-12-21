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

            public override bool Equals(object obj)
            {
                if (obj is Preset other)
                    return this.Id == other.Id;
                return false;
            }

            public override int GetHashCode() => Id.GetHashCode();
        }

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

        public List<Preset> GetPresets(string effectName)
        {
            using var db = dbFactory.CreateDbContext();
            return db.EffectPresets.AsNoTracking()
                .Where(p => p.EffectType == effectName)
                .OrderBy(p => p.CreatedAt)
                .ToList();
        }

        public bool PopulateEffect(IEffectConfig effect, Preset preset)
        {
            if (effect is null || preset is null || string.IsNullOrEmpty(preset.JsonData))
                return false;
            JsonConvert.PopulateObject(preset.JsonData, effect, parameterSettings);
            return true;
        }

        public bool OverridePreset(IEffectConfig effect, Preset preset)
        {
            if (effect is null || preset is null)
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
