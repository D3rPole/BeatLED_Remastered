using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Connectivity.FixtureMappings;
using BeatLED_Remastered.Effects;
using BeatLED_Remastered.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Design;
using Newtonsoft.Json;
using WledDevice = BeatLED_Remastered.Connectivity.WLED.WLED;

namespace BeatLED_Remastered.Data
{
    /// <summary>
    /// The configuration database (SQLite): settings, devices with their segments, fixture mappings and
    /// effect presets, plus the cached metadata and hashes of the beatmaps. The domain classes are mapped directly (fluent configuration only, no attributes).
    /// Effect configurations are polymorphic with effect-specific parameters, so they are stored as JSON.
    /// </summary>
    public class BeatLedDbContext : DbContext
    {
        public static string DatabasePath => Path.Combine(ConfigService.AppDataFolder, "beatled.db");

        // Shadow properties: persistence-only data the domain classes do not carry.
        public const string DeviceIdColumn = "DeviceId";
        public const string PositionColumn = "Position";
        public const string EnvironmentColumn = "Environment";

        public BeatLedDbContext(DbContextOptions<BeatLedDbContext> options) : base(options) { }

        public DbSet<AppSettings> Settings => Set<AppSettings>();
        public DbSet<BaseDevice> Devices => Set<BaseDevice>();
        public DbSet<Segment> Segments => Set<Segment>();
        public DbSet<BaseFixtureMapping> FixtureMappings => Set<BaseFixtureMapping>();
        public DbSet<EffectPresets.Preset> EffectPresets => Set<EffectPresets.Preset>();
        public DbSet<StoredBeatmapMetadata> BeatmapMetadata => Set<StoredBeatmapMetadata>();
        public DbSet<BeatmapHash> BeatmapHashes => Set<BeatmapHash>();
        public DbSet<StoredBeatmap> Beatmaps => Set<StoredBeatmap>();
        public DbSet<TrainingMap> TrainingMaps => Set<TrainingMap>();

        private static readonly Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime, DateTime> LocalDate =
            new(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Local));

        public static void Configure(DbContextOptionsBuilder options) =>
            options.UseSqlite($"Data Source={DatabasePath}");

