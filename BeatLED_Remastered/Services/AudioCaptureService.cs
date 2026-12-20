using Microsoft.AspNetCore.Components;
using NAudio.CoreAudioApi;
using NAudio.Dsp;
using NAudio.Wave;

namespace BeatLED_Remastered.Services
{
    public class AudioCaptureService
    {
        public bool IsCapturing => captureCount > 0;

        public int captureCount;
        public int SampleRate { get; private set; }
        public Action<float[][], double> AudioDataAvailable { get; set; }

        private readonly ConfigService _configService;
        private WasapiCapture capture;
        public static AudioCaptureService Instance { get; private set; }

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
            var waveProvider = new BufferedWaveProvider(capture.WaveFormat);
            var sampleProvider = waveProvider.ToSampleProvider();

            capture.DataAvailable += (s, e) =>
            {
                // Add raw bytes to the buffer
                waveProvider.AddSamples(e.Buffer, 0, e.BytesRecorded);
                if (e.BytesRecorded == 0)
                    return;

                // Calculate sample counts
                int channels = capture.WaveFormat.Channels;
                int samplesAvailable = waveProvider.BufferedBytes / (capture.WaveFormat.BitsPerSample / 8);
                int samplesPerChannel = samplesAvailable / channels;

                // Create a temporary interleaved float buffer
                float[] interleavedBuffer = new float[samplesAvailable];
                int samplesRead = sampleProvider.Read(interleavedBuffer.AsSpan(0, samplesAvailable));

                // 3. De-interleave into your per-channel arrays
                float[][] channelData = new float[channels][];
                for (int ch = 0; ch < channels; ch++)
                    channelData[ch] = new float[samplesRead / channels];

                for (int i = 0; i < samplesRead / channels; i++)
                {
                    for (int ch = 0; ch < channels; ch++)
                    {
                        channelData[ch][i] = interleavedBuffer[i * channels + ch];
                    }
                }

                // The amount of time this specific buffer represents in seconds
                double deltaTime = (double)e.BytesRecorded / capture.WaveFormat.AverageBytesPerSecond;

                // If you need it in milliseconds:
                double deltaTimeMs = deltaTime * 1000.0;
                AudioDataAvailable?.Invoke(channelData, deltaTime);
            };

            capture.StartRecording();
        }

        public void RestartAudioCapture()
        {
            capture.StopRecording();
            capture.Dispose();
            StartCapture();
        }

        ~AudioCaptureService()
        {
            capture.StopRecording();
            capture.Dispose();
        }
    }

    public class FFT
    {
        private AudioCaptureService capture;
        public int FFTLength { get; private set; }
        public double Power { get; private set; }
        public double PeakRecovery { get; private set; }
        public double Blur { get; private set; }
        public bool UseLog { get; private set; }
        public bool UseHammingWindow { get; private set; }
        public double FallRate { get; private set; }
        public EventHandler<double[]> OnFFTUpdate { get; set; }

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

        ~FFT()
        {
            Stop();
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

            capture?.AudioDataAvailable += AudioCaptureHandler;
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
                if (UseHammingWindow)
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
                double value = tempFFT[i] / (peak == 0 ? 1 : peak);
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
            if (isRunning)
                return this;
            capture?.AudioDataAvailable -= AudioCaptureHandler;
            return this;
        }
    }
}
