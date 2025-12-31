using BeatLED_Remastered.Connectivity.WLED;
using NAudio.Dsp;
using NAudio.Wave;

namespace BeatLED_Remastered.Effects.FFT
{
    public class FFTEffect : BaseEffect
    {
        public override string Name => "FFT";

        public override string Description => "FFT Based Effect";

        public override string Type => "Audio reactive";

        public override Type ConfigComponent => typeof(FFTConfig);

        private float[] leftChannel;
        private byte[] rightChannel;
        private WaveInEvent waveIn;

        public FFTEffect()
        {
            StartAudioCapture();
        }

        ~FFTEffect()
        {
            Dispose();
        }

        private void StartAudioCapture()
        {
            waveIn = new WaveInEvent();
            // Define the format: 44.1kHz, 16-bit, 1 channel (Mono)
            waveIn.WaveFormat = new WaveFormat(44100, 16, 1);
            waveIn.BufferMilliseconds = 30;

            waveIn.DataAvailable += (s, a) =>
            {
                leftChannel = new float[a.BytesRecorded / 2];
                // Interpret the byte array as 16-bit samples
                for (int i = 0; i < a.BytesRecorded; i += 2)
                {
                    // Convert two bytes into one 16-bit signed integer (short)
                    short sample = BitConverter.ToInt16(a.Buffer, i);

                    // Normalize to a float between -1.0 and 1.0
                    float sample32 = sample / 32768f;

                    // Use your data here (e.g., visualize it or process it)
                    leftChannel[i / 2] = sample32;
                }
            };

            waveIn.StartRecording();

        }

        private void Dispose()
        {
            waveIn.StopRecording();
            waveIn.Dispose();
            //capture.StopRecording();
            //capture.Dispose();
        }

        public override IEffect Clone()
        {
            return new FFTEffect();
        }

        public override byte[] Render(WLED.Segment segment)
        {
            byte[] rgbs = new byte[segment.Length * 3];
            if (leftChannel == null) return rgbs;

            // 1. Prepare your data (must be a power of 2)
            int fftLength = 1024;
            int m = (int)Math.Log(fftLength, 2); // Exponent (2^10 = 1024)
            Complex[] fftBuffer = new Complex[fftLength];

            // 2. Fill the buffer with your audio samples
            for (int i = 0; i < fftLength; i++)
            {
                // Real part = audio sample, Imaginary part = 0
                fftBuffer[i].X = leftChannel[i];
                fftBuffer[i].Y = 0;
            }

            // 3. Execute the FFT (true = forward transform)
            FastFourierTransform.FFT(true, m, fftBuffer);

            // 4. The 'fftBuffer' now contains the frequency data
            // To get the magnitude of a frequency bin:

            for (int i = 0; i < rgbs.Length / 3; i += 1)
            {
                double magnitude = Math.Sqrt(fftBuffer[i].X * fftBuffer[i].X + fftBuffer[i].Y * fftBuffer[i].Y);

                rgbs[segment.Reverse ? (segment.Length - 1) * 3 - i * 3 : i * 3] = (byte)(magnitude * 25500);
            }
            return rgbs;
        }
    }
}