        protected override void OnModelCreating(ModelBuilder model)
        {
            // Always go through the properties: some setters do work (e.g. WLED.LEDCount allocates the LED buffer).
            model.UsePropertyAccessMode(PropertyAccessMode.Property);
            // SQLite stores no DateTimeKind; all dates here are local times.
            model.Entity<BaseDevice>().Property(d => d.CreationDate).HasConversion(LocalDate);
            model.Entity<EffectPresets.Preset>().Property(p => p.CreatedAt).HasConversion(LocalDate);

            model.Entity<AppSettings>(settings =>
            {
                settings.ToTable("Settings");
                settings.Property(s => s.Id).ValueGeneratedNever();
                // The domain classes are not nullable-annotated: say explicitly which columns may be null.
                settings.OwnsOne(s => s.General, general =>
                {
                    general.Property(g => g.BeatmapDirectory).IsRequired(false);
                    // Existing settings rows get the option switched on, like new installs.
                    general.Property(g => g.AutoBeatmapEffect).HasDefaultValue(true).HasSentinel(true);
                    general.Property(g => g.EnableOneClickDownloads).HasDefaultValue(true).HasSentinel(true);
                    general.Property(g => g.WarnAboutDuplicates).HasDefaultValue(true).HasSentinel(true);
                    general.Property(g => g.MinLightsPerMinute).HasDefaultValue(GeneralConfig.DefaultMinLightsPerMinute)
                        .HasSentinel(GeneralConfig.DefaultMinLightsPerMinute);
                });
                settings.Navigation(s => s.General).IsRequired();
                settings.OwnsOne(s => s.Audio, audio =>
                {
                    audio.Property(a => a.CaptureDeviceId).IsRequired(false);
                    audio.Property(a => a.LookAheadSeconds).HasDefaultValue(AudioConfig.DefaultLookAheadSeconds)
                        .HasSentinel(AudioConfig.DefaultLookAheadSeconds);
                });
                settings.Navigation(s => s.Audio).IsRequired();
            });

            model.Entity<BaseDevice>(device =>
            {
                device.ToTable("Devices");
                device.HasKey(d => d.ID);
                // Own shadow name: BaseDevice.DeviceType is a read-only property with the same meaning.
                device.HasDiscriminator<string>("Discriminator")
                    .HasValue<WledDevice>("WLED");
                device.Property<string>("Discriminator").HasColumnName("DeviceType");
                device.Property(d => d.DeviceEffect).HasConversion(EffectJson.Converter, EffectJson.Comparer).IsRequired(false);
                device.Property(d => d.Name).IsRequired(false);
                device.Ignore(d => d.CurrentRefreshRate);
                device.Ignore(d => d.LEDs);
                device.Ignore(d => d.FixtureMappings); // stored in FixtureMappings with DeviceId and Environment
                device.HasMany(d => d.Segments)
                    .WithOne()
                    .HasForeignKey(DeviceIdColumn)
                    .IsRequired()
                    .OnDelete(DeleteBehavior.Cascade);
            });

            model.Entity<Segment>(segment =>
            {
                segment.ToTable("Segments");
                segment.HasKey(s => s.Id);
                segment.Property(s => s.Id).ValueGeneratedNever();
                segment.Property<int>(PositionColumn);
                segment.Property(s => s.Effect).HasConversion(EffectJson.Converter, EffectJson.Comparer).IsRequired(false);
                segment.Ignore(s => s.EffectInstance);
            });

            model.Entity<BaseFixtureMapping>(mapping =>
            {
                mapping.ToTable("FixtureMappings");
                mapping.HasKey(m => m.Id);
                mapping.Property(m => m.Id).ValueGeneratedNever();
                mapping.HasDiscriminator<string>("MappingType")
                    .HasValue<StaticFixtureMapping>("Static")
                    .HasValue<LaserFixtureMapping>("Laser")
                    .HasValue<RingFixtureMapping>("Ring");
                mapping.Property<string>(DeviceIdColumn).IsRequired();
                mapping.Property<string>(EnvironmentColumn).IsRequired();
                mapping.Property<int>(PositionColumn);
                mapping.HasOne<BaseDevice>()
                    .WithMany()
                    .HasForeignKey(DeviceIdColumn)
                    .OnDelete(DeleteBehavior.Cascade);
                mapping.HasIndex(DeviceIdColumn, EnvironmentColumn);
                mapping.Property(m => m.beatmapEventType).HasColumnName("BeatmapEventType");
                // SegmentId is a soft link: a mapping keeps its last range when the segment is deleted.
                mapping.Ignore(m => m.Range);
            });
            model.Entity<RingFixtureMapping>().Property(m => m.KickDirection).HasConversion<string>();

            model.Entity<EffectPresets.Preset>(preset =>
            {
                preset.ToTable("EffectPresets");
                preset.HasKey(p => p.Id);
                preset.Property(p => p.Id).ValueGeneratedNever();
                preset.Property(p => p.EffectType).IsRequired();
                preset.Property(p => p.Name).IsRequired(false);
                preset.Property(p => p.JsonData).IsRequired(false);
                preset.HasIndex(p => p.EffectType);
            });

            model.Entity<StoredBeatmapMetadata>(metadata =>
            {
                metadata.ToTable("BeatmapMetadata");
                metadata.HasKey(m => m.Key);
            });

            model.Entity<BeatmapHash>(hash =>
            {
                hash.ToTable("BeatmapHashes");
                hash.HasKey(h => h.Key);
            });

            model.Entity<StoredBeatmap>(map =>
            {
                map.ToTable("Beatmaps");
                map.HasKey(m => m.Path);
            });

            // Read by the training scripts, so the enums are stored by name.
            model.Entity<TrainingMap>(map =>
            {
                map.ToTable("TrainingMaps");
                map.HasKey(m => m.Folder);
                map.Property(m => m.Choice).HasConversion<string>();
                map.Property(m => m.MarkersFrom).HasConversion<string>();
                map.Property(m => m.ChangedAt).HasConversion(LocalDate);
                map.HasMany(m => m.Markers).WithOne().HasForeignKey("Folder").IsRequired().OnDelete(DeleteBehavior.Cascade);
            });
            model.Entity<TrainingMarker>(marker =>
            {
                marker.ToTable("TrainingMarkers");
                marker.HasKey(m => m.Id);
                marker.Property(m => m.Id).ValueGeneratedNever();
                marker.Property(m => m.Kind).HasConversion<string>();
            });
        }
    }

    /// <summary>JSON column format of effect configurations (same format the config.json used).</summary>
    public static class EffectJson
    {
        private static readonly JsonSerializerSettings settings = new()
        {
            TypeNameHandling = TypeNameHandling.Objects
        };

        public static string? Serialize(IEffectConfig? effect) =>
            effect is null ? null : JsonConvert.SerializeObject(effect, typeof(IEffectConfig), settings);

        public static IEffectConfig? Deserialize(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;
            try
            {
                return JsonConvert.DeserializeObject<IEffectConfig>(json, settings);
            }
            catch (Exception ex)
            {
                // An effect type that no longer exists must not prevent the device from loading.
                Console.WriteLine("Error loading effect: " + ex.Message);
                return null;
            }
        }

        public static readonly Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<IEffectConfig?, string?> Converter =
            new(effect => Serialize(effect), json => Deserialize(json));

        // Effects are mutable objects edited in place; compare by reference (saving always writes the full graph).
        public static readonly ValueComparer<IEffectConfig?> Comparer =
            new((a, b) => ReferenceEquals(a, b), effect => effect == null ? 0 : effect.GetHashCode(), effect => effect);
    }

    /// <summary>Lets the dotnet-ef tool create the context (migrations) without starting the app.</summary>
    public class BeatLedDbContextDesignTimeFactory : IDesignTimeDbContextFactory<BeatLedDbContext>
    {
        public BeatLedDbContext CreateDbContext(string[] args)
        {
            var options = new DbContextOptionsBuilder<BeatLedDbContext>();
            BeatLedDbContext.Configure(options);
            return new BeatLedDbContext(options.Options);
        }
    }
}
