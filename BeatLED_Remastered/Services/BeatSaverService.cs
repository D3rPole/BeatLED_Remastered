using BeatSaverSharp;
using System.Reflection;

namespace BeatLED_Remastered.Services;

public class BeatSaverService
{
    private readonly BeatSaver beatSaver;
    public BeatSaverService()
    {
        var beatsaveroptions = new BeatSaverOptions("BeatLED_Remastered", Program.Version);
        beatSaver = new BeatSaver(beatsaveroptions);
    }

    public async Task<BeatSaverSharp.Models.Pages.Page?> GetLatest()
    {
        BeatSaverSharp.Models.Beatmap beatmap;
        return await beatSaver.LatestBeatmaps();
    }
}
