using BeatLED_Remastered.Configuration;
using BeatLED_Remastered.Lighting;
using BeatmapPlayer.Beatsaber;
using Newtonsoft.Json;
using Nextended.Core.Extensions;
using System.Diagnostics;
using System.Globalization;

namespace BeatLED_Remastered.Services;

public class BeatmapService : IDisposable
{
    private readonly BeatmapPlayer.Beatsaber.BeatmapPlayer beatmapPlayer;
    private readonly ConfigService configService;
    private readonly ILogger<BeatmapService> logger;

    #region Events

    public event Action OnDirectoryChanged;
    public event Action<BeatmapEventArgs> OnBeatmapEvent;
    public event Action OnRefreshStart;
    public event Action OnRefreshProgress;
    public event Action OnRefreshStop;
    public event Action OnBeatmapStartedPlaying;
    public event Action OnBeatmapStoppedPlaying;
    /// <summary>Playback paused (true) or resumed (false) through <see cref="PauseBeatmap"/>.</summary>
    public event Action<bool>? OnBeatmapPauseChanged;

    #endregion // Events

    #region Navigation

    public BeatmapList? CurrentList { get; private set; }
    public BeatmapList? MainDirectory { get; private set; }
    public BeatmapList? DisplayedList { get; private set; }
    public bool Refreshing { get; private set; }
    private int loadedBeatmaps;
    public int LoadedBeatmaps => Volatile.Read(ref loadedBeatmaps);
    public int TotalBeatmaps { get; private set; }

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

