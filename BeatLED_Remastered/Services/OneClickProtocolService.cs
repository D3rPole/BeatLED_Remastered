using BeatLED_Remastered.Configuration;
using Microsoft.Win32;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Channels;

namespace BeatLED_Remastered.Services;

public sealed class OneClickProtocolService : IHostedService, IDisposable
{
    private const string PipeName = "BeatLED_Remastered.OneClickDownloads";
    private const string RegistryDescription = "URL:BeatLED_Remastered one-click download";
    private static readonly Regex BeatmapUriPattern = new(@"^beatsaver://(?<key>[a-fA-F0-9]{1,64})/?$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex PlaylistUriPattern = new(@"^bsplaylist://playlist/https://api\.beatsaver\.com/playlists/id/(?<id>[0-9]+)/download(?:/[^/?#]+)?$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private readonly BeatSaverService beatSaverService;
    private readonly BeatmapService beatmapService;
    private readonly ConfigService configService;
    private readonly ILogger<OneClickProtocolService> logger;
    private readonly string? startupUri;
    private readonly Channel<QueuedOneClickRequest> requests = Channel.CreateUnbounded<QueuedOneClickRequest>();
    private readonly TaskCompletionSource startupRequestCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private CancellationTokenSource? stopping;
    private Task? listenerTask;
    private Task? workerTask;

    public OneClickProtocolService(
        BeatSaverService beatSaverService,
        BeatmapService beatmapService,
        ConfigService configService,
        ILogger<OneClickProtocolService> logger,
        string? startupUri = null)
    {
        this.beatSaverService = beatSaverService;
        this.beatmapService = beatmapService;
        this.configService = configService;
        this.logger = logger;
        this.startupUri = startupUri;
    }

    public Task StartupRequestCompleted => startupUri is null ? Task.CompletedTask : startupRequestCompleted.Task;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        RefreshProtocolRegistration();
        stopping = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        workerTask = ProcessRequestsAsync(stopping.Token);
        listenerTask = ListenForRequestsAsync(stopping.Token);

        if (startupUri is not null && TryParse(startupUri, out var request))
            requests.Writer.TryWrite(new QueuedOneClickRequest(request, IsStartupRequest: true));

        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (stopping is null)
            return;

        stopping.Cancel();
        requests.Writer.TryComplete();
        var tasks = new[] { listenerTask, workerTask }.Where(task => task is not null).Cast<Task>();
        await Task.WhenAll(tasks).WaitAsync(cancellationToken);
    }

    public void RefreshProtocolRegistration()
    {
        if (!OperatingSystem.IsWindows())
            return;

        try
        {
            if (configService.GetSettings().General.EnableOneClickDownloads)
                RegisterProtocolHandlers();
            else
                UnregisterProtocolHandlers();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or InvalidOperationException)
        {
            logger.LogError(ex, "Could not update the BeatSaver one-click protocol registrations.");
        }
    }

    public static bool TryParse(string value, out OneClickRequest request)
    {
        var mapMatch = BeatmapUriPattern.Match(value);
        if (mapMatch.Success)
        {
            request = new OneClickRequest(OneClickKind.Beatmap, mapMatch.Groups["key"].Value);
            return true;
        }

        var playlistMatch = PlaylistUriPattern.Match(value);
        if (playlistMatch.Success && int.TryParse(playlistMatch.Groups["id"].Value, out int playlistId) && playlistId > 0)
        {
            request = new OneClickRequest(OneClickKind.Playlist, playlistId.ToString());
            return true;
        }

        request = default;
        return false;
    }

