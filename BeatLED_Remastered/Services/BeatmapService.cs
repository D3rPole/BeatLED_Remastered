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
        var config = configService.GetConfig();
        if (!Directory.Exists(config.General.BeatmapDirectory))
            return;

        mainDirectory = new BeatmapDirectory(config.General.BeatmapDirectory);
    }
}
