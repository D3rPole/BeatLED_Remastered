using BeatLED_Remastered.Components;
using BeatLED_Remastered.Services;
using Blazor.Extensions.Canvas;
using MudBlazor.Services;

namespace BeatLED_Remastered
{
    public class Program
    {
        public static IServiceProvider Services { get; private set; }
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Add MudBlazor services
            builder.Services.AddMudServices();

            // Add services to the container.
            builder.Services.AddRazorComponents()
                .AddInteractiveServerComponents();

            builder.Services.AddSingleton<IDeviceService, DeviceService>();
            builder.Services.AddSingleton<IConfigService, ConfigService>();
            builder.Services.AddSingleton<IEffectServive, EffectService>();
            builder.Services.AddSingleton<IAudioCaptureService, AudioCaptureService>();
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
