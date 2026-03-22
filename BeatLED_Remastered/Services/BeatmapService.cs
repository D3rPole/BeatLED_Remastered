using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Lighting;
using BeatmapPlayer.Beatsaber;
using Newtonsoft.Json;
using Nextended.Core.Extensions;

namespace BeatLED_Remastered.Services;

public class BeatmapService
{
    private readonly BeatmapPlayer.Beatsaber.BeatmapPlayer beatmapPlayer;
    private readonly ConfigService configService;

    #region Events

    public event Action OnDirectoryChanged;
    public event Action<BeatmapEventArgs> OnBeatmapEvent;
    public event Action OnBeatmapDirectoryLoadingChanged;

    #endregion // Events

    #region Navigation

    public BeatmapList? CurrentDirectory { get; private set; }
    public BeatmapList? MainDirectory { get; private set; }
    public bool Refreshing { get; private set; }

    #endregion Navigation

    #region PlayerStatus
    public BeatmapInfo? CurrentBeatmap => beatmapPlayer.CurrentBeatmap?.BeatmapInfo;
    public List<BeatmapInfo>? CurrentPlaylist { get; private set; }
    public bool BeatmapActive => beatmapPlayer.IsActive;
    public bool IsPlaying => beatmapPlayer.IsPlaying;
    public bool IsPaused => beatmapPlayer.IsPaused;
    public double Position
    {
        get
        {
            return beatmapPlayer.CurrentTime / (double)beatmapPlayer.Duration;
        }
        set
        {
            CurrentTime = (long)(value * beatmapPlayer.Duration);
        }
    }
    public long CurrentTime
    {
        get
        {
            return beatmapPlayer.CurrentTime;
        }
        set
        {
            beatmapPlayer?.CurrentTime = value;
        }
    }
    public long Duration => beatmapPlayer.Duration;
    // current playlist position
    private int index;

    #endregion // PlayerStatus

    #region Scene

    public RGB Color0 => RGB.FromBeatSaberColor(beatmapPlayer.CurrentBeatmap.BeatmapInfo.Color0) ?? new();
    public RGB Color1 => RGB.FromBeatSaberColor(beatmapPlayer.CurrentBeatmap.BeatmapInfo.Color1) ?? new();
    public RGB White => new RGB(255, 255, 255);
    public string currentEnvironment => beatmapPlayer.CurrentBeatmap?.BeatmapInfo.EnvironmentName ?? "DefaultEnvironment";
    public List<string> Environments { get; set; }

    #endregion Colors

    public List<BaseFixture> Scene { get; set; }

    private const int targetFPS = 60;
    private bool loopActive = false;

    public BeatmapService(BeatmapPlayer.Beatsaber.BeatmapPlayer beatmapPlayer, ConfigService configService)
    {
        this.beatmapPlayer = beatmapPlayer;
        this.configService = configService;
        beatmapPlayer.OnBeatmapEvent += (BeatmapEventArgs args) =>
        {
            args.BeatmapLightEvent.WriteToConsole();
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

    public void OpenMainDirectory()
    {
        CurrentDirectory = MainDirectory;
        OnDirectoryChanged?.Invoke();
    }

    public async Task RefreshBeatmaps()
    {

        Refreshing = true;
        OnBeatmapDirectoryLoadingChanged();
        CurrentDirectory = MainDirectory;
        try
        {
            var config = this.configService.GetConfig();
            if (!Directory.Exists(config.General.BeatmapDirectory))
                return;
            MainDirectory = new BeatmapList(config.General.BeatmapDirectory);
            await MainDirectory.PopulateDirectory();
            if (MainDirectory is null)
                return;
            CurrentDirectory = MainDirectory;
            OnDirectoryChanged?.Invoke();
        }
        finally
        {
            Refreshing = false;
            OnBeatmapDirectoryLoadingChanged();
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
            beatmapPlayer.OnBeatmapReachedEnd += BeatmapPlayer_OnBeatmapReachedEnd;
        }
    }

    private async void BeatmapPlayer_OnBeatmapReachedEnd()
    {
        await PlayNextBeatmap();
    }

    public void NavigateTo(IDirectoryItem item)
    {
        if (item is BeatmapDirectoryItem)
            return;

        if (item is PlaylistDirectoryItem playlistDirectoryItem)
        {
            if (CurrentDirectory is null)
                return;
            CurrentDirectory = new BeatmapList(playlistDirectoryItem.Playlist, CurrentDirectory);
            OnDirectoryChanged?.Invoke();
        }

        if (item is DirectoryDirectoryItem directoryItem)
        {
            CurrentDirectory = directoryItem.Directory;
            OnDirectoryChanged?.Invoke();
        }
    }

    public void NavigateBack()
    {
        if (CurrentDirectory?.ParentList is null)
            return;

        CurrentDirectory = CurrentDirectory.ParentList;
        OnDirectoryChanged?.Invoke();
    }

    public void PlayBeatmap(Difficulty beatmap)
    {
        beatmapPlayer.Play(beatmap);
        InitializeScene(beatmap.BeatmapInfo.EnvironmentName);
        loopActive = true;
        CurrentPlaylist = new();
        foreach (var item in CurrentDirectory.Items)
        {
            if (item is BeatmapDirectoryItem beatmapDirectoryItem)
            {
                CurrentPlaylist.Add(beatmapDirectoryItem.BeatmapInfo);
            }
        }
        index = CurrentPlaylist.FindIndex(i => beatmap.BeatmapInfo.Hash == i.Hash);
        Task.Run(() =>
        {
            Loop();
        });
    }

    public async Task PlayNextBeatmap()
    {
        //beatmapPlayer.Stop();
        if (CurrentPlaylist is null)
        {
            StopBeatmap();
            return;
        }
        index = (index + 1) % CurrentPlaylist.Count();
        var info = CurrentPlaylist[index];
        var diff = await info.Difficulties?[0].Parse();
        if (diff is null)
        {
            StopBeatmap();
            return;
        }
        beatmapPlayer.Play(diff);
        InitializeScene(info.EnvironmentName);
        //loopActive = true;
        //Task.Run(() =>
        //{
        //    Loop();
        //});
    }

    public async Task PlayPrevBeatmap()
    {
        if (CurrentPlaylist is null)
        {
            StopBeatmap();
            return;
        }
        index = (index - 1) % CurrentPlaylist.Count();
        var info = CurrentPlaylist[index];
        var diff = await info.Difficulties?[0].Parse();
        if (diff is null)
        {
            StopBeatmap();
            return;
        }
        beatmapPlayer.Play(diff);
        InitializeScene(info.EnvironmentName);
        /*loopActive = true;
        Task.Run(() =>
        {
            Loop();
        });*/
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
        CurrentPlaylist = null;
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
