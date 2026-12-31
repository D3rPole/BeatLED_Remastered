using LibVLCSharp.Shared;
using Timer = System.Threading.Timer;

namespace BeatmapPlayer.Beatsaber
{
    public class BeatmapPlayer : IDisposable
    {
        public Difficulty? CurrentBeatmap = null;

        public event Action OnBeatmapReachedEnd;
        public event Action<BeatmapEventArgs> OnBeatmapEvent;
        public event Action OnBeatmapStartedPlaying;
        public event Action OnBeatmapStoppedPlaying;

        private LibVLC libVLC = new("--quiet"); // or it reports an error for each song from memory, which then plays
        private MediaPlayer player;

        /// <summary>
        /// Id of the device to play on, asked before each song. Null for the default device of Windows.
        /// </summary>
        public Func<string?>? SelectOutputDevice { get; set; }
        private bool hasOutputDevice;

        private int currentEventIndex;

        /// <summary>Pages may still ask for the state while BeatLED quits, and asking a closed VLC player crashes.</summary>
        private volatile bool disposed;


        public long CurrentTime
        {
            get
            {
                if (IsPaused)
                {
                    return _lastTimeUpdate;
                }
                return _lastTimeUpdate + (long)getTimeMS() - _lastTimeUpdateTime;
            }
            set
            {
                // Until the song file is read, VLC jumps on its own, which is less exact.
                player.Time = seekIndex is { IsCompletedSuccessfully: true, Result: { } index } ? index.GetRequest(value, player.Length) : value;
                _lastTimeUpdateTime = (long)getTimeMS();
                _lastTimeUpdate = value;
                TimeChanged();
            }
        }
        private long _lastTimeUpdate;
        private long _lastTimeUpdateTime;

        public float Volume
        {
            get
            {
                return player.Volume / 100f;
            }
            set
            {
                player.Volume = (int)(value * 100);
            }
        }

        public long Duration
        {
            get
            {
                if (IsActive)
                {
                    return player.Length;
                }
                else
                {
                    return 0;
                }
            }
        }
        public bool IsPlaying
        {
            get { return !disposed && player.IsPlaying; }
        }
        public bool IsActive
        {
            get { return !disposed && (player.IsPlaying || player.State == VLCState.Paused); }
        }
        public bool ReachedEnd
        {
            get { return !disposed && player.State == VLCState.Ended; }
        }

        public bool IsPaused
        {
            get
            {
                return !disposed && player.State == VLCState.Paused;
            }
        }

        public BeatmapPlayer()
        {
            player = new(libVLC);
            player.TimeChanged += MediaPlayerTimeChanged;
            player.EndReached += reachedEnd;
        }

        private void reachedEnd(object obj, EventArgs args)
        {
            Task.Run(() =>
            {
                OnBeatmapReachedEnd?.Invoke();
            });
        }

        private bool _initialize;
        private Task<OggSeekIndex?>? seekIndex;
        private LoadedSong? song;
        private StreamMediaInput? songInput;

        /// <param name="loadedSong">The song of the map if it is in memory already. Then it starts without waiting for the drive.</param>
        public void Play(Difficulty beatmap, LoadedSong? loadedSong = null)
        {
            lock (lockObj)
            {
                // The same map again, as at its end.
                if (loadedSong is null && ReferenceEquals(beatmap, CurrentBeatmap))
                    loadedSong = song;
                if (player.IsPlaying || player.State == VLCState.Paused || player.State == VLCState.Buffering)
                {
                    player.Stop();
                }
                if(player.Media is not null)
                {
                    player.Media.Dispose();
                    player.Media = null;
                }
                if (timer is not null)
                {
                    timer.Dispose();
                    timer = null;
                }
                if (player.State != VLCState.NothingSpecial)
                {
                    player.Position = 0;
                    player.SetRate(1);
                }
                songInput?.Dispose();
                songInput = loadedSong?.Open();
                song = loadedSong;
                CurrentBeatmap = beatmap;
                player.Media = songInput is null
                    ? new Media(libVLC, beatmap.BeatmapInfo.AudioFilePath, FromType.FromPath)
                    : new Media(libVLC, songInput);
                seekIndex = loadedSong is null
                    ? Task.Run(() => ReadSeekIndex(beatmap.BeatmapInfo.AudioFilePath))
                    : Task.FromResult(loadedSong.SeekIndex);
                UpdateOutputDevice();
                // The light events start with the first time that VLC reports. Until then the time is that of the last song.
                _initialize = true;
                player.Play();
                OnBeatmapStartedPlaying?.Invoke();
            }
        }

