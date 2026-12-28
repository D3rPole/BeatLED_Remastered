using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Data;
using Microsoft.EntityFrameworkCore;
using BeatLED_Remastered.Components;
using BeatLED_Remastered.Components.Elements.BeatmapPage;
using BeatLED_Remastered.Services;
using BeatmapPlayer.Beatsaber;
using MudBlazor.Extensions;
using MudBlazor.Services;
using System.Reflection;

namespace BeatLED_Remastered
{
    public class Program
    {
        public static Version Version
        {
            get
            {
                if (field is null)
                    field = Assembly.GetExecutingAssembly().GetName().Version;
                return field;
            }
        }
        public static IServiceProvider Services { get; private set; }
        public static async Task Main(string[] args)
        {
            string? startupProtocolUri = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (!string.Equals(args[i], "--protocol", StringComparison.Ordinal))
                    continue;

                if (i + 1 >= args.Length || !OneClickProtocolService.TryParse(args[i + 1], out _))
                    return;

                startupProtocolUri = args[i + 1];
                if (await OneClickProtocolService.TryForwardToRunningInstanceAsync(startupProtocolUri))
                    return;
                break;
            }

            if (!Directory.Exists(ConfigService.AppDataFolder))
                Directory.CreateDirectory(ConfigService.AppDataFolder);
            var builderArgs = args.Where((argument, index) =>
                !string.Equals(argument, "--protocol", StringComparison.Ordinal) &&
                (index == 0 || !string.Equals(args[index - 1], "--protocol", StringComparison.Ordinal)))
                .ToArray();
            var builder = WebApplication.CreateBuilder(builderArgs);

            // Add MudBlazor services
            builder.Services.AddMudServices();
            builder.Services.AddMudExtensions();

            // Add services to the container.
            builder.Services.AddRazorComponents()
                .AddInteractiveServerComponents();

            // Configuration database (SQLite in AppData); every use creates its own short-lived context.
            builder.Services.AddDbContextFactory<BeatLedDbContext>(BeatLedDbContext.Configure);
            builder.Services.AddSingleton<EffectPresets>();
            builder.Services.AddSingleton<DeviceService>();
            builder.Services.AddSingleton<ConfigService>();
            builder.Services.AddSingleton<EffectService>();
            builder.Services.AddSingleton<BeatSaverService>();
            builder.Services.AddSingleton<BeatmapDownloadQueue>();
            builder.Services.AddSingleton(sp => new OneClickProtocolService(
                sp.GetRequiredService<BeatSaverService>(),
                sp.GetRequiredService<BeatmapDownloadQueue>(),
                sp.GetRequiredService<BeatmapService>(),
                sp.GetRequiredService<ConfigService>(),
                sp.GetRequiredService<ILogger<OneClickProtocolService>>(),
                startupProtocolUri));
            builder.Services.AddHostedService<OneClickProtocolService>(sp => sp.GetRequiredService<OneClickProtocolService>());
            builder.Services.AddSingleton<AudioCaptureService>();
            builder.Services.AddSingleton<BpmService>();
            builder.Services.AddSingleton<EnergyService>();
            builder.Services.AddSingleton<MusicDetector>();
            builder.Services.AddSingleton<LightshowService>();
            builder.Services.AddSingleton<BeatmapPlayer.Beatsaber.BeatmapPlayer>();
            builder.Services.AddSingleton<BeatmapMetadataCache>();
            builder.Services.AddSingleton<BeatmapHashCache>();
            builder.Services.AddSingleton<BeatmapLibraryStore>();
            builder.Services.AddSingleton<BeatmapService>();
            builder.Services.AddSingleton<BeatmapAutoEffectService>();
            builder.Services.AddSingleton<LookAheadControl>();
            builder.Services.AddScoped<EffectSelectionStorage>();
            builder.WebHost.UseStaticWebAssets();

            builder.Services.AddServerSideBlazor(options =>
            {
                options.DetailedErrors = true;
            });

            await using var app = builder.Build();
            Services = app.Services;

            // Create or upgrade the database schema, then take over the old JSON files once.
            var dbFactory = app.Services.GetRequiredService<IDbContextFactory<BeatLedDbContext>>();
            using (var db = dbFactory.CreateDbContext())
                db.Database.Migrate();
            // Created now so it follows playback from the start, not only once a page needs it.
            app.Services.GetRequiredService<BeatmapAutoEffectService>();
            LegacyJsonImport.Run(dbFactory, app.Services.GetRequiredService<ConfigService>(), app.Services.GetRequiredService<ILogger<Program>>());

            var beatmapPlayer = app.Services.GetRequiredService<BeatmapPlayer.Beatsaber.BeatmapPlayer>();
            // Through the cable the song would be heard later than its lights are shown.
            beatmapPlayer.SelectOutputDevice = () => AudioCaptureService.Instance?.GetDirectOutputDevice();
            app.Services.GetRequiredService<LookAheadControl>();
            if (startupProtocolUri is null && app.Services.GetRequiredService<ConfigService>().GetSettings().Audio.LookAhead)
            {
                // Now and not once an effect needs it: until then nothing that plays into the cable is heard.
                try
                {
                    app.Services.GetRequiredService<AudioCaptureService>();
                }
                catch (Exception ex)
                {
                    app.Services.GetRequiredService<ILogger<Program>>().LogError(ex, "The audio capture could not be started.");
                }
            }

            // Configure the HTTP request pipeline.
            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Error");
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                app.UseHsts();
            }

            app.UseHttpsRedirection();

            app.UseAntiforgery();

            app.MapStaticAssets();
            app.MapGet(BeatmapCover.Endpoint, (string map, BeatmapService beatmaps, HttpContext context) =>
            {
                // Only covers of known maps, or any file on the computer could be read here.
                if (beatmaps.FindCover(map) is not { } path || !File.Exists(path))
                    return Results.NotFound();
                context.Response.Headers.CacheControl = "private, max-age=3600";
                return Results.File(path, path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg");
            });
            app.MapRazorComponents<App>()
                .AddInteractiveServerRenderMode();

            if (startupProtocolUri is null)
            {
                await app.RunAsync();
            }
            else
            {
                await app.StartAsync();
                var protocolService = app.Services.GetRequiredService<OneClickProtocolService>();
                await protocolService.StartupRequestCompleted;
                await app.StopAsync();
            }

        }
    }
}