    public static async Task<bool> TryForwardToRunningInstanceAsync(string uri, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(600, cancellationToken);
            await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true);
            await writer.WriteLineAsync(uri.AsMemory(), cancellationToken);
            await writer.FlushAsync(cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException)
        {
            return false;
        }
    }

    private async Task ListenForRequestsAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(
                    PipeName,
                    PipeDirection.In,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(cancellationToken);
                using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
                string? uri = await reader.ReadLineAsync(cancellationToken);
                if (uri is not null && TryParse(uri, out var request))
                    await requests.Writer.WriteAsync(new QueuedOneClickRequest(request, IsStartupRequest: false), cancellationToken);
                else if (uri is not null)
                    logger.LogWarning("Ignored an invalid one-click protocol link.");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (IOException ex)
            {
                logger.LogWarning(ex, "A one-click protocol request could not be received.");
            }
        }
    }

    private async Task ProcessRequestsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var queuedRequest in requests.Reader.ReadAllAsync(cancellationToken))
            {
                var request = queuedRequest.Request;
                try
                {
                    if (!configService.GetSettings().General.EnableOneClickDownloads)
                    {
                        logger.LogInformation("Ignored one-click download because the option is disabled.");
                        continue;
                    }

                    if (request.Kind == OneClickKind.Beatmap)
                    {
                        var beatmap = await beatSaverService.GetBeatmapByKeyAsync(request.Value, cancellationToken);
                        await beatSaverService.DownloadBeatmap(beatmap, ct: cancellationToken);
                        logger.LogInformation("Downloaded BeatSaver map {BeatmapKey} from a browser link.", request.Value);
                    }
                    else
                    {
                        int playlistId = int.Parse(request.Value);
                        string savedPath = await beatSaverService.DownloadPlaylistByIdAsync(playlistId, cancellationToken);
                        await beatmapService.RefreshBeatmaps();
                        logger.LogInformation("Downloaded BeatSaver playlist {PlaylistId} to {PlaylistPath} from a browser link.", playlistId, savedPath);
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Could not complete one-click download request for {RequestValue}.", request.Value);
                }
                finally
                {
                    if (queuedRequest.IsStartupRequest)
                        startupRequestCompleted.TrySetResult();
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    [SupportedOSPlatform("windows")]
    private void RegisterProtocolHandlers()
    {
        string command = GetProtocolCommand();
        RegisterProtocol("beatsaver", command);
        RegisterProtocol("bsplaylist", command);
    }

    [SupportedOSPlatform("windows")]
    private void UnregisterProtocolHandlers()
    {
        UnregisterProtocol("beatsaver");
        UnregisterProtocol("bsplaylist");
    }

    [SupportedOSPlatform("windows")]
    private static void RegisterProtocol(string scheme, string command)
    {
        using var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{scheme}");
        if (key is null)
            throw new InvalidOperationException($"Could not register the {scheme} protocol.");

        key.SetValue("", RegistryDescription);
        key.SetValue("URL Protocol", "");
        using var commandKey = key.CreateSubKey(@"shell\open\command");
        if (commandKey is null)
            throw new InvalidOperationException($"Could not register the {scheme} protocol command.");
        commandKey.SetValue("", command);
    }

    [SupportedOSPlatform("windows")]
    private static void UnregisterProtocol(string scheme)
    {
        using var key = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{scheme}", writable: false);
        if (!string.Equals(key?.GetValue("") as string, RegistryDescription, StringComparison.Ordinal))
            return;

        Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\{scheme}", throwOnMissingSubKey: false);
    }

    [SupportedOSPlatform("windows")]
    private static string GetProtocolCommand()
    {
        string processPath = Environment.ProcessPath
            ?? throw new InvalidOperationException("Could not determine the application executable for protocol registration.");
        string entryAssemblyPath = System.Reflection.Assembly.GetEntryAssembly()?.Location ?? string.Empty;
        string processArguments = string.Equals(Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase)
            ? $"\"{entryAssemblyPath}\" "
            : string.Empty;

        if (processArguments.Length > 0 && string.IsNullOrWhiteSpace(entryAssemblyPath))
            throw new InvalidOperationException("Could not determine the application assembly for protocol registration.");

        return $"\"{processPath}\" {processArguments}--protocol \"%1\"";
    }

    public void Dispose()
    {
        stopping?.Dispose();
    }
}

public enum OneClickKind
{
    Beatmap,
    Playlist
}

public readonly record struct OneClickRequest(OneClickKind Kind, string Value);

internal readonly record struct QueuedOneClickRequest(OneClickRequest Request, bool IsStartupRequest);