    public BeatmapService(BeatmapPlayer.Beatsaber.BeatmapPlayer beatmapPlayer, ConfigService configService, ILogger<BeatmapService> logger)
    {
        this.logger = logger;
        this.beatmapPlayer = beatmapPlayer;
        this.configService = configService;
        beatmapPlayer.OnBeatmapEvent += BeatmapPlayer_OnBeatmapEvent;
        beatmapPlayer.OnBeatmapStartedPlaying += BeatmapPlayer_OnBeatmapStartedPlaying;
        beatmapPlayer.OnBeatmapStoppedPlaying += BeatmapPlayer_OnBeatmapStoppedPlaying;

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

    /// <summary>
    /// Ring rotation events seen since the app started. Ring rotation is global (not tied to
    /// one fixture), so ring mappings compare this counter to know when to kick.
    /// </summary>
    public int RingRotationCount => ringRotationCount;
    private int ringRotationCount;

    /// <summary>Direction of the last ring rotation event when the map sets one (0 or 1).</summary>
    public int? LastRingDirection { get; private set; }

    private void BeatmapPlayer_OnBeatmapEvent(BeatmapEventArgs args)
    {
        args.BeatmapLightEvent.WriteToConsole();
        if (args.BeatmapLightEvent.Type == BeatmapEventType.RingRotation)
        {
            LastRingDirection = args.BeatmapLightEvent.RingDirection;
            Interlocked.Increment(ref ringRotationCount);
        }
        if (Scene is null)
            return;
        foreach (var fixture in Scene)
        {
            fixture.ApplyEvent(args.BeatmapLightEvent);
        }
    }

    private void BeatmapPlayer_OnBeatmapStartedPlaying()
    {
        OnBeatmapStartedPlaying?.Invoke();
    }

    private void BeatmapPlayer_OnBeatmapStoppedPlaying()
    {
        OnBeatmapStoppedPlaying?.Invoke();
    }

    public void Dispose()
    {
        beatmapPlayer.OnBeatmapEvent -= BeatmapPlayer_OnBeatmapEvent;
        beatmapPlayer.OnBeatmapStartedPlaying -= BeatmapPlayer_OnBeatmapStartedPlaying;
        beatmapPlayer.OnBeatmapStoppedPlaying -= BeatmapPlayer_OnBeatmapStoppedPlaying;
        beatmapPlayer.OnBeatmapReachedEnd -= BeatmapPlayer_OnBeatmapReachedEnd;
    }

    public void OpenMainDirectory()
    {
        CurrentList = MainDirectory;
        DisplayedList = CurrentList;
        OnDirectoryChanged?.Invoke();
    }

    public async Task<bool> LoadMap(string mapDirectory)
    {
        if (MainDirectory is null)
            return false;

        return await MainDirectory.LoadMap(mapDirectory);
    }

    public async Task RefreshBeatmaps()
    {
        Stopwatch sw = new();
        sw.Start();
        Refreshing = true;
        Interlocked.Exchange(ref loadedBeatmaps, 0);
        TotalBeatmaps = 0;
        OnRefreshStart?.Invoke();
        CurrentList = MainDirectory;
        try
        {
            var config = this.configService.GetSettings();
            if (!Directory.Exists(config.General.BeatmapDirectory))
                return;
            MainDirectory = new BeatmapList(config.General.BeatmapDirectory);
            TotalBeatmaps = MainDirectory.CountBeatmaps();
            OnRefreshProgress?.Invoke();
            await MainDirectory.PopulateDirectory(ReportBeatmapProcessed);
            if (MainDirectory is null)
                return;
            CurrentList = MainDirectory;
            OnDirectoryChanged?.Invoke();
        }
        finally
        {
            logger.LogInformation($"{nameof(RefreshBeatmaps)} took {sw.ElapsedMilliseconds:F2} ms");
            Refreshing = false;
            sw.Stop();
            OnRefreshStop?.Invoke();
        }
    }

    private void ReportBeatmapProcessed()
    {
        int loaded = Interlocked.Increment(ref loadedBeatmaps);
        if (loaded % 10 == 0 || loaded == TotalBeatmaps)
            OnRefreshProgress?.Invoke();
    }

    public void FilterMaps(string search, string order)
    {
        if (CurrentList is null)
            return;

        var filteredItems = CurrentList.Items.Where(i =>
        {
            if (search is null || search == string.Empty)
                return true;
            string s = search.ToLower();
            bool filter = i.Name.ToLower().Contains(s);
            if (filter)
                return true;

            switch (i)
            {
                case BeatmapDirectoryItem beatmapDirectoryItem:
                    filter = beatmapDirectoryItem.BeatmapInfo.Artist.ToLower().Contains(s) || beatmapDirectoryItem.BeatmapInfo.Mapper.ToLower().Contains(s);
                    if (filter)
                        return true;
                    break;
            }
            return false;
        })
        .OrderBy(i =>
        {
            switch (order)
            {
                case "artist":
                    {
                        if (i is BeatmapDirectoryItem beatmapDirectoryItem)
                            return beatmapDirectoryItem.BeatmapInfo.Artist;
                        break;
                    }
                case "mapper":
                    {
                        if (i is BeatmapDirectoryItem beatmapDirectoryItem)
                            return beatmapDirectoryItem.BeatmapInfo.Mapper;
                        break;
                    }
                default:
                    {
                        return i.Name;
                    }

            }
            return "ZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZZ";
        })
        .ToList();

        DisplayedList = new BeatmapList(filteredItems, CurrentList.ParentList);
        OnDirectoryChanged?.Invoke();
    }

    public void InitializeScene(string Environment)
    {
        var environmentPath = Path.Combine("Environments", $"{Environment}.json");
        if (!File.Exists(environmentPath) && Environment != "DefaultEnvironment")
        {
            logger.LogWarning("Beatmap environment {Environment} was not found; falling back to DefaultEnvironment.", Environment);
            environmentPath = Path.Combine("Environments", "DefaultEnvironment.json");
        }

        if (!File.Exists(environmentPath))
        {
            logger.LogError("Unable to load beatmap environment {Environment}; no matching or default environment file exists.", Environment);
            Scene = new();
            return;
        }

        var json = File.ReadAllText(environmentPath);
        var beatmapScene = JsonConvert.DeserializeObject<List<Lighting.EnvironmentItem>>(json);
        if (beatmapScene is null)
        {
            logger.LogError("Unable to deserialize beatmap environment {Environment} from {EnvironmentPath}.", Environment, environmentPath);
            Scene = new();
            return;
        }

        Scene = beatmapScene.Select(item => item.ToFixture()).ToList();
        beatmapPlayer.OnBeatmapReachedEnd -= BeatmapPlayer_OnBeatmapReachedEnd;
        beatmapPlayer.OnBeatmapReachedEnd += BeatmapPlayer_OnBeatmapReachedEnd;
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
            if (CurrentList is null)
                return;
            CurrentList = new BeatmapList(playlistDirectoryItem.Playlist, CurrentList);
            DisplayedList = CurrentList;
            OnDirectoryChanged?.Invoke();
        }

        if (item is DirectoryDirectoryItem directoryItem)
        {
            CurrentList = directoryItem.Directory;
            DisplayedList = CurrentList;
            OnDirectoryChanged?.Invoke();
        }
    }

    public void NavigateBack()
    {
        if (CurrentList?.ParentList is null)
            return;

        CurrentList = CurrentList.ParentList;
        DisplayedList = CurrentList;
        OnDirectoryChanged?.Invoke();
    }

    public void PlayBeatmap(Difficulty beatmap)
    {
        InitializeScene(beatmap.BeatmapInfo.EnvironmentName);
        beatmapPlayer.Play(beatmap);
        loopActive = true;
        CurrentPlaylist = new();
        foreach (var item in DisplayedList.Items)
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
        InitializeScene(info.EnvironmentName);
        beatmapPlayer.Play(diff);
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
        InitializeScene(info.EnvironmentName);
        beatmapPlayer.Play(diff);
        /*loopActive = true;
        Task.Run(() =>
        {
            Loop();
        });*/
    }

    public void PauseBeatmap()
    {
        // Pause() toggles and the player changes state asynchronously, so decide from the state before.
        bool pausing = !beatmapPlayer.IsPaused;
        beatmapPlayer.Pause();
        OnBeatmapPauseChanged?.Invoke(pausing);
        if (pausing)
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
