using System.Diagnostics;

namespace BeatLED_Remastered.Services
{
    /// <summary>
    /// Turns the captured audio into values effects can use directly: band levels, beats and a logarithmic
    /// spectrum, all 0..1 and independent of the playback volume. One instance per effect instance; call
    /// <see cref="Update"/> once per frame, then read the properties.
    /// </summary>
    public sealed class AudioAnalyzer : IDisposable
    {
        private const int FFTLength = 1024;
        private const int BandCount = 32;
        private const double MinFrequency = 40;
        private const double MaxFrequency = 12000;

        /// <summary>Loopback capture delivers nothing at all while no sound plays; after this long it counts as silence.</summary>
        private const double SilenceAfterSeconds = 0.15;
        /// <summary>Seconds in which the volume normalization forgets a loud passage (to 1/e).</summary>
        private const double GainMemorySeconds = 8;
        /// <summary>Loudness that is never amplified to full level, so noise stays dark.</summary>
        private const double NoiseFloor = 0.0005;
        private const double MinBeatIntervalSeconds = 0.2;

        private sealed record Block(double[] Magnitudes, int SampleRate, long Timestamp);

        // Written by the audio capture thread, read by the render loop. Swapped whole, so no lock is needed.
        private volatile Block? latest;
        private FFT? fft;

        private readonly AutoGain levelGain = new(), bassGain = new(), midGain = new(), trebleGain = new(), spectrumGain = new();
        private readonly double[] bands = new double[BandCount];
        private double bassAverage;
        private double previousBass;
        private double secondsSinceBeat = MinBeatIntervalSeconds;
        private double level, bassLevel, midLevel, trebleLevel, tone;
        private double idleTime;

        /// <summary>Multiplies all levels and makes beats easier to trigger. 1 is neutral.</summary>
        public double Sensitivity { get; set; } = 1;
        /// <summary>Seconds a level needs to fall to 1/e. Levels rise immediately.</summary>
        public double ReleaseSeconds { get; set; } = 0.18;

        /// <summary>
        /// How much of a slow, made-up sound to mix in, 0..1. It keeps an effect alive while no music plays. It has no
        /// beats.
        /// </summary>
        public double Idle { get; set; }

        /// <summary>Overall loudness.</summary>
        public double Level => Mix(level, 0.45, 0.25, 7);
        /// <summary>40 - 160 Hz: kick and bass.</summary>
        public double Bass => Mix(bassLevel, 0.6, 0.2, 9);
        /// <summary>160 - 2000 Hz: voices and most instruments.</summary>
        public double Mid => Mix(midLevel, 0.4, 0.2, 11);
        /// <summary>2000 - 12000 Hz: hi-hats, cymbals, consonants.</summary>
        public double Treble => Mix(trebleLevel, 0.5, 0.15, 5);
        /// <summary>Where the energy sits in the spectrum: 0 dull and bassy, 1 bright. Keeps its value in silence.</summary>
        public double Tone => tone + (Wave(0.5, 0.45, 13) - tone) * Idle;
        /// <summary>True for exactly one frame when a beat hits.</summary>
        public bool IsBeat { get; private set; }

        /// <summary>The louder one of the music and the made-up sound.</summary>
        private double Mix(double music, double middle, double swing, double seconds) =>
            Idle > 0 ? Math.Max(music, Idle * Wave(middle, swing, seconds)) : music;

        private double Wave(double middle, double swing, double seconds) =>
            middle + swing * Math.Sin(2 * Math.PI * idleTime / seconds);

        /// <summary>Starts listening to the captured audio.</summary>
        public AudioAnalyzer Start()
        {
            if (fft is not null)
                return this;
            fft = new FFT()
                .SetLength(FFTLength)
                .SetPower(1)
                .EnableHannWindow(true)
                .EnablePeakNormalization(false);
            fft.OnFFTUpdate += OnFFTUpdate;
            fft.Start();
            return this;
        }

        private void OnFFTUpdate(object? sender, double[] magnitudes)
        {
            if (sender is FFT source)
                latest = new Block(magnitudes, source.SampleRate, Stopwatch.GetTimestamp());
        }

        /// <summary>Advances to the current audio. Call once per frame.</summary>
        public void Update(double deltaSeconds)
        {
            idleTime = Environment.TickCount64 / 1000.0; // the same for all segments
            var block = latest;
            if (block is not null && (block.SampleRate <= 0 || Stopwatch.GetElapsedTime(block.Timestamp).TotalSeconds > SilenceAfterSeconds))
                block = null;

            double release = Math.Exp(-deltaSeconds / Math.Max(ReleaseSeconds, 0.001));
            double bass = Normalize(bassGain, block, 40, 160, deltaSeconds);

            DetectBeat(bass, deltaSeconds);
            bassLevel = Math.Max(bass, bassLevel * release);
            midLevel = Math.Max(Normalize(midGain, block, 160, 2000, deltaSeconds), midLevel * release);
            trebleLevel = Math.Max(Normalize(trebleGain, block, 2000, MaxFrequency, deltaSeconds), trebleLevel * release);
            level = Math.Max(Normalize(levelGain, block, MinFrequency, MaxFrequency, deltaSeconds), level * release);
            UpdateSpectrum(block, release, deltaSeconds);
        }

