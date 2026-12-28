using BeatLED_Remastered.Connectivity;

namespace BeatLED_Remastered.Services
{
    /// <summary>
    /// Decides whether the music is played with the delay: only while a running effect uses the look-ahead, and never
    /// while a beatmap plays.
    /// </summary>
    public sealed class LookAheadControl : IDisposable
    {
        private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(100);
        /// <summary>
        /// Every change is heard, so a short interruption does not count: a new effect instance, or the moment between
        /// two beatmaps.
        /// </summary>
        private const int ChecksBeforeOn = 10, ChecksBeforeOff = 5;

        private readonly DeviceService deviceService;
        private readonly BeatmapService beatmapService;
        private readonly Timer timer;
        private bool isOn;
        private int differentChecks;

        public LookAheadControl(DeviceService deviceService, BeatmapService beatmapService)
        {
            this.deviceService = deviceService;
            this.beatmapService = beatmapService;
            timer = new Timer(_ => Check(), null, Interval, Timeout.InfiniteTimeSpan);
        }

        private void Check()
        {
            try
            {
                bool isBeatmap = beatmapService.IsInUse;
                bool isNeeded = !isBeatmap && IsUsedByEffect();
                differentChecks = isNeeded == isOn ? 0 : differentChecks + 1;
                if (differentChecks >= (isNeeded ? ChecksBeforeOn : isBeatmap ? 1 : ChecksBeforeOff))
                {
                    isOn = isNeeded;
                    differentChecks = 0;
                }
                // Not injected, as that would start listening. Without look-ahead this waits for the first effect.
                if (AudioCaptureService.Instance is { } capture && capture.IsLookAheadNeeded != isOn)
                    capture.IsLookAheadNeeded = isOn;
            }
            catch (InvalidOperationException)
            {
                // The devices are being edited. Checked again in a moment.
            }
            catch (Exception ex)
            {
                Console.WriteLine("Error checking whether look-ahead is needed: " + ex.Message);
            }
            try
            {
                timer.Change(Interval, Timeout.InfiniteTimeSpan);
            }
            catch (ObjectDisposedException)
            {
                // The app is closing.
            }
        }

        private bool IsUsedByEffect()
        {
            if (!deviceService.IsRunning)
                return false;
            foreach (IDevice device in deviceService.GetDevices().Result)
            {
                foreach (var segment in device.Segments ?? [])
                {
                    if (segment.EffectInstance?.EffectConfig.UsesLookAhead == true)
                        return true;
                }
            }
            return false;
        }

        public void Dispose() => timer.Dispose();
    }
}
