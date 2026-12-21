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
        string downloadsDirectory = Path.Combine(config.General.BeatmapDirectory, "downloads");
        Directory.CreateDirectory(downloadsDirectory);
        string folderName = CreateSafeFolderName(beatmap.ID, beatmap.Name);
        string destinationDir = Path.Combine(downloadsDirectory, folderName);
        string tempZipPath = Path.Combine(downloadsDirectory, $"{Guid.NewGuid():N}.zip");
        try
        {
            using HttpClient httpClient = new();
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
            Directory.SetCreationTimeUtc(destinationDir, DateTime.UtcNow);
            await beatmapService.LoadMap(destinationDir);
            progress?.Invoke(1.0f, beatmap);
        }
        finally
        {
            if (File.Exists(tempZipPath))
                File.Delete(tempZipPath);
        }
    }

    private static string CreateSafeFolderName(string id, string name)
    {
        char[] invalidFileNameChars = Path.GetInvalidFileNameChars();
        string safeId = SanitizeFileNamePart(id, invalidFileNameChars);
        string safeName = SanitizeFileNamePart(name, invalidFileNameChars);
        const int maxNameLength = 120;
        if (safeName.Length > maxNameLength)
            safeName = safeName[..maxNameLength].TrimEnd(' ', '.');

        if (string.IsNullOrEmpty(safeName))
            safeName = "Beatmap";
        if (string.IsNullOrEmpty(safeId))
            safeId = "map";

        return $"{safeId} {safeName}";
    }

    private static string SanitizeFileNamePart(string value, char[] invalidFileNameChars)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var safeName = new string(value
            .Select(character => char.IsControl(character) || invalidFileNameChars.Contains(character) ? '_' : character)
            .ToArray())
            .Trim()
            .TrimEnd('.');

        return safeName;
    }
}
