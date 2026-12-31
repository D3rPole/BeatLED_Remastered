using BeatLED_Remastered.Components;
using BeatLED_Remastered.Services;
using Microsoft.EntityFrameworkCore;
using MudBlazor.Extensions;
using MudBlazor.Services;
using System.Diagnostics;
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
        public static IServiceProvider Services { get; internal set; }

        /// <summary>Used if nothing else sets one, for example when the exe is started directly. Same as in launchSettings.json.</summary>
        private const string DefaultUrl = "http://localhost:5178";

        public static async Task Main(string[] args)
        {
            try
            {
                await RunAsync(args);
            }
            // There is no console, so the user would not notice that BeatLED did not start.
            catch (Exception ex) when (ex is not HostAbortedException && !EF.IsDesignTime && !Debugger.IsAttached)
            {
                System.Windows.Forms.MessageBox.Show($"BeatLED had to stop:\n\n{ex.Message}", "BeatLED",
                    System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Error);
                Environment.ExitCode = 1;
            }
        }

        private static async Task RunAsync(string[] args)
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

            bool inBackground = startupProtocolUri is null && !EF.IsDesignTime;
            using var instance = inBackground ? SingleInstance.TryStart() : null;
            if (inBackground && instance is null)
                return;

            // Shortcuts and links may start BeatLED in any folder, but its files are looked up in the current one.
            if (!Directory.Exists("Environments"))
                Directory.SetCurrentDirectory(AppContext.BaseDirectory);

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

            builder.Services.AddBeatLed();
            builder.Services.AddSingleton(sp => new OneClickProtocolService(
                sp.GetRequiredService<BeatSaverService>(),
                sp.GetRequiredService<BeatmapDownloadQueue>(),
                sp.GetRequiredService<BeatmapService>(),
                sp.GetRequiredService<ConfigService>(),
                sp.GetRequiredService<ILogger<OneClickProtocolService>>(),
                startupProtocolUri));
            builder.Services.AddHostedService<OneClickProtocolService>(sp => sp.GetRequiredService<OneClickProtocolService>());
            builder.Services.AddSingleton<BeatmapAutoEffectService>();
            builder.Services.AddSingleton<LookAheadControl>();
            builder.Services.AddScoped<EffectSelectionStorage>();
            builder.WebHost.UseStaticWebAssets();
            if (string.IsNullOrEmpty(builder.WebHost.GetSetting(WebHostDefaults.ServerUrlsKey)))
                builder.WebHost.UseUrls(DefaultUrl);

            builder.Services.AddServerSideBlazor(options =>
            {
                options.DetailedErrors = true;
            });

            await using var app = builder.Build();
            app.Services.InitializeBeatLed();
            // Created now so it follows playback from the start, not only once a page needs it.
            app.Services.GetRequiredService<BeatmapAutoEffectService>();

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
            app.MapBeatmapCovers();
            app.MapRazorComponents<App>()
                .AddInteractiveServerRenderMode();

            if (startupProtocolUri is null)
            {
                await app.StartAsync();
                var quit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                using (var trayIcon = new TrayIcon(GetPortalUrl(app.Urls), () => quit.TrySetResult()))
                {
                    instance?.OnStartedAgain(trayIcon.OpenPortal);
                    await Task.WhenAny(quit.Task, app.WaitForShutdownAsync());
                }
                // While pages are open the server waits up to 30 seconds for them. Nobody wants to wait for that after clicking Quit.
                var stopped = Task.Run(() => app.StopAsync());
                if (await Task.WhenAny(stopped, Task.Delay(TimeSpan.FromSeconds(2))) != stopped)
                {
                    app.Services.GetRequiredService<BeatmapDownloadQueue>().Dispose();
                    beatmapPlayer.Dispose();
                    app.Services.GetRequiredService<DeviceService>().Dispose();
                    AudioCaptureService.Instance?.Dispose();
                    Environment.Exit(0);
                }
                await stopped;
            }
            else
            {
                await app.StartAsync();
                var protocolService = app.Services.GetRequiredService<OneClickProtocolService>();
                await protocolService.StartupRequestCompleted;
                await app.StopAsync();
            }

        }

        /// <summary>The address for the browser on this computer: without https if possible, and never one like 0.0.0.0.</summary>
        private static string GetPortalUrl(ICollection<string> urls)
        {
            string url = urls.FirstOrDefault(url => url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) ?? urls.FirstOrDefault() ?? DefaultUrl;
            var address = BindingAddress.Parse(url);
            string host = address.Host is "0.0.0.0" or "[::]" or "*" or "+" ? "localhost" : address.Host;
            return $"{address.Scheme}://{host}:{address.Port}";
        }
    }
}
