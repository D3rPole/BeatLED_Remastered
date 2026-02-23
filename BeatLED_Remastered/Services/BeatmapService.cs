using BeatLED_Remastered.Configuration;
using BeatmapPlayer.Beatsaber;

namespace BeatLED_Remastered.Services;

public class BeatmapService
{
    private readonly BeatmapPlayer.Beatsaber.BeatmapPlayer beatmapPlayer;
    private readonly ConfigService configService;
    public Action OnDirectoryChanged { get; set; }
    public Action<BeatmapEventArgs> OnBeatmapEvent { get; set; }
    public BeatmapDirectory? CurrentDirectory { get; private set; }
    public BeatmapDirectory? mainDirectory { get; private set; }
    public bool Refreshing { get; private set; }

    public bool BeatmapActive => beatmapPlayer.IsActive;
    public bool IsPlaying => beatmapPlayer.IsPlaying;
    public bool IsPaused => beatmapPlayer.IsPaused;
    public double Position => beatmapPlayer.CurrentTime / (double)beatmapPlayer.Duration;
    public long CurrentTime => beatmapPlayer.CurrentTime;
    public long Duration => beatmapPlayer.Duration;

    public BeatmapService(BeatmapPlayer.Beatsaber.BeatmapPlayer beatmapPlayer, ConfigService configService)
    {
        this.beatmapPlayer = beatmapPlayer;
        this.configService = configService;
        beatmapPlayer.OnBeatmapEvent += OnBeatmapEvent;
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

    public void PlayBeatmap(Beatmap beatmap)
    {
        beatmapPlayer.Play(beatmap);
    }

    public void PauseBeatmap()
    {
        beatmapPlayer.Pause();
    }

    public void StopBeatmap()
    {
        beatmapPlayer.Stop();
    }
}
