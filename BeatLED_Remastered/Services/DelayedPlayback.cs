using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace BeatLED_Remastered.Services
{
    /// <summary>
    /// Plays the sound of a virtual audio cable on the real speakers, some time later. Hands every block back at the
    /// moment it is heard, measured by the clock of the speakers, so lights and sound cannot drift apart.
    /// </summary>
    public sealed class DelayedPlayback : IDisposable
    {
        /// <summary>Speakers are looked for, or checked for a better choice, this often.</summary>
        private const double DeviceCheckSeconds = 2;
        /// <summary>Without sound for this long the speakers are released, so the PC can go to sleep.</summary>
        private const double ReleaseAfterSeconds = 10;
        /// <summary>Length of the blocks handed back. Capture may deliver much longer ones.</summary>
        private const double BlockSeconds = 0.02;
        private const int LatencyMilliseconds = 40;
        /// <summary>What has to be buffered without a delay, as sound arrives and is fetched in blocks. More if it runs out.</summary>
        private const double PassthroughSeconds = 0.04;
        private const float Silence = 0.0001f;

        private sealed record Block(float[][] Channels, long End);

        private readonly MMDevice cable;
        private readonly string cableAdapter;
        private readonly string? preferredSpeakers;
        private readonly int sampleRate;
        private readonly DelayLine line;
        private readonly double delaySeconds;
        private volatile bool isDelayed;
        private readonly Action<float[][], double> heardAudio;
        private readonly Thread thread;
        private readonly AutoResetEvent wake = new(false);
        private readonly Queue<Block> blocks = new(); // guarded by itself

        // Written by the speakers' thread, read by the own one. Guarded by marks.
        private readonly Queue<(long Played, double Position)> marks = new();
        private long framesRead;

        // Only used by the own thread.
        private WasapiPlayer? player;
        private string? playerDeviceId;
        private MMDevice? playerDevice;

        private sealed record HeardPosition(double Position, long Timestamp);
        private volatile HeardPosition heard = new(0, Stopwatch.GetTimestamp());
        private volatile float volume = 1;
        private volatile bool playerFailed;
        private volatile bool disposed;
        private volatile string? speakersId, speakersName, problem;
        private long lastSound;

        public string CableName { get; }
        /// <summary>The device that plays the sound right now or would play it, null without one.</summary>
        public string? SpeakersId => speakersId;
        public string? SpeakersName => speakersName;
        /// <summary>What the user should know, null if all is well.</summary>
        public string? Problem => problem;
        /// <summary>Something is arriving on the cable.</summary>
        public bool HasSound => Volatile.Read(ref lastSound) is > 0 and var last && Stopwatch.GetElapsedTime(last).TotalSeconds < 1;

        /// <summary>
        /// Off: the sound goes straight through. Switching skips sound or, the other way, starts with silence as long as
        /// the delay.
        /// </summary>
        public bool IsDelayed
        {
            get => isDelayed;
            set
            {
                if (isDelayed == value)
                    return;
                isDelayed = value;
                line.SetDelay(value ? delaySeconds : PassthroughSeconds);
            }
        }

        /// <param name="heardAudio">Called on an own thread with the channels and the length in seconds.</param>
        public DelayedPlayback(MMDevice cable, string? speakersId, int sampleRate, double delaySeconds, bool isDelayed, Action<float[][], double> heardAudio)
        {
            this.cable = cable;
            this.sampleRate = sampleRate;
            this.heardAudio = heardAudio;
            preferredSpeakers = speakersId;
            CableName = cable.FriendlyName;
            cableAdapter = cable.DeviceFriendlyName;
            this.delaySeconds = delaySeconds;
            this.isDelayed = isDelayed;
            line = new DelayLine(sampleRate, delaySeconds);
            if (!isDelayed)
                line.SetDelay(PassthroughSeconds);
            thread = new Thread(Run) { IsBackground = true, Name = "Delayed playback", Priority = ThreadPriority.AboveNormal };
            thread.Start();
        }

        /// <summary>Appends captured sound and returns its position, see <see cref="SecondsUntilHeard"/>.</summary>
        public long Add(float[][] channels)
        {
            int length = channels[0].Length;
            foreach (float sample in channels[0])
            {
                if (Math.Abs(sample) > Silence)
                {
                    Volatile.Write(ref lastSound, Stopwatch.GetTimestamp());
                    break;
                }
            }

            int blockLength = Math.Max(1, (int)(sampleRate * BlockSeconds));
            lock (blocks)
            {
                long start = line.Write(channels);
                for (int from = 0; from < length; from += blockLength)
                {
                    int to = Math.Min(from + blockLength, length);
                    blocks.Enqueue(new Block(Array.ConvertAll(channels, channel => channel[from..to]), start + to));
                }
                return start;
            }
        }

        /// <summary>Time until the sound at a position leaves the speakers. Negative once it was heard.</summary>
        public double SecondsUntilHeard(long position)
        {
            var now = heard;
            return (position - now.Position) / sampleRate - Stopwatch.GetElapsedTime(now.Timestamp).TotalSeconds;
        }

        private void Run()
        {
            long lastLoop = Stopwatch.GetTimestamp();
            long lastBuffered = lastLoop;
            double untilDeviceCheck = 0;
            while (!disposed)
            {
                double elapsed = Stopwatch.GetElapsedTime(lastLoop).TotalSeconds;
                lastLoop = Stopwatch.GetTimestamp();
                try
                {
                    bool hasBuffered = line.BufferedSeconds > 0;
                    if (hasBuffered)
                        lastBuffered = lastLoop;

                    if (playerFailed)
                    {
                        ClosePlayer();
                        untilDeviceCheck = 0;
                    }
                    untilDeviceCheck -= elapsed;
                    if (untilDeviceCheck <= 0 || (hasBuffered && player is null && speakersId is not null))
                    {
                        untilDeviceCheck = DeviceCheckSeconds;
                        UpdateSpeakers(hasBuffered);
                    }
                    if (player is null)
                        line.Skip(elapsed); // The lights go on without speakers.
                    else if (Stopwatch.GetElapsedTime(lastBuffered).TotalSeconds > ReleaseAfterSeconds)
                        ClosePlayer();

                    UpdateVolume();
                    heard = new HeardPosition(GetHeardPosition(), Stopwatch.GetTimestamp());
                }
                catch (Exception ex)
                {
                    // Usually a device that has just disappeared. Looked for again at the next check.
                    Console.WriteLine("Delayed playback: " + ex.Message);
                    ClosePlayer();
                    speakersId = null;
                    problem = "The speakers could not be opened: " + ex.Message;
                    untilDeviceCheck = DeviceCheckSeconds;
                }
                HandBackBlocks();
                // The speakers ask for sound about every 10 ms, which is more punctual than waiting for a time.
                wake.WaitOne(15);
            }
            ClosePlayer();
        }

        private void HandBackBlocks()
        {
            while (!disposed)
            {
                Block block;
                lock (blocks)
                {
                    if (blocks.Count == 0 || blocks.Peek().End > heard.Position)
                        return;
                    block = blocks.Dequeue();
                }
                try
                {
                    heardAudio(block.Channels, (double)block.Channels[0].Length / sampleRate);
                }
                catch (Exception ex)
                {
                    Console.WriteLine("Error in an audio handler: " + ex);
                }
            }
        }

        /// <summary>What has left the speakers, not what they have fetched.</summary>
        private double GetHeardPosition()
        {
            if (player is null)
                return line.Position;

            double played = (double)player.GetPosition() / player.OutputWaveFormat.AverageBytesPerSecond * line.OutputRate;
            lock (marks)
            {
                var from = marks.Peek();
                while (marks.Count > 1)
                {
                    var to = marks.ElementAt(1);
                    if (to.Played > played)
                    {
                        double part = Math.Clamp((played - from.Played) / (to.Played - from.Played), 0, 1);
                        return from.Position + (to.Position - from.Position) * part;
                    }
                    marks.Dequeue();
                    from = to;
                }
                return from.Position;
            }
        }

        #region Speakers

        private void UpdateSpeakers(bool open)
        {
            using var enumerator = new MMDeviceEnumerator();
            var device = FindSpeakers(enumerator, out string? newProblem);
            speakersId = device?.ID;
            speakersName = device?.FriendlyName;
            if (player is not null && playerDeviceId != device?.ID)
                ClosePlayer();
            if (open && player is null && device is not null)
                OpenPlayer(device);
            else
                device?.Dispose();
            problem = newProblem;
        }

        private MMDevice? FindSpeakers(MMDeviceEnumerator enumerator, out string? newProblem)
        {
            newProblem = null;
            string missing = "No speakers are chosen";
            if (!string.IsNullOrEmpty(preferredSpeakers))
            {
                try
                {
                    var device = enumerator.GetDevice(preferredSpeakers);
                    if (IsFedBack(device))
                        missing = $"{device.FriendlyName} belongs to the virtual cable";
                    else if (device.State == DeviceState.Active)
                        return device;
                    else
                        missing = $"{device.FriendlyName} is not connected";
                    device.Dispose();
                }
                catch (Exception)
                {
                    missing = "The chosen speakers do not exist any more";
                }
            }

            if (enumerator.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out var fallback) && fallback is not null)
            {
                if (!IsFedBack(fallback))
                {
                    newProblem = $"{missing}, so the music plays on {fallback.FriendlyName}.";
                    return fallback;
                }
                fallback.Dispose();
            }
            newProblem = $"{missing}, so you hear nothing.";
            return null;
        }

        /// <summary>Playing on the cable itself would come back in and never end.</summary>
        public bool IsFedBack(MMDevice device) => device.DeviceFriendlyName == cableAdapter;

        private void OpenPlayer(MMDevice device)
        {
            playerDevice = device;
            playerDeviceId = device.ID;
            playerFailed = false;
            player = new WasapiPlayerBuilder().WithDevice(device).WithSharedMode().WithEventSync()
                .WithLatency(LatencyMilliseconds).Build();
            line.OutputRate = player.DeviceMixFormat.SampleRate;
            lock (marks)
            {
                marks.Clear();
                framesRead = 0;
                marks.Enqueue((0, line.Position));
            }
            var opened = player;
            player.PlaybackStopped += (_, _) =>
            {
                if (ReferenceEquals(opened, player))
                    playerFailed = true;
                wake.Set();
            };
            player.Init(new Source(this, WaveFormat.CreateIeeeFloatWaveFormat(line.OutputRate, 2)));
            player.Play();
        }

        private void ClosePlayer()
        {
            var closed = player;
            player = null;
            playerDeviceId = null;
            playerFailed = false;
            try
            {
                closed?.Dispose();
                playerDevice?.Dispose();
            }
            catch (Exception ex)
            {
                Console.WriteLine("Delayed playback: " + ex.Message);
            }
            playerDevice = null;
        }

        /// <summary>
        /// The volume keys change the cable if it is the default device of Windows, but loopback captures the sound
        /// before a volume control in the device. So it is applied here.
        /// </summary>
        private void UpdateVolume()
        {
            try
            {
                var control = cable.AudioEndpointVolume;
                volume = !control.HardwareSupport.HasFlag(EEndpointHardwareSupport.Volume) ? 1
                    : control.Mute || control.MasterVolumeLevelScalar < 0.001f ? 0
                    : (float)Math.Pow(10, Math.Min(control.MasterVolumeLevel, 0) / 20);
            }
            catch (Exception)
            {
                // The cable is gone. What is left of the sound is still played, the capture reports the rest.
            }
        }

        /// <summary>Runs on the thread of the speakers.</summary>
        private void Fill(Span<float> samples)
        {
            double position = line.Read(samples, volume);
            lock (marks)
            {
                framesRead += samples.Length / 2;
                marks.Enqueue((framesRead, position));
            }
            wake.Set();
        }

        private sealed class Source(DelayedPlayback owner, WaveFormat format) : IWaveProvider
        {
            public WaveFormat WaveFormat => format;

            public int Read(Span<byte> buffer)
            {
                owner.Fill(MemoryMarshal.Cast<byte, float>(buffer));
                return buffer.Length;
            }
        }

        #endregion

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            wake.Set();
            thread.Join(TimeSpan.FromSeconds(2));
        }
    }
}
