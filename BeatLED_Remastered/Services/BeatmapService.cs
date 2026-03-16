using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Lighting;
using BeatmapPlayer.Beatsaber;
using Newtonsoft.Json;

namespace BeatLED_Remastered.Services;

public class BeatmapService
{
    private readonly BeatmapPlayer.Beatsaber.BeatmapPlayer beatmapPlayer;
    private readonly ConfigService configService;
    public Action OnDirectoryChanged { get; set; }
    public Action<BeatmapEventArgs> OnBeatmapEvent { get; set; }
    public BeatmapDirectory? CurrentDirectory { get; private set; }
    public BeatmapDirectory? mainDirectory { get; private set; }
    public string currentEnvironment => beatmapPlayer.CurrentBeatmap?.BeatmapInfo.EnvironmentName ?? "DefaultEnvironment";
    public List<string> Environments { get; set; }
    public bool Refreshing { get; private set; }

    public bool BeatmapActive => beatmapPlayer.IsActive;
    public bool IsPlaying => beatmapPlayer.IsPlaying;
    public bool IsPaused => beatmapPlayer.IsPaused;
    public double Position => beatmapPlayer.CurrentTime / (double)beatmapPlayer.Duration;
    public long CurrentTime => beatmapPlayer.CurrentTime;
    public long Duration => beatmapPlayer.Duration;

    public RGB Color0 => RGB.FromBeatSaberColor(beatmapPlayer.CurrentBeatmap.BeatmapInfo.Color0) ?? new();
    public RGB Color1 => RGB.FromBeatSaberColor(beatmapPlayer.CurrentBeatmap.BeatmapInfo.Color1) ?? new();
    public RGB White => new RGB(255, 255, 255);

    public List<BaseFixture> Scene { get; set; }

    private const int targetFPS = 60;
    private bool loopActive = false;

    public BeatmapService(BeatmapPlayer.Beatsaber.BeatmapPlayer beatmapPlayer, ConfigService configService)
    {
        this.beatmapPlayer = beatmapPlayer;
        this.configService = configService;
        beatmapPlayer.OnBeatmapEvent += (BeatmapEventArgs args) =>
        {
            if (Scene is null)
                return;
            foreach (var fixture in Scene)
            {
                fixture.ApplyEvent(args.BeatmapLightEvent);
            }
        };
        if (!Directory.Exists("Environments"))
        {
            Console.WriteLine("No existing Environments");
            return;
        }
        Environments = new();
        foreach (var file in Directory.EnumerateFiles("Environments"))
        {
            Environments.Add(Path.GetFileNameWithoutExtension(file));
        }
    }

    public async Task RefreshBeatmaps()
    {

        Refreshing = true;
        CurrentDirectory = mainDirectory;
        try
        {
            var config = this.configService.GetConfig();
            if (!Directory.Exists(config.General.BeatmapDirectory))
                return;
            mainDirectory = new BeatmapDirectory(config.General.BeatmapDirectory);
            if (mainDirectory is null)
                return;
            CurrentDirectory = mainDirectory;
            OnDirectoryChanged?.Invoke();
        }
        finally
        {
            Refreshing = false;
        }
    }

    public void InitializeScene(string Environment)
    {
        if (File.Exists($"Environments\\{Environment}.json"))
        {
            var json = File.ReadAllText($"Environments\\{Environment}.json");
            var beatmapScene = JsonConvert.DeserializeObject<List<Lighting.EnvironmentItem>>(json);
            if (beatmapScene is null)
                return;
            Scene = new();
            foreach (var item in beatmapScene)
            {
                Scene.Add(item.ToFixture());
            }
        }
    }

    public void NavigateTo(IDirectoryItem item)
    {
        if (item is BeatmapDirectoryItem)
            return;

        if (item is PlaylistDirectoryItem)
            return;

        if (item is DirectoryDirectoryItem directoryItem)
        {
            CurrentDirectory = directoryItem.Directory;
            OnDirectoryChanged?.Invoke();
        }
    }

    public void NavigateBack()
    {
        if (CurrentDirectory?.ParentDirectory is null)
            return;

        CurrentDirectory = CurrentDirectory.ParentDirectory;
        OnDirectoryChanged?.Invoke();
    }

    public void PlayBeatmap(Difficulty beatmap)
    {
        beatmapPlayer.Play(beatmap);
        InitializeScene(beatmap.BeatmapInfo.EnvironmentName);
        loopActive = true;
        Task.Run(() =>
        {
            Loop();
        });
    }

    public void PauseBeatmap()
    {
        beatmapPlayer.Pause();
        if (beatmapPlayer.IsPaused)
        {
            loopActive = false;
            return;
        }
        Task.Run(() =>
        {
            Loop();
        });
    }

    public void StopBeatmap()
    {
        beatmapPlayer.Stop();
        loopActive = false;
    }

    private void Loop()
    {
        while (loopActive)
        {
            RenderFixtures();
            Thread.Sleep(1000 / targetFPS);
        }
    }

    public void RenderFixtures()
    {
        foreach (var fixture in Scene)
        {
            fixture.Render();
        }
    }
}
