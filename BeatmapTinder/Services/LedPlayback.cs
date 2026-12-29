using BeatLED_Remastered.Components.Pages;
using BeatLED_Remastered.Effects.Beatmap;
using BeatLED_Remastered.Services;
using NAudio.CoreAudioApi;
using System.Diagnostics;

namespace BeatmapTinder.Services;

/// <summary>
/// Shows the playing map on all devices, whatever effects are chosen in BeatLED, and nothing while no map plays.
/// Nothing of it is saved.
/// </summary>
public sealed class LedPlayback : IDisposable
{
    private readonly BeatmapService beatmaps;
    private readonly DeviceService devices;
    private readonly ConfigService config;
    private readonly ILogger<LedPlayback> logger;
    private readonly SemaphoreSlim gate = new(1, 1);

    public LedPlayback(BeatmapService beatmaps, DeviceService devices, ConfigService config, BeatmapPlayer.Beatsaber.BeatmapPlayer player, ILogger<LedPlayback> logger)
    {
        this.beatmaps = beatmaps;
        this.devices = devices;
        this.config = config;
        this.logger = logger;
        player.SelectOutputDevice = GetOutputDevice;
        beatmaps.OnBeatmapStartedPlaying += Update;
        beatmaps.OnBeatmapStoppedPlaying += Update;
        beatmaps.OnBeatmapPauseChanged += PauseChanged;
    }

    /// <summary>BeatLED sends to the same LEDs while its effects run.</summary>
    public static bool IsBeatLedRunning()
    {
        var processes = Process.GetProcessesByName("BeatLED_Remastered");
        foreach (var process in processes)
            process.Dispose();
        return processes.Length > 0;
    }

    private void Update() => SetRunning(beatmaps.CurrentBeatmap is not null);

    private void PauseChanged(bool paused) => SetRunning(!paused);

    // The player raises its events on different threads, so they are handled one at a time.
    private async void SetRunning(bool run)
    {
        await gate.WaitAsync();
        try
        {
            if (run == devices.IsRunning)
                return;
            if (!run)
            {
                devices.StopLoops();
                return;
            }
            foreach (var device in await devices.GetDevices())
            {
                device.DeviceEffect = null;
                foreach (var segment in device.Segments ?? [])
                    segment.Effect = null!;
            }
            Home.globalEffect ??= new BeatmapEffect();
            await devices.StartLoops();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "The LEDs could not be switched.");
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// With look-ahead the default device of Windows is usually a virtual cable. Only BeatLED plays its sound on the
    /// speakers, and later, so the song has to go to the speakers directly.
    /// </summary>
    private string? GetOutputDevice()
    {
        try
        {
            var audio = config.GetSettings().Audio;
            if (!audio.LookAhead || string.IsNullOrEmpty(audio.CableDeviceId))
                return null;
            using var enumerator = new MMDeviceEnumerator();
            using var cable = enumerator.GetDevice(audio.CableDeviceId);
            using var standard = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            return VirtualCable.IsSameDevice(standard, cable) ? audio.PlaybackDeviceId ?? audio.CaptureDeviceId : null;
        }
        catch (Exception ex)
        {
            logger.LogWarning("The speakers could not be found, so the default device is used: {Reason}", ex.Message);
            return null;
        }
    }

    public void Dispose()
    {
        beatmaps.OnBeatmapStartedPlaying -= Update;
        beatmaps.OnBeatmapStoppedPlaying -= Update;
        beatmaps.OnBeatmapPauseChanged -= PauseChanged;
    }
}
