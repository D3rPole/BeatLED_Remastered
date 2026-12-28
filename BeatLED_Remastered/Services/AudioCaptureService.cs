using BeatLED_Remastered.Configuration;
using Microsoft.AspNetCore.Components;
using NAudio.CoreAudioApi;
using NAudio.Dsp;
using NAudio.Wave;

namespace BeatLED_Remastered.Services
{
    /// <param name="Position">First sample. Counts on through pauses, which are silence in the sound that is played.</param>
    public sealed record AudioBlock(float[][] Channels, int SampleRate, long Position);

    /// <summary>
    /// Captures the sound of an output device. With <see cref="AudioConfig.LookAhead"/> that is a virtual audio cable,
    /// and <see cref="DelayedPlayback"/> plays its sound on the speakers later.
    /// </summary>
    public class AudioCaptureService : IDisposable
    {
        public bool IsCapturing => captureCount > 0;

        public int captureCount;
        public int SampleRate { get; private set; }
        /// <summary>The sound at the moment it is heard, also when it is played delayed. For everything that reacts to it.</summary>
        public event Action<float[][], double>? AudioDataAvailable;
        /// <summary>
        /// The sound as soon as it is known. <see cref="SecondsUntilHeard"/> tells when it is heard, which is right
        /// now without look-ahead. Runs on the capture thread, so handlers must return quickly.
        /// </summary>
        public event Action<AudioBlock>? AudioAhead;

        /// <summary>The delayed playback, null while listening live.</summary>
        public DelayedPlayback? Playback => playback;
        /// <summary>
        /// Something uses the look-ahead, so the sound is played with the delay. Otherwise it goes straight through.
        /// Set by <see cref="LookAheadControl"/>.
        /// </summary>
        public bool IsLookAheadNeeded
        {
            get => isLookAheadNeeded;
            set
            {
                isLookAheadNeeded = value;
                if (playback is { } active)
                    active.IsDelayed = value;
            }
        }
        /// <summary>Why look-ahead is switched on but not used, otherwise null.</summary>
        public string? LookAheadProblem { get; private set; }

        private readonly ConfigService _configService;
        private WasapiCapture? capture;
        private BufferedWaveProvider? waveProvider;
        private ISampleProvider? sampleProvider;
        private volatile DelayedPlayback? playback;
        private volatile bool isLookAheadNeeded;
        private long livePosition;
        private readonly Lock restartLock = new();
        private volatile bool disposed;
        public static AudioCaptureService? Instance { get; private set; }

        public AudioCaptureService(ConfigService configService)
        {
            Instance = this;
            _configService = configService;
            StartCapture();
        }

        private void StartCapture()
        {
            var audio = _configService.GetSettings().Audio;
            var cable = audio.LookAhead ? FindCable(audio.CableDeviceId) : null;
            LookAheadProblem = audio.LookAhead && cable is null
                ? "The virtual cable was not found, so BeatLED listens live." : null;

            capture = cable is not null ? new PromptLoopbackCapture(cable) : new WasapiLoopbackCapture(_configService.GetMMDevice());
            SampleRate = capture.WaveFormat.SampleRate;
            if (cable is not null)
            {
                playback = new DelayedPlayback(cable, audio.PlaybackDeviceId ?? audio.CaptureDeviceId, SampleRate,
                    Math.Clamp(audio.LookAheadSeconds, AudioConfig.MinLookAheadSeconds, AudioConfig.MaxLookAheadSeconds),
                    isLookAheadNeeded,
                    (channels, duration) => AudioDataAvailable?.Invoke(channels, duration));
                capture.RecordingStopped += Capture_RecordingStopped;
            }
            waveProvider = new BufferedWaveProvider(capture.WaveFormat);
            sampleProvider = waveProvider.ToSampleProvider();
            capture.DataAvailable += Capture_DataAvailable;
            capture.StartRecording();
        }

        /// <summary>Delivers sound as soon as Windows has it, about every 10 ms. The usual loopback capture collects 50 ms.</summary>
        private sealed class PromptLoopbackCapture(MMDevice device) : WasapiCapture(device, true, 100)
        {
            protected override AudioClientStreamFlags GetAudioClientStreamFlags() =>
                AudioClientStreamFlags.Loopback | base.GetAudioClientStreamFlags();
        }

        private static MMDevice? FindCable(string? id)
        {
            if (string.IsNullOrEmpty(id))
                return null;
            try
            {
                using var enumerator = new MMDeviceEnumerator();
                var device = enumerator.GetDevice(id);
                return device.State == DeviceState.Active ? device : null;
            }
            catch (Exception)
            {
                return null; // uninstalled
            }
        }

