using BeatLED_Remastered.Configuration;
using BeatmapPlayer.Beatsaber;

namespace BeatLED_Remastered.Services;

public class BeatmapService
{
    private readonly BeatmapManager beatmapManager;
    private readonly ConfigService configService;
    public Action OnDirectoryChanged { get; set; }
    public BeatmapDirectory? CurrentDirectory { get; private set; }
    public BeatmapDirectory? mainDirectory { get; private set; }
    public bool Refreshing { get; private set; }

    public bool BeatmapActive => beatmapManager.BeatmapPlayer.IsActive;
    public bool IsPlaying => beatmapManager.BeatmapPlayer.IsPlaying;
    public bool IsPaused => beatmapManager.BeatmapPlayer.IsPaused;
    public double Position => beatmapManager.BeatmapPlayer.CurrentTime / (double)beatmapManager.BeatmapPlayer.Duration;
    public long CurrentTime => beatmapManager.BeatmapPlayer.CurrentTime;
    public long Duration => beatmapManager.BeatmapPlayer.Duration;

    public BeatmapService(BeatmapManager beatmapManager, ConfigService configService)
    {
        this.beatmapManager = beatmapManager;
        this.configService = configService;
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
        beatmapManager.Play(beatmap);
    }

    public void PauseBeatmap()
    {
        beatmapManager.Pause();
    }

    public void StopBeatmap()
    {
        beatmapManager.Stop();
    }
}