        private static OggSeekIndex? ReadSeekIndex(string path)
        {
            try
            {
                return OggSeekIndex.Read(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        private void UpdateOutputDevice()
        {
            string? device = SelectOutputDevice?.Invoke();
            if (device is null && !hasOutputDevice)
                return;
            // With the module it is only used by an output VLC opens later, without it only by the open one. The first
            // song after the start needs the second, or it plays on the default device.
            player.SetOutputDevice(device ?? "", "mmdevice");
            player.SetOutputDevice(device ?? "");
            hasOutputDevice = device is not null;
        }

        private readonly object lockObj = new object();

        public void Stop()
        {
            lock (lockObj)
            {
                if (player.IsPlaying || player.State == VLCState.Paused || player.State == VLCState.Buffering)
                {
                    player.Stop();
                }
                if (player.Media is not null)
                {
                    player.Media.Dispose();
                    player.Media = null;
                }
                if (timer is not null)
                {
                    timer.Dispose();
                    timer = null;
                }
                if (player.State != VLCState.NothingSpecial)
                {
                    player.Position = 0;
                    player.SetRate(1);
                }
                songInput?.Dispose();
                songInput = null;
                song = null;
                CurrentBeatmap = null;
                OnBeatmapStoppedPlaying?.Invoke();
            }
        }

        public async void Pause()
        {
            player.Pause();
            await Task.Delay(TimeSpan.FromMilliseconds(100));
            if (player.State == VLCState.Paused)
            {

                timer?.Dispose();
                timer = null;
            }
            else
            {
                TimeChanged();
            }
        }

        private Timer? timer;

        private void TimeChanged()
        {
            lock (lockObj)
            {
                timer?.Dispose();
                if (CurrentBeatmap == null) return;
                if (CurrentBeatmap.BeatmapLightEvents.Length == 0)
                {
                    return;
                }

                currentEventIndex = 0;
                while (CurrentBeatmap.BeatmapLightEvents[currentEventIndex].Time < CurrentTime)
                {
                    currentEventIndex++;
                    if (currentEventIndex >= CurrentBeatmap.BeatmapLightEvents.Length)
                    {
                        return;
                    }
                }

                long nextTimeMs = CurrentBeatmap.BeatmapLightEvents[currentEventIndex].Time - CurrentTime;
                while (nextTimeMs <= 0)
                {
                    OnBeatmapEvent?.Invoke(new BeatmapEventArgs(CurrentBeatmap.BeatmapLightEvents[currentEventIndex]));
                    currentEventIndex++;
                    if (currentEventIndex >= CurrentBeatmap.BeatmapLightEvents.Length)
                    {
                        return;
                    }

                    nextTimeMs = CurrentBeatmap.BeatmapLightEvents[currentEventIndex].Time - CurrentTime;
                }

                timer = new Timer(OnTimedEvent, new AutoResetEvent(false), nextTimeMs, 0);
            }

        }

        private void OnTimedEvent(object? obj)
        {
            lock (lockObj)
            {
                if (CurrentBeatmap == null) return;
                var events = CurrentBeatmap.BeatmapLightEvents;
                long time = CurrentTime;

                if (currentEventIndex >= events.Length)
                {
                    timer?.Dispose();
                    timer = null;
                    return;
                }

                while (events[currentEventIndex].Time <= time)
                {
                    OnBeatmapEvent?.Invoke(new BeatmapEventArgs(CurrentBeatmap.BeatmapLightEvents[currentEventIndex]));
                    currentEventIndex++;
                    if (currentEventIndex >= CurrentBeatmap.BeatmapLightEvents.Length)
                    {
                        timer?.Dispose();
                        timer = null;
                        return;
                    }
                }

                long nextTimeMs = CurrentBeatmap.BeatmapLightEvents[currentEventIndex].Time - time;
                if (nextTimeMs < 0)
                {
                    nextTimeMs = 0;
                }

                timer?.Change(nextTimeMs, Timeout.Infinite);
            }
        }

        private void MediaPlayerTimeChanged(object sender, MediaPlayerTimeChangedEventArgs e)
        {
            _lastTimeUpdateTime = (long)getTimeMS();
            _lastTimeUpdate = e.Time;

            if (_initialize)
            {
                _initialize = false;
                // Not on this thread of VLC: Play holds the lock while it waits for VLC to stop, so both would wait forever.
                Task.Run(TimeChanged);
            }
        }

        private double getTimeMS()
        {
            return (DateTime.Now - DateTime.Now.Date).TotalMilliseconds;
        }

        public void Dispose()
        {
            disposed = true;
            timer?.Dispose();
            timer = null;
            player.TimeChanged -= MediaPlayerTimeChanged;
            player.EndReached -= reachedEnd;
            player.Media?.Dispose();
            player.Media = null;
            player.Dispose();
            songInput?.Dispose();
            libVLC.Dispose();
        }
    }

    public class BeatmapEventArgs : EventArgs
    {
        public BeatmapLightEvent BeatmapLightEvent { get; }

        public BeatmapEventArgs(BeatmapLightEvent beatmapLightEvent)
        {
            BeatmapLightEvent = beatmapLightEvent;
        }
    }
}