        /// <summary>
        /// Without this the music would stay silent after the cable was interrupted, for example because its format
        /// was changed in Windows.
        /// </summary>
        private async void Capture_RecordingStopped(object? sender, StoppedEventArgs e)
        {
            while (!disposed && ReferenceEquals(sender, capture))
            {
                await Task.Delay(1000);
                try
                {
                    lock (restartLock)
                    {
                        if (disposed || !ReferenceEquals(sender, capture))
                            return;
                        StopCapture();
                        StartCapture();
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine("Error restarting the audio capture: " + ex.Message);
                    sender = capture;
                }
            }
        }

        /// <summary>
        /// Time until the sound at a position is heard, negative once it was. 0 without look-ahead.
        /// </summary>
        public double SecondsUntilHeard(long position) => playback?.SecondsUntilHeard(position) ?? 0;

        /// <summary>
        /// Where sound of BeatLED itself must be played to be heard at once: the speakers if the default device of
        /// Windows is the cable, otherwise null for the default device.
        /// </summary>
        public string? GetDirectOutputDevice()
        {
            if (playback is not { SpeakersId: { } speakers } active)
                return null;
            using var enumerator = new MMDeviceEnumerator();
            if (!enumerator.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out var device) || device is null)
                return speakers;
            using (device)
                return active.IsFedBack(device) ? speakers : null;
        }

        private void Capture_DataAvailable(object? sender, WaveInEventArgs e)
        {
            var activeCapture = capture;
            var activeWaveProvider = waveProvider;
            var activeSampleProvider = sampleProvider;
            if (activeCapture is null || !ReferenceEquals(sender, activeCapture) || activeWaveProvider is null || activeSampleProvider is null)
                return;

            activeWaveProvider.AddSamples(e.Buffer, 0, e.BytesRecorded);
            if (e.BytesRecorded == 0)
                return;

            int channels = activeCapture.WaveFormat.Channels;
            int samplesAvailable = activeWaveProvider.BufferedBytes / (activeCapture.WaveFormat.BitsPerSample / 8);
            int samplesPerChannel = samplesAvailable / channels;
            float[] interleavedBuffer = new float[samplesAvailable];
            int samplesRead = activeSampleProvider.Read(interleavedBuffer.AsSpan(0, samplesAvailable));

            float[][] channelData = new float[channels][];
            for (int ch = 0; ch < channels; ch++)
                channelData[ch] = new float[samplesRead / channels];

            for (int i = 0; i < samplesRead / channels; i++)
            {
                for (int ch = 0; ch < channels; ch++)
                    channelData[ch][i] = interleavedBuffer[i * channels + ch];
            }

            double deltaTime = (double)e.BytesRecorded / activeCapture.WaveFormat.AverageBytesPerSecond;
            var activePlayback = playback;
            long position = activePlayback?.Add(channelData) ?? livePosition;
            livePosition = position + channelData[0].Length;
            AudioAhead?.Invoke(new AudioBlock(channelData, activeCapture.WaveFormat.SampleRate, position));
            if (activePlayback is null)
                AudioDataAvailable?.Invoke(channelData, deltaTime);
        }

        public void RestartAudioCapture()
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            lock (restartLock)
            {
                StopCapture();
                StartCapture();
            }
        }

        private void StopCapture()
        {
            var activeCapture = capture;
            if (activeCapture is null)
                return;

            activeCapture.DataAvailable -= Capture_DataAvailable;
            activeCapture.RecordingStopped -= Capture_RecordingStopped;
            capture = null;
            waveProvider = null;
            sampleProvider = null;
            try
            {
                activeCapture.StopRecording();
                activeCapture.Dispose();
            }
            catch (Exception ex)
            {
                Console.WriteLine("Error stopping the audio capture: " + ex.Message); // the device is gone
            }
            playback?.Dispose();
            playback = null;
        }

