using BeatLED_Remastered.Configuration;
using BeatSaverSharp;
using System.IO.Compression;

namespace BeatLED_Remastered.Services;

public class BeatSaverService
{
    private readonly ConfigService configService;
    private readonly BeatSaver beatSaver;
    private readonly BeatmapService beatmapService;
    public BeatSaverService(ConfigService configService, BeatmapService beatmapService)
    {
        this.configService = configService;
        this.beatmapService = beatmapService;

        var beatsaveroptions = new BeatSaverOptions("BeatLED_Remastered", Program.Version);
        beatSaver = new BeatSaver(beatsaveroptions);
    }

    public async Task<BeatSaverSharp.Models.Pages.Page?> GetLatest() => await beatSaver.LatestBeatmaps();

    public async Task<BeatSaverSharp.Models.Pages.Page?> GetPageAsync(SearchTextFilterOption filter, int page = 0) => await beatSaver.SearchBeatmaps(filter, page);

    public async Task DownloadBeatmap(BeatSaverSharp.Models.Beatmap beatmap, Func<float, BeatSaverSharp.Models.Beatmap, Task>? progress = null, CancellationToken ct = default)
    {
        string downloadLink = $"https://r2cdn.beatsaver.com/{beatmap.LatestVersion.Hash}.zip";
        // Read on every download, so a beatmap folder changed in Settings applies without a restart.
        var config = configService.GetSettings();
        string destinationDir = CleanPathName(Path.Combine(config.General.BeatmapDirectory, "downloads", $"{beatmap.ID} {beatmap.Name}"));
        string tempZipPath = CleanPathName(Path.Combine(config.General.BeatmapDirectory, "downloads", $"{beatmap.ID} {beatmap.Name}.zip"));
        try
        {

            HttpClient httpClient = new();
            using (var response = await httpClient.GetAsync(downloadLink, HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();
                long? totalBytes = response.Content.Headers.ContentLength;
                await using var sourceStream = await response.Content.ReadAsStreamAsync();
                await using var fileStream = new FileStream(tempZipPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);

                byte[] buffer = new byte[81920]; // 80 KB chunk
                long totalRead = 0;
                int bytesRead;

                while ((bytesRead = await sourceStream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
                    totalRead += bytesRead;

                    if (totalBytes.HasValue && totalBytes.Value > 0)
                    {
                        progress?.Invoke((float)totalRead / totalBytes.Value, beatmap);
                    }
                }
            }
            Directory.CreateDirectory(destinationDir);
            ZipFile.ExtractToDirectory(tempZipPath, destinationDir, overwriteFiles: true);
            await beatmapService.LoadMap(destinationDir);
            progress?.Invoke(1.0f, beatmap);
        }
        finally
        {
            if (File.Exists(tempZipPath))
                File.Delete(tempZipPath);
        }
    }

    public string CleanPathName(string fileName)
    {
        if (string.IsNullOrEmpty(fileName))
            return fileName;

        char[] invalidChars = Path.GetInvalidPathChars();

        return string.Concat(fileName.Where(c => !invalidChars.Contains(c)));
    }
}
