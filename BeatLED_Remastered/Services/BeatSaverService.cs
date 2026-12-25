using BeatLED.Beatsaber;
using BeatLED_Remastered.Configuration;
using BeatSaverSharp;
using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Text.Json;

namespace BeatLED_Remastered.Services;

public readonly record struct BeatmapDownloadProgress(long DownloadedBytes, long? TotalBytes, double BytesPerSecond);

public class BeatSaverService
{
    private readonly ConfigService configService;
    private readonly BeatSaver beatSaver;
    private readonly BeatmapService beatmapService;
    private readonly HttpClient downloadClient;
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(30);

    /// <param name="downloadHandler">Replaces the network for map downloads in tests.</param>
    public BeatSaverService(ConfigService configService, BeatmapService beatmapService, HttpMessageHandler? downloadHandler = null)
    {
        downloadClient = downloadHandler is null ? new HttpClient() : new HttpClient(downloadHandler);
        downloadClient.Timeout = Timeout.InfiniteTimeSpan; // see StallTimeout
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

    /// <summary>Looks a map up by its BeatSaver id, or by its hash if it has the length of one. Null if BeatSaver does not have it.</summary>
    public async Task<BeatSaverSharp.Models.Beatmap?> FindBeatmapAsync(string keyOrHash, CancellationToken ct = default) =>
        keyOrHash.Length == 40
            ? await beatSaver.BeatmapByHash(keyOrHash.ToLowerInvariant(), ct)
            : await beatSaver.Beatmap(keyOrHash.ToLowerInvariant(), ct);

    /// <summary>
    /// Downloads one version of a map into the library. Only for <see cref="BeatmapDownloadQueue"/>: everything else
    /// adds to the queue, so that every download is shown there.
    /// </summary>
    /// <returns>False if there is no file for this version.</returns>
    internal async Task<bool> DownloadBeatmapAsync(string key, string name, string hash, Action<BeatmapDownloadProgress> progress, CancellationToken ct)
    {
        // Read on every download, so a beatmap folder changed in Settings applies without a restart.
        string beatmapDirectory = configService.GetSettings().General.BeatmapDirectory;
        if (string.IsNullOrWhiteSpace(beatmapDirectory))
            throw new InvalidOperationException("Set a beatmap directory in the settings first.");

        string downloadsDirectory = Path.Combine(beatmapDirectory, "downloads");
        Directory.CreateDirectory(downloadsDirectory);
        string destinationDir = Path.Combine(downloadsDirectory, CreateSafeFolderName(key, name));
        string tempZipPath = Path.Combine(downloadsDirectory, $"{Guid.NewGuid():N}.zip");
        try
        {
            // Cancels when nothing arrives for a while, so a dead connection does not block the queue.
            using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
            stall.CancelAfter(StallTimeout);
            try
            {
                using var response = await downloadClient.GetAsync($"https://r2cdn.beatsaver.com/{hash.ToLowerInvariant()}.zip", HttpCompletionOption.ResponseHeadersRead, stall.Token);
                if (response.StatusCode == HttpStatusCode.NotFound)
                    return false;
                response.EnsureSuccessStatusCode();

                long? totalBytes = response.Content.Headers.ContentLength;
                await using var sourceStream = await response.Content.ReadAsStreamAsync(stall.Token);
                await using var fileStream = new FileStream(tempZipPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);

                byte[] buffer = new byte[81920];
                long totalRead = 0;
                int bytesRead;
                var timer = Stopwatch.StartNew();
                while ((bytesRead = await sourceStream.ReadAsync(buffer, stall.Token)) > 0)
                {
                    stall.CancelAfter(StallTimeout);
                    await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
                    totalRead += bytesRead;
                    progress(new BeatmapDownloadProgress(totalRead, totalBytes, totalRead / Math.Max(timer.Elapsed.TotalSeconds, 0.001)));
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new TimeoutException("BeatSaver stopped sending data.");
            }

            await beatmapService.LoadMap(destinationDir, async () =>
            {
                // Not canceled half way, that would leave a broken map.
                Directory.CreateDirectory(destinationDir);
                await ZipFile.ExtractToDirectoryAsync(tempZipPath, destinationDir, overwriteFiles: true);
                Directory.SetCreationTimeUtc(destinationDir, DateTime.UtcNow);
            }, ct);
            return true;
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
