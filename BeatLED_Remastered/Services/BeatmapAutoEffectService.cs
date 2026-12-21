using BeatLED_Remastered.Connectivity;
using BeatLED_Remastered.Effects;
using BeatLED_Remastered.Effects.Beatmap;
using HomePage = BeatLED_Remastered.Components.Pages.Home;

namespace BeatLED_Remastered.Services
{
    /// <summary>Which effect the global level, each device and each segment uses (by reference).</summary>
    public sealed class EffectAssignment
    {
        public IEffectConfig? Global { get; set; }
        private readonly Dictionary<IDevice, IEffectConfig?> devices = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<Segment, IEffectConfig?> segments = new(ReferenceEqualityComparer.Instance);

        public IEffectConfig? DeviceEffect(IDevice device) => devices.GetValueOrDefault(device);
        public IEffectConfig? SegmentEffect(Segment segment) => segments.GetValueOrDefault(segment);
        public void SetDeviceEffect(IDevice device, IEffectConfig? effect) => devices[device] = effect;
        public void SetSegmentEffect(Segment segment, IEffectConfig? effect) => segments[segment] = effect;

        /// <summary>The effects currently in use.</summary>
        public static EffectAssignment Capture(IEnumerable<IDevice> deviceList)
        {
            var assignment = new EffectAssignment { Global = HomePage.globalEffect };
            foreach (var device in deviceList)
            {
                assignment.SetDeviceEffect(device, device.DeviceEffect);
                foreach (var segment in device.Segments ?? [])
                    assignment.SetSegmentEffect(segment, segment.Effect);
            }
            return assignment;
        }

        /// <summary>
        /// Puts these effects in use. Devices and segments it does not know (added in the meantime)
        /// fall back to the hierarchy (no own effect).
        /// </summary>
        public void Apply(IEnumerable<IDevice> deviceList)
        {
            HomePage.globalEffect = Global;
            foreach (var device in deviceList)
            {
                device.DeviceEffect = DeviceEffect(device);
                foreach (var segment in device.Segments ?? [])
                    segment.Effect = SegmentEffect(segment);
            }
        }
    }

    /// <summary>
    /// With the "AutoBeatmapEffect" setting on, all devices show the beatmap effect while a beatmap plays.
    /// The user's effects are kept aside and come back when playback stops or pauses; LED loops that were
    /// off are started for the playback and stopped again afterwards. This is not a user decision, so the
    /// browser storage keeps saving the user's effects (see <see cref="GetUserEffects"/>).
    /// </summary>
    public class BeatmapAutoEffectService
    {
        private readonly BeatmapService beatmapService;
        private readonly DeviceService deviceService;
        private readonly ConfigService configService;
        private readonly ILogger<BeatmapAutoEffectService> logger;
        private readonly SemaphoreSlim gate = new(1, 1);

        // Set while the beatmap effect replaces the user's effects.
        private EffectAssignment? userEffects;
        private bool startedLoops;

        /// <summary>Raised after the effects were switched (to the beatmap effect or back).</summary>
        public event Action? EffectsChanged;

        public bool IsActive => userEffects is not null;

        public BeatmapAutoEffectService(BeatmapService beatmapService, DeviceService deviceService, ConfigService configService, ILogger<BeatmapAutoEffectService> logger)
        {
            this.beatmapService = beatmapService;
            this.deviceService = deviceService;
            this.configService = configService;
            this.logger = logger;

            // Next/previous song also raise "started"; ApplyBeatmapEffect ignores it while already active.
            beatmapService.OnBeatmapStartedPlaying += () => Run(ApplyBeatmapEffect);
            beatmapService.OnBeatmapStoppedPlaying += () => Run(RestoreUserEffects);
            beatmapService.OnBeatmapPauseChanged += paused => Run(paused ? RestoreUserEffects : ApplyBeatmapEffect);
        }

        /// <summary>The user's effects: the ones kept aside during playback, otherwise the ones in use.</summary>
        public EffectAssignment GetUserEffects(IEnumerable<IDevice> devices) =>
            userEffects ?? EffectAssignment.Capture(devices);

        /// <summary>
        /// Sets the user's effects (restored from the browser). While a beatmap plays they are kept aside and
        /// applied when playback stops or pauses, whether or not the beatmap effect was switched on
        /// automatically: opening the page must not change what a running beatmap shows.
        /// </summary>
        public void SetUserEffects(EffectAssignment effects, IEnumerable<IDevice> devices)
        {
            bool applied = false;
            gate.Wait();
            try
            {
                if (userEffects is not null || (beatmapService.BeatmapActive && !beatmapService.IsPaused))
                    userEffects = effects; // loops started for the playback (if any) still stop at the end
                else
                {
                    effects.Apply(devices);
                    applied = true;
                }
            }
            finally
            {
                gate.Release();
            }
            if (applied)
                EffectsChanged?.Invoke();
        }

        /// <summary>
        /// The user picked an effect during playback: their choice wins. Nothing is restored when playback
        /// ends, and loops started for the playback keep running.
        /// </summary>
        public void HandOver()
        {
            gate.Wait();
            try
            {
                userEffects = null;
                startedLoops = false;
            }
            finally
            {
                gate.Release();
            }
        }

        private async Task ApplyBeatmapEffect()
        {
            if (userEffects is not null || !configService.GetSettings().General.AutoBeatmapEffect)
                return;

            var devices = await deviceService.GetDevices();
            userEffects = EffectAssignment.Capture(devices);

            var beatmapEffect = new BeatmapEffect();
            HomePage.globalEffect = beatmapEffect;
            foreach (var device in devices)
            {
                device.DeviceEffect = null;
                foreach (var segment in device.Segments ?? [])
                    segment.Effect = null;
            }
            // The device loops create the new effect instances on their next frame.

            startedLoops = !deviceService.IsRunning;
            if (startedLoops)
                await deviceService.StartLoops();
            EffectsChanged?.Invoke();
        }

        private async Task RestoreUserEffects()
        {
            if (userEffects is null)
                return;

            userEffects.Apply(await deviceService.GetDevices());
            userEffects = null;

            if (startedLoops)
                deviceService.StopLoops();
            startedLoops = false;
            EffectsChanged?.Invoke();
        }

        // Player events come from different threads; handle them one at a time, in order.
        private async void Run(Func<Task> action)
        {
            await gate.WaitAsync();
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Switching the beatmap effect failed.");
            }
            finally
            {
                gate.Release();
            }
        }
    }
}