        public void Dispose()
        {
            if (disposed)
                return;

            disposed = true;
            StopCapture();
            AudioDataAvailable = null;
            AudioAhead = null;
            if (ReferenceEquals(Instance, this))
                Instance = null;
        }
    }

    public class FFT : IDisposable
    {
        private AudioCaptureService capture;
        public int FFTLength { get; private set; }
        public double Power { get; private set; }
        public double PeakRecovery { get; private set; }
        public double Blur { get; private set; }
        public bool UseLog { get; private set; }
        public bool UseHammingWindow { get; private set; }
        public double FallRate { get; private set; }
        /// <summary>Hann window over the whole block. Takes precedence over <see cref="UseHammingWindow"/>.</summary>
        public bool UseHannWindow { get; private set; }
        /// <summary>Scale the output so the loudest recent bin is 1 (default). Off: plain magnitudes.</summary>
        public bool UsePeakNormalization { get; private set; } = true;
        public int SampleRate => capture.SampleRate;
        public event EventHandler<double[]>? OnFFTUpdate;

        private double peak;
        private bool isRunning = false;
        object _arrayLock = new object();
        float[] audio = [];
        double[] fft = [];
        public FFT()
        {
            capture = AudioCaptureService.Instance
                ?? (AudioCaptureService)Program.Services.GetService<AudioCaptureService>();
            if (capture == null)
                throw new Exception("Could not load AudioCaptureService");
        }

        public FFT SetLength(int fftLength)
        {
            if (isRunning) // Ignore command
                return this;
            FFTLength = fftLength;
            return this;
        }

        public FFT SetPower(double power)
        {
            Power = power;
            return this;
        }
        public FFT EnableLog(bool useLog)
        {
            UseLog = useLog;
            return this;
        }

        public FFT EnableHammingWindow(bool useHammingWindow)
        {
            UseHammingWindow = useHammingWindow;
            return this;
        }

        public FFT EnableHannWindow(bool useHannWindow)
        {
            UseHannWindow = useHannWindow;
            return this;
        }

        public FFT EnablePeakNormalization(bool usePeakNormalization)
        {
            UsePeakNormalization = usePeakNormalization;
            return this;
        }

        public FFT SetPeakRecovery(double peakRecovery)
        {
            PeakRecovery = peakRecovery;
            return this;
        }

        public FFT SetBlur(double blur)
        {
            Blur = blur;
            return this;
        }

        public FFT SetFallRate(double fallRate)
        {
            FallRate = fallRate;
            return this;
        }

        public FFT Start()
        {
            if (FFTLength <= 0)
            {
                throw new Exception("FFT Length cannot be 0 or less");
            }
            if (capture == null)
            {
                throw new NullReferenceException("Audio capture service missing");
            }
            if (isRunning)
                return this;

            capture.AudioDataAvailable += AudioCaptureHandler;
            isRunning = true;
            return this;
        }

        public void AudioCaptureHandler(float[][] audioData, double deltaTime)
        {
            // Keep up to FFTLength samples rather than returning
            lock (_arrayLock)
            {
                var arr = audioData[0];
                float[] combined = new float[
                    Math.Min(audio.Length + arr.Length, FFTLength)];

                if (arr.Length >= FFTLength)
                {
                    Array.Copy(arr, arr.Length - FFTLength, combined, 0, FFTLength);
                }
                else
                {
                    int previousToKeep = combined.Length - arr.Length;
                    previousToKeep = Math.Min(previousToKeep, audio.Length);

                    Array.Copy(
                        audio,
                        audio.Length - previousToKeep,
                        combined,
                        0,
                        previousToKeep);

                    Array.Copy(arr, 0, combined, previousToKeep, arr.Length);
                }

                audio = combined;
            }

            if (audio.Length < FFTLength)
                return;
            int m = (int)Math.Log(FFTLength, 2); // Exponent (2^10 = 1024)
            Complex[] fftBuffer = new Complex[FFTLength];

            for (int i = 0; i < FFTLength; i++)
            {
                double p = (double)i / FFTLength;
                double mul = 1;
                if (UseHannWindow)
                    mul = 0.5 * (1 - Math.Cos(p * 2 * Math.PI));
                else if (UseHammingWindow)
                    mul = 0.5 * (1 - Math.Cos(p * Math.PI));
                fftBuffer[i].X = (float)(audio[i] * mul);
                fftBuffer[i].Y = 0;
            }

            FastFourierTransform.FFT(true, m, fftBuffer);

            double[] tempFFT = new double[fftBuffer.Length];
            int index = 0;
            peak -= deltaTime * PeakRecovery;
            foreach (var value in fftBuffer)
            {
                double magnitude = Math.Sqrt(value.X * value.X + value.Y * value.Y);
                if (UseLog)
                    magnitude = magnitude * Math.Log(index + 1);
                if (Power > 1.01 || Power < 0.99)
                    magnitude = Math.Pow(magnitude, Power);
                if (magnitude > peak)
                    peak = magnitude;
                tempFFT[index++] = magnitude;
            }

            if (fft is null || fft.Length != fftBuffer.Length)
                fft = new double[fftBuffer.Length];
            for (int i = 0; i < tempFFT.Length; i++)
            {
                double value = tempFFT[i] / (!UsePeakNormalization || peak == 0 ? 1 : peak);
                if (fft[i] < value || FallRate <= 0)
                    fft[i] = value;
                else
                    fft[i] = Math.Max(0, fft[i] - FallRate * deltaTime);
            }
            lock (_arrayLock)
            {
                Array.Copy(fft, tempFFT, fft.Length);
            }
            OnFFTUpdate?.Invoke(this, tempFFT);
        }

        public FFT Stop()
        {
            if (!isRunning)
                return this;

            capture.AudioDataAvailable -= AudioCaptureHandler;
            isRunning = false;
            return this;
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
