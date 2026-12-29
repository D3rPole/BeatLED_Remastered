using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Data;
using Microsoft.EntityFrameworkCore;
using NAudio.CoreAudioApi;

namespace BeatLED_Remastered.Services
{
    /// <summary>
    /// Reads and writes the configuration database: app settings and devices (with segments and fixture
    /// mappings). Every call uses its own short-lived context, so nothing returned here is tracked; the
    /// device objects stay plain live instances owned by DeviceService.
    /// </summary>
    public class ConfigService
    {
        /// <summary>Set the environment variable BEATLED_DATA to a folder with a copy of the database to test without touching the real one.</summary>
        public readonly static string AppDataFolder = Environment.GetEnvironmentVariable("BEATLED_DATA") is { Length: > 0 } folder
            ? folder
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BeatLED");

        private readonly IDbContextFactory<BeatLedDbContext> dbFactory;
        private static readonly object saveLock = new();

        public ConfigService(IDbContextFactory<BeatLedDbContext> dbFactory)
        {
            this.dbFactory = dbFactory;
        }

        public MMDevice GetMMDevice()
        {
            var settings = GetSettings();
            MMDeviceEnumerator deviceEnumerator = new MMDeviceEnumerator();
            try
            {
                MMDevice device = deviceEnumerator.GetDevice(settings.Audio.CaptureDeviceId);
                if(device.State != DeviceState.Active)
                    throw new Exception("Device not active");
                return device;
            }
            catch
            {
                var device = deviceEnumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Console);
                if(device != null)
                {
                    settings.Audio.CaptureDeviceId = device.ID;
                    SaveSettings(settings);
                    return device;
                }
                return null;
            }
        }

        #region Settings

        public AppSettings GetSettings()
        {
            try
            {
                using var db = dbFactory.CreateDbContext();
                var settings = db.Settings.AsNoTracking().FirstOrDefault(s => s.Id == AppSettings.SingletonId) ?? new AppSettings();
                settings.General ??= new();
                settings.Audio ??= new();
                return settings;
            }
            catch (Exception ex)
            {
                Console.WriteLine("Error loading settings: " + ex.Message);
                return new AppSettings();
            }
        }

        /// <summary>Saves the settings row only; devices are untouched.</summary>
        public void SaveSettings(AppSettings settings)
        {
            lock (saveLock)
            {
                try
                {
                    using var db = dbFactory.CreateDbContext();
                    var stored = db.Settings.FirstOrDefault(s => s.Id == AppSettings.SingletonId);
                    if (stored is null)
                    {
                        stored = new AppSettings();
                        db.Settings.Add(stored);
                    }
                    stored.General.BeatmapDirectory = settings.General?.BeatmapDirectory;
                    stored.General.AutoBeatmapEffect = settings.General?.AutoBeatmapEffect ?? true;
                    stored.General.EnableOneClickDownloads = settings.General?.EnableOneClickDownloads ?? true;
                    stored.General.MinLightsPerMinute = settings.General?.MinLightsPerMinute ?? GeneralConfig.DefaultMinLightsPerMinute;
                    stored.General.WarnAboutDuplicates = settings.General?.WarnAboutDuplicates ?? true;
                    stored.Audio.BufferSize = settings.Audio?.BufferSize ?? stored.Audio.BufferSize;
                    stored.Audio.CaptureDeviceId = settings.Audio?.CaptureDeviceId;
                    stored.Audio.LookAhead = settings.Audio?.LookAhead ?? false;
                    stored.Audio.CableDeviceId = settings.Audio?.CableDeviceId;
                    stored.Audio.PlaybackDeviceId = settings.Audio?.PlaybackDeviceId;
                    stored.Audio.LookAheadSeconds = settings.Audio?.LookAheadSeconds ?? AudioConfig.DefaultLookAheadSeconds;
                    db.SaveChanges();
                }
                catch (Exception ex)
                {
                    Console.WriteLine("Error saving settings: " + ex.Message);
                }
            }
        }

        #endregion

        #region Devices

        /// <summary>Loads all devices with their segments (in order) and fixture mappings per environment.</summary>
        public List<IDevice> LoadDevices()
        {
            try
            {
                using var db = dbFactory.CreateDbContext();
                var devices = db.Devices.AsNoTracking()
                    .Include(d => d.Segments.OrderBy(s => EF.Property<int>(s, BeatLedDbContext.PositionColumn)))
                    .OrderBy(d => d.CreationDate)
                    .ToList();

                var mappings = db.FixtureMappings.AsNoTracking()
                    .Select(m => new
                    {
                        Mapping = m,
                        DeviceId = EF.Property<string>(m, BeatLedDbContext.DeviceIdColumn),
                        Environment = EF.Property<string>(m, BeatLedDbContext.EnvironmentColumn),
                        Position = EF.Property<int>(m, BeatLedDbContext.PositionColumn)
                    })
                    .ToList();

                foreach (var device in devices)
                {
                    device.Segments ??= new();
                    device.FixtureMappings = mappings
                        .Where(m => m.DeviceId == device.ID)
                        .GroupBy(m => m.Environment)
                        .ToDictionary(g => g.Key, g => g.OrderBy(m => m.Position).Select(m => m.Mapping).ToList());
                }
                return devices.Cast<IDevice>().ToList();
            }
            catch (Exception ex)
            {
                Console.WriteLine("Error loading devices: " + ex.Message);
                return new();
            }
        }

        /// <summary>
        /// Replaces the stored devices with <paramref name="devices"/> (segments and fixture mappings included)
        /// in one transaction. The device objects are only read, so live instances can be passed in.
        /// </summary>
        public void SaveDevices(IEnumerable<IDevice> devices)
        {
            lock (saveLock)
            {
                try
                {
                    using var db = dbFactory.CreateDbContext();
                    using var transaction = db.Database.BeginTransaction();

                    // Bulk delete without tracking, so the same keys can be inserted again below.
                    db.FixtureMappings.ExecuteDelete();
                    db.Segments.ExecuteDelete();
                    db.Devices.ExecuteDelete();

                    foreach (var device in devices.OfType<BaseDevice>())
                    {
                        db.Devices.Add(device); // also adds its segments
                        int segmentPosition = 0;
                        foreach (var segment in device.Segments ?? [])
                            db.Entry(segment).Property(BeatLedDbContext.PositionColumn).CurrentValue = segmentPosition++;

                        foreach (var (environment, mappings) in device.FixtureMappings ?? [])
                        {
                            int mappingPosition = 0;
                            foreach (var mapping in mappings)
                            {
                                var entry = db.FixtureMappings.Add(mapping);
                                entry.Property(BeatLedDbContext.DeviceIdColumn).CurrentValue = device.ID;
                                entry.Property(BeatLedDbContext.EnvironmentColumn).CurrentValue = environment;
                                entry.Property(BeatLedDbContext.PositionColumn).CurrentValue = mappingPosition++;
                            }
                        }
                    }

                    db.SaveChanges();
                    transaction.Commit();
                }
                catch (Exception ex)
                {
                    Console.WriteLine("Error saving devices: " + ex.Message);
                }
            }
        }

        #endregion
    }
}
