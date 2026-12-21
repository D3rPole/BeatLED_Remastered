using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Services;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;

namespace BeatLED_Remastered.Data
{
    /// <summary>
    /// One-time import of the old config.json and presets.json into the database. A file is only imported
    /// while its tables are still empty; afterwards it is renamed to *.imported and kept as a backup.
    /// </summary>
    public static class LegacyJsonImport
    {
        private static string ConfigFile => Path.Combine(ConfigService.AppDataFolder, "config.json");
        private static string PresetsFile => Path.Combine(ConfigService.AppDataFolder, "presets.json");

        public static void Run(IDbContextFactory<BeatLedDbContext> dbFactory, ConfigService configService, ILogger logger)
        {
            ImportConfig(dbFactory, configService, logger);
            ImportPresets(dbFactory, logger);
        }

        private static void ImportConfig(IDbContextFactory<BeatLedDbContext> dbFactory, ConfigService configService, ILogger logger)
        {
            if (!File.Exists(ConfigFile))
                return;
            try
            {
                using (var db = dbFactory.CreateDbContext())
                {
                    if (db.Settings.Any() || db.Devices.Any())
                    {
                        logger.LogWarning("{File} was not imported because the database already has a configuration.", ConfigFile);
                        return;
                    }
                }

                var json = File.ReadAllText(ConfigFile);
                var config = string.IsNullOrWhiteSpace(json)
                    ? null
                    : JsonConvert.DeserializeObject<Config>(json, new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.Objects });
                if (config is not null)
                {
                    configService.SaveSettings(new AppSettings
                    {
                        General = config.General ?? new(),
                        Audio = config.Audio ?? new()
                    });
                    configService.SaveDevices(config.Devices ?? []);
                    logger.LogInformation("Imported {Count} device(s) and the settings from {File}.", config.Devices?.Count ?? 0, ConfigFile);
                }
                MarkImported(ConfigFile);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Importing {File} failed; it is left in place.", ConfigFile);
            }
        }

        private static void ImportPresets(IDbContextFactory<BeatLedDbContext> dbFactory, ILogger logger)
        {
            if (!File.Exists(PresetsFile))
                return;
            try
            {
                using var db = dbFactory.CreateDbContext();
                if (db.EffectPresets.Any())
                {
                    logger.LogWarning("{File} was not imported because the database already has presets.", PresetsFile);
                    return;
                }

                var json = File.ReadAllText(PresetsFile);
                var presetsByEffect = string.IsNullOrWhiteSpace(json)
                    ? null
                    : JsonConvert.DeserializeObject<Dictionary<string, List<EffectPresets.Preset>>>(json);

                // Keep the old list order through CreatedAt.
                var createdAt = DateTime.Now;
                int count = 0;
                foreach (var (effectType, presets) in presetsByEffect ?? [])
                {
                    foreach (var preset in presets ?? [])
                    {
                        preset.EffectType = effectType;
                        preset.CreatedAt = createdAt.AddMilliseconds(count++);
                        db.EffectPresets.Add(preset);
                    }
                }
                db.SaveChanges();
                logger.LogInformation("Imported {Count} preset(s) from {File}.", count, PresetsFile);
                MarkImported(PresetsFile);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Importing {File} failed; it is left in place.", PresetsFile);
            }
        }

        private static void MarkImported(string file)
        {
            var target = file + ".imported";
            if (File.Exists(target))
                target = $"{file}.{DateTime.Now:yyyyMMddHHmmss}.imported";
            File.Move(file, target);
        }
    }
}
