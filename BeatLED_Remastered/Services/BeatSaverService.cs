using BeatLED.Beatsaber;
using BeatLED_Remastered.Configuration;
using BeatSaverSharp;
using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;

namespace BeatLED_Remastered.Services;

public readonly record struct BeatmapDownloadProgress(long DownloadedBytes, long? TotalBytes, double BytesPerSecond);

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

    public async Task<BeatSaverSharp.Models.Pages.PlaylistPage?> SearchPlaylistsAsync(SearchTextPlaylistFilterOptions filter, int page = 0) => await beatSaver.SearchPlaylists(filter, page);

    public HashSet<int> GetDownloadedPlaylistIds()
    {
        string? beatmapDirectory = configService.GetSettings().General.BeatmapDirectory;
        if (string.IsNullOrWhiteSpace(beatmapDirectory))
            return [];

        string playlistDirectory = Path.Combine(beatmapDirectory, "playlists");
        if (!Directory.Exists(playlistDirectory))
            return [];

        return Directory.EnumerateFiles(playlistDirectory, "*.bplist")
            .Select(path => Path.GetFileName(path).Split(' ', 2)[0])
            .Select(id => int.TryParse(id, out int playlistId) ? playlistId : (int?)null)
            .Where(playlistId => playlistId.HasValue)
            .Select(playlistId => playlistId!.Value)
            .ToHashSet();
    }

    public async Task<string> DownloadPlaylistAsync(BeatSaverSharp.Models.Playlist playlist, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(playlist.DownloadURL, UriKind.Absolute, out var downloadUri))
        {
            if (!Uri.TryCreate(playlist.DownloadURL, UriKind.Relative, out var relativeDownloadUri))
                throw new InvalidOperationException($"BeatSaver playlist {playlist.ID} does not have a valid download URL.");

            downloadUri = new Uri(new Uri("https://api.beatsaver.com"), relativeDownloadUri);
        }
        else if (downloadUri.Scheme != Uri.UriSchemeHttps ||
                 !string.Equals(downloadUri.Host, "api.beatsaver.com", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"BeatSaver playlist {playlist.ID} has an unexpected download URL host.");
        }
        return await DownloadAndSavePlaylistAsync(downloadUri, playlist.ID, playlist.Name, ct);
    }

    public async Task<string> DownloadPlaylistByIdAsync(int playlistId, CancellationToken ct = default)
    {
        if (playlistId <= 0)
            throw new ArgumentOutOfRangeException(nameof(playlistId));

        var downloadUri = new Uri($"https://api.beatsaver.com/playlists/id/{playlistId}/download");
        return await DownloadAndSavePlaylistAsync(downloadUri, playlistId, "Playlist", ct);
    }

    private async Task<string> DownloadAndSavePlaylistAsync(Uri downloadUri, int playlistId, string fallbackName, CancellationToken ct)
    {
        using HttpClient httpClient = new();
        using var response = await httpClient.GetAsync(downloadUri, ct);
        response.EnsureSuccessStatusCode();
        byte[] playlistBytes = await response.Content.ReadAsByteArrayAsync(ct);
        var downloadedPlaylist = JsonSerializer.Deserialize<BeatmapPlaylist>(playlistBytes);
        if (downloadedPlaylist?.songs is null)
            throw new InvalidDataException($"BeatSaver playlist {playlistId} did not return a valid .bplist file.");

        string beatmapDirectory = configService.GetSettings().General.BeatmapDirectory;
        if (string.IsNullOrWhiteSpace(beatmapDirectory))
            throw new InvalidOperationException("Set a beatmap directory before downloading playlists.");

        string playlistDirectory = Path.Combine(beatmapDirectory, "playlists");
        Directory.CreateDirectory(playlistDirectory);
        string name = fallbackName == "Playlist" && !string.IsNullOrWhiteSpace(downloadedPlaylist.playlistTitle)
            ? downloadedPlaylist.playlistTitle
            : fallbackName;
        string safeName = SanitizeFileNamePart(name, Path.GetInvalidFileNameChars());
        if (string.IsNullOrWhiteSpace(safeName))
            safeName = "Playlist";
        string destinationPath = Path.Combine(playlistDirectory, $"{playlistId} {safeName}.bplist");
        string tempPath = Path.Combine(playlistDirectory, $"{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllBytesAsync(tempPath, playlistBytes, ct);
            File.Move(tempPath, destinationPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }

        return destinationPath;
    }

    public async Task<BeatSaverSharp.Models.Beatmap> GetBeatmapByKeyAsync(string key, CancellationToken ct = default) => await beatSaver.Beatmap(key, ct);

    public async Task<BeatSaverSharp.Models.Beatmap> GetBeatmapByHashAsync(string hash, CancellationToken ct = default) => await beatSaver.BeatmapByHash(hash, ct);

    public async Task DownloadBeatmap(BeatSaverSharp.Models.Beatmap beatmap, Func<float, BeatSaverSharp.Models.Beatmap, Task>? progress = null, CancellationToken ct = default, Func<BeatmapDownloadProgress, Task>? downloadProgress = null)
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
                var downloadTimer = Stopwatch.StartNew();

                while ((bytesRead = await sourceStream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
                    totalRead += bytesRead;
                    double bytesPerSecond = totalRead / Math.Max(downloadTimer.Elapsed.TotalSeconds, 0.001);
                    if (downloadProgress is not null)
                        await downloadProgress(new BeatmapDownloadProgress(totalRead, totalBytes, bytesPerSecond));

                    if (totalBytes is > 0 && progress is not null)
                        await progress((float)totalRead / totalBytes.Value, beatmap);
                }
                downloadTimer.Stop();
            }
            Directory.CreateDirectory(destinationDir);
            ZipFile.ExtractToDirectory(tempZipPath, destinationDir, overwriteFiles: true);
            Directory.SetCreationTimeUtc(destinationDir, DateTime.UtcNow);
            await beatmapService.LoadMap(destinationDir);
            if (progress is not null)
                await progress(1.0f, beatmap);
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
