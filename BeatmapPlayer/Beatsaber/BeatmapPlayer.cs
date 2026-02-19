using LibVLCSharp.Shared;
using Timer = System.Threading.Timer;

namespace BeatmapPlayer.Beatsaber
{
    public class BeatmapPlayer
    {
        public Beatsaber.Beatmap? CurrentBeatmap = null;

        public delegate void PlayerReachedEndEventHandler();
        public static event PlayerReachedEndEventHandler PlayerReachedEndEvent;

        private LibVLC libVLC = new();
        private MediaPlayer player;

        private int currentEventIndex;

        public delegate void BeatmapEventHandler(object sender, BeatmapEventArgs e);

        public event BeatmapEventHandler BeatmapEvent;

        public long CurrentTimeMS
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
                player.Time = value;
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

        public long DurationMS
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
            get { return player.IsPlaying; }
        }
        public bool IsActive
        {
            get { return player.IsPlaying || player.State == VLCState.Paused; }
        }
        public bool ReachedEnd
        {
            get { return player.State == VLCState.Ended; }
        }

        public bool IsPaused
        {
            get
            {
                return player.State == VLCState.Paused;
            }
        }
        protected virtual void OnBeatmapEvent(BeatmapEventArgs e)
        {
            if (BeatmapEvent != null)
            {
                BeatmapEvent(this, e);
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
            PlayerReachedEndEvent?.Invoke();
        }

        private bool _initialize;
        public void Play(Beatmap beatmap)
        {
            lock (lockObj)
            {
                if (player.IsPlaying)
                {
                    Stop();
                }

                CurrentBeatmap = beatmap;
                var media = new Media(libVLC, beatmap.BeatmapInfo.AudioFilePath, FromType.FromPath);
                player.Media = media;
                player.Play();
                _initialize = true;
            }
        }

        private readonly object lockObj = new object();

        public void Stop()
        {
            lock (lockObj)
            {
                CurrentBeatmap = null;
                timer?.Dispose();
                timer = null;
                if (player.State != VLCState.Ended)
                {
                    player.Stop();
                }
            }
        }

        public async void Pause()
        {
            player.Pause();
            await Task.Delay(TimeSpan.FromMilliseconds(100));
            if(player.State == VLCState.Paused) {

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
                while (CurrentBeatmap.BeatmapLightEvents[currentEventIndex].Time < CurrentTimeMS)
                {
                    currentEventIndex++;
                    if (currentEventIndex >= CurrentBeatmap.BeatmapLightEvents.Length)
                    {
                        return;
                    }
                }

                long nextTimeMs = CurrentBeatmap.BeatmapLightEvents[currentEventIndex].Time - CurrentTimeMS;
                while (nextTimeMs <= 0)
                {
                    OnBeatmapEvent(new BeatmapEventArgs(CurrentBeatmap.BeatmapLightEvents[currentEventIndex]));
                    currentEventIndex++;
                    if (currentEventIndex >= CurrentBeatmap.BeatmapLightEvents.Length)
                    {
                        return;
                    }

                    nextTimeMs = CurrentBeatmap.BeatmapLightEvents[currentEventIndex].Time - CurrentTimeMS;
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
                long time = CurrentTimeMS;

                if (currentEventIndex >= events.Length)
                {
                    timer?.Dispose();
                    timer = null;
                    return;
                }

                while (events[currentEventIndex].Time < time)
                {
                    OnBeatmapEvent(new BeatmapEventArgs(CurrentBeatmap.BeatmapLightEvents[currentEventIndex]));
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
            if (IsActive)
            {
                _lastTimeUpdate = player.Time;
            }
            else
            {
                _lastTimeUpdate = -1;
            }

            if(_initialize)
            {
                TimeChanged();
                _initialize = false;
            }
        }

        private double getTimeMS()
        {
            return (DateTime.Now - DateTime.Now.Date).TotalMilliseconds;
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
