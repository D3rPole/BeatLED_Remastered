using BeatLED_Remastered.Effects;
using BeatLED_Remastered.Services;
using MudBlazor.Charts;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using System.Reflection;

namespace BeatLED_Remastered.Configuration
{
    public class EffectPresets
    {
        public class Preset
        {
            public Guid Id { get; set; } = Guid.NewGuid();
            public string Name { get; set; }
            public string JsonData { get; set; }

            public override bool Equals(object obj)
            {
                if (obj is Preset other)
                    return this.Id == other.Id;
                return false;
            }

            public override int GetHashCode() => Id.GetHashCode();
        }

        public Dictionary<string,List<Preset>> Presets;

        public Preset AddPreset(IEffectConfig effect, string presetName)
        {
            if (Presets == null)
                Presets = new();
            string effectName = effect.GetType().Name;
            if (!Presets.ContainsKey(effectName))
                Presets.Add(effectName, new());

            var presetList = Presets[effectName];

            var settings = new JsonSerializerSettings
            {
                ContractResolver = new PresetResolver(),
                TypeNameHandling = TypeNameHandling.Objects,
                Formatting = Formatting.Indented
            };
            var preset = new Preset() { Name = presetName, JsonData = JsonConvert.SerializeObject(effect, settings) };
            presetList.Add(preset);
            Save();
            return preset;
        }

        public void Save()
        {
            var settings = new JsonSerializerSettings
            {
                Formatting = Formatting.Indented
            };
            string jsonString = JsonConvert.SerializeObject(Presets, settings);
            File.WriteAllText(ConfigService.AppDataFolder + "\\presets.json", jsonString);
        }
        public void Load()
        {
            if (!File.Exists(ConfigService.AppDataFolder + "\\presets.json"))
                return;

            string jsonString = File.ReadAllText(ConfigService.AppDataFolder + "\\presets.json");
            if (jsonString is null || jsonString == string.Empty)
                return;

            var settings = new JsonSerializerSettings
            {
                TypeNameHandling = TypeNameHandling.Objects,
                Formatting = Formatting.Indented
            };
            Presets = JsonConvert.DeserializeObject<Dictionary<string, List<Preset>>>(jsonString,settings);
        }

        public List<Preset>? GetPresets(string effectName)
        {
            Load();
            if (Presets == null)
                Presets = new();
            
            if (!Presets.ContainsKey(effectName))
                Presets.Add(effectName, new());

            var presets = Presets[effectName];
            return presets;
        }

        public bool PopulateEffect(IEffectConfig effect, Preset preset)
        {
            if (effect is null || preset is null || preset.JsonData is null || preset.JsonData == string.Empty)
                return false;
            var settings = new JsonSerializerSettings
            {
                ContractResolver = new PresetResolver(),
                TypeNameHandling = TypeNameHandling.Objects,
                Formatting = Formatting.Indented
            };
            JsonConvert.PopulateObject(preset.JsonData, effect, settings);
            return true;
        }

        public bool OverridePreset(IEffectConfig effect, Preset preset)
        {
            var presets = GetPresets(effect.GetType().Name);
            if (effect is null || preset is null || presets is null || !presets.Contains(preset))
                return false;

            var settings = new JsonSerializerSettings
            {
                ContractResolver = new PresetResolver(),
                TypeNameHandling = TypeNameHandling.Objects,
                Formatting = Formatting.Indented
            };
            preset.JsonData = JsonConvert.SerializeObject(effect, settings);
            int index = presets.FindIndex(x => x.Id == preset.Id);
            if (index < 0)
                return false;
            presets[index] = preset;

            Save();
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
