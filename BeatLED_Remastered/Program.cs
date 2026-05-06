using BeatLED_Remastered.Components;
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
        public static void Main(string[] args)
        {
            if (!Directory.Exists(ConfigService.AppDataFolder))
                Directory.CreateDirectory(ConfigService.AppDataFolder);
            var builder = WebApplication.CreateBuilder(args);

            // Add MudBlazor services
            builder.Services.AddMudServices();
            builder.Services.AddMudExtensions();

            // Add services to the container.
            builder.Services.AddRazorComponents()
                .AddInteractiveServerComponents();

            builder.Services.AddSingleton<DeviceService>();
            builder.Services.AddSingleton<ConfigService>();
            builder.Services.AddSingleton<EffectService>();
            builder.Services.AddSingleton<BeatSaverService>();
            builder.Services.AddSingleton<AudioCaptureService>();
            builder.Services.AddSingleton<BeatmapPlayer.Beatsaber.BeatmapPlayer>();
            builder.Services.AddSingleton<BeatmapService>();
            builder.WebHost.UseStaticWebAssets();

            builder.Services.AddServerSideBlazor(options =>
            {
                options.DetailedErrors = true;
            });

            var app = builder.Build();
            Services = app.Services;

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
            app.MapRazorComponents<App>()
                .AddInteractiveServerRenderMode();

            app.Run();

        }
    }
}
