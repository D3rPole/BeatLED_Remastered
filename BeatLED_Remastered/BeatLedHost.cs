using BeatLED_Remastered.Components.Elements.BeatmapPage;
using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Data;
using BeatLED_Remastered.Services;
using Microsoft.EntityFrameworkCore;

namespace BeatLED_Remastered
{
    /// <summary>What every app of the solution needs that works with BeatLED's maps, devices and database.</summary>
    public static class BeatLedHost
    {
        public static IServiceCollection AddBeatLed(this IServiceCollection services)
        {
            // Configuration database (SQLite in AppData); every use creates its own short-lived context.
            services.AddDbContextFactory<BeatLedDbContext>(BeatLedDbContext.Configure);
            services.AddSingleton<EffectPresets>();
            services.AddSingleton<DeviceService>();
            services.AddSingleton<ConfigService>();
            services.AddSingleton<EffectService>();
            services.AddSingleton<BeatSaverService>();
            services.AddSingleton<BeatmapDownloadQueue>();
            services.AddSingleton<AudioCaptureService>();
            services.AddSingleton<BpmService>();
            services.AddSingleton<EnergyService>();
            services.AddSingleton<MusicDetector>();
            services.AddSingleton<LightshowService>();
            services.AddSingleton<BeatmapPlayer.Beatsaber.BeatmapPlayer>();
            services.AddSingleton<BeatmapMetadataCache>();
            services.AddSingleton<BeatmapHashCache>();
            services.AddSingleton<BeatmapLibraryStore>();
            services.AddSingleton<BeatmapService>();
            services.AddSingleton<BeatmapFinder>();
            return services;
        }

        /// <summary>Call it once before anything else is used: effects find their services through <see cref="Program.Services"/>.</summary>
        public static void InitializeBeatLed(this IServiceProvider services)
        {
            Program.Services = services;

            // Create or upgrade the database schema, then take over the old JSON files once.
            Directory.CreateDirectory(ConfigService.AppDataFolder);
            var dbFactory = services.GetRequiredService<IDbContextFactory<BeatLedDbContext>>();
            using (var db = dbFactory.CreateDbContext())
                db.Database.Migrate();
            LegacyJsonImport.Run(dbFactory, services.GetRequiredService<ConfigService>(), services.GetRequiredService<ILogger<Program>>());
        }

        /// <summary>The pictures for <see cref="BeatmapCover"/>.</summary>
        public static void MapBeatmapCovers(this IEndpointRouteBuilder app) =>
            app.MapGet(BeatmapCover.Endpoint, (string map, BeatmapService beatmaps, BeatmapFinder finder, HttpContext context) =>
            {
                // Only covers of known maps, or any file on the computer could be read here.
                if ((beatmaps.FindCover(map) ?? finder.FindCover(map)) is not { } path || !File.Exists(path))
                    return Results.NotFound();
                context.Response.Headers.CacheControl = "private, max-age=3600";
                return Results.File(path, path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg");
            });
    }
}
