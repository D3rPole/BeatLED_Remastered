using BeatmapPlayer.Beatsaber;

namespace BeatLED_Remastered.Services;

public class BeatmapService
{
    private readonly BeatmapManager beatmapManager;
    private readonly ConfigService configService;
    public BeatmapDirectory? CurrentDirectory { get; private set; }
    public BeatmapDirectory? mainDirectory { get; private set; }

    public BeatmapService(BeatmapManager beatmapManager, ConfigService configService)
    {
        this.beatmapManager = beatmapManager;
        this.configService = configService;
        var config = this.configService.GetConfig();
        if (!Directory.Exists(config.General.BeatmapDirectory))
            return;

        mainDirectory = new BeatmapDirectory(config.General.BeatmapDirectory);
        CurrentDirectory = mainDirectory;
    }

    public void NavigateTo(IDirectoryItem item)
    {
        if (item is BeatmapDirectoryItem)
            return;

        if (item is PlaylistDirectoryItem)
            return;

        if (item is DirectoryDirectoryItem directoryItem)
        CurrentDirectory = directoryItem.Directory;
    }

    public void NavigateBack()
    {
        if (CurrentDirectory?.ParentDirectory is null)
            return;

        CurrentDirectory = CurrentDirectory.ParentDirectory;
    }
}
