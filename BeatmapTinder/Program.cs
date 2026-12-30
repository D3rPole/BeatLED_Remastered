using BeatLED_Remastered;
using BeatmapTinder.Components;
using BeatmapTinder.Services;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddMudServices();
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddBeatLed();
builder.Services.AddSingleton<TrainingStore>();
builder.Services.AddSingleton<LedPlayback>();
builder.Services.AddSingleton<PartDetection>();
builder.Services.AddSingleton<SwipeFeed>();
builder.WebHost.UseStaticWebAssets();

await using var app = builder.Build();

// BeatLED looks for its environments in the current folder. Here they are next to the program.
Directory.SetCurrentDirectory(AppContext.BaseDirectory);
app.Services.InitializeBeatLed();
app.Services.GetRequiredService<LedPlayback>();

app.UseAntiforgery();
app.MapStaticAssets();
app.MapBeatmapCovers();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

await app.RunAsync();