        /// <summary>Spectrum at a position from 0 (bass) to 1 (treble), logarithmic like hearing.</summary>
        public double GetSpectrum(double position)
        {
            double band = Math.Clamp(position, 0, 1) * (BandCount - 1);
            int lower = (int)band;
            int upper = Math.Min(lower + 1, BandCount - 1);
            return bands[lower] + (bands[upper] - bands[lower]) * (band - lower);
        }

        /// <summary>A beat is a bass level that jumps clearly above its recent average.</summary>
        private void DetectBeat(double bass, double deltaSeconds)
        {
            secondsSinceBeat += deltaSeconds;
            double threshold = bassAverage * (1 + 0.4 / Math.Max(Sensitivity, 0.1)) + 0.1;
            IsBeat = bass > threshold && bass > previousBass && secondsSinceBeat >= MinBeatIntervalSeconds;
            if (IsBeat)
                secondsSinceBeat = 0;

            previousBass = bass;
            bassAverage += (bass - bassAverage) * (1 - Math.Exp(-deltaSeconds / 0.4));
        }

        private void UpdateSpectrum(Block? block, double release, double deltaSeconds)
        {
            Span<double> values = stackalloc double[BandCount];
            double max = 0, sum = 0, weighted = 0;
            if (block is not null)
            {
                double ratio = Math.Pow(MaxFrequency / MinFrequency, 1.0 / BandCount);
                double from = MinFrequency;
                for (int i = 0; i < BandCount; i++, from *= ratio)
                {
                    // Music gets quieter towards the treble; the tilt evens that out.
                    values[i] = Magnitude(block, from, from * ratio) * Math.Sqrt(from / 1000);
                    max = Math.Max(max, values[i]);
                    sum += values[i];
                    weighted += values[i] * i / (BandCount - 1);
                }
            }

            double gain = spectrumGain.Next(max, deltaSeconds) * Sensitivity;
            for (int i = 0; i < BandCount; i++)
                bands[i] = Math.Max(Math.Min(values[i] * gain, 1), bands[i] * release);

            if (max > NoiseFloor)
            {
                // The center of real music moves in a narrow middle range; stretch it to 0..1.
                double center = Math.Clamp((weighted / sum - 0.2) / 0.55, 0, 1);
                tone += (center - tone) * (1 - Math.Exp(-deltaSeconds / 0.08));
            }
        }

        private double Normalize(AutoGain gain, Block? block, double from, double to, double deltaSeconds)
        {
            double value = block is null ? 0 : Magnitude(block, from, to);
            return Math.Min(value * gain.Next(value, deltaSeconds) * Sensitivity, 1);
        }

        /// <summary>Energy between two frequencies. Ranges narrower than one FFT bin are interpolated.</summary>
        private static double Magnitude(Block block, double from, double to)
        {
            double binWidth = (double)block.SampleRate / block.Magnitudes.Length;
            int lastBin = block.Magnitudes.Length / 2 - 1; // the upper half mirrors the lower one
            int first = (int)Math.Ceiling(from / binWidth);
            int last = Math.Min((int)(to / binWidth), lastBin);
            if (first > lastBin)
                return 0;

            if (last <= first)
            {
                double bin = Math.Min((from + to) / 2 / binWidth, lastBin - 1);
                int lower = (int)bin;
                return block.Magnitudes[lower] + (block.Magnitudes[lower + 1] - block.Magnitudes[lower]) * (bin - lower);
            }

            double energy = 0;
            for (int i = first; i <= last; i++)
                energy += block.Magnitudes[i] * block.Magnitudes[i];
            return Math.Sqrt(energy);
        }

        public void Dispose()
        {
            if (fft is null)
                return;
            fft.OnFFTUpdate -= OnFFTUpdate;
            fft.Dispose();
            fft = null;
        }

        /// <summary>Gain that brings the loudest recent value to 1.</summary>
        private sealed class AutoGain
        {
            private double peak;

            public double Next(double value, double deltaSeconds)
            {
                peak = Math.Max(Math.Max(value, peak * Math.Exp(-deltaSeconds / GainMemorySeconds)), NoiseFloor);
                return 1 / peak;
            }
        }
    }
}
