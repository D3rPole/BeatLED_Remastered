using Microsoft.AspNetCore.Components;
using NAudio.CoreAudioApi;
using NAudio.Dsp;
using NAudio.Wave;

namespace BeatLED_Remastered.Services
{
    public class AudioCaptureService : IDisposable
    {
        public bool IsCapturing => captureCount > 0;

        public int captureCount;
        public int SampleRate { get; private set; }
        public event Action<float[][], double>? AudioDataAvailable;

        private readonly ConfigService _configService;
        private WasapiCapture? capture;
        private BufferedWaveProvider? waveProvider;
        private ISampleProvider? sampleProvider;
        private bool disposed;
        public static AudioCaptureService? Instance { get; private set; }

        public AudioCaptureService(ConfigService configService)
        {
            Instance = this;
            _configService = configService;
            StartCapture();
        }

        private void StartCapture()
        {
            var device = _configService.GetMMDevice();
            capture = new WasapiLoopbackCapture(device);
            SampleRate = capture.WaveFormat.SampleRate;
            waveProvider = new BufferedWaveProvider(capture.WaveFormat);
            sampleProvider = waveProvider.ToSampleProvider();
            capture.DataAvailable += Capture_DataAvailable;
            capture.StartRecording();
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
            double deltaTimeMs = deltaTime * 1000.0;
            AudioDataAvailable?.Invoke(channelData, deltaTime);
        }

        public void RestartAudioCapture()
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            StopCapture();
            StartCapture();
        }

        private void StopCapture()
        {
            var activeCapture = capture;
            if (activeCapture is null)
                return;

            activeCapture.DataAvailable -= Capture_DataAvailable;
            capture = null;
            waveProvider = null;
            sampleProvider = null;
            activeCapture.StopRecording();
            activeCapture.Dispose();
        }

        public void Dispose()
        {
            if (disposed)
                return;

            disposed = true;
            StopCapture();
            AudioDataAvailable = null;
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
