using LibVLCSharp.Shared;
using System.Reflection;

namespace EnergyTest
{
    /// <summary>A decoded song: mono samples at the original sample rate, as the app hears it.</summary>
    public sealed record Song(float[] Samples, int SampleRate)
    {
        private static readonly Lazy<LibVLC> VLC = new(() =>
        {
            Core.Initialize(Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().First(a => a.Key == "LibVLC").Value);
            return new LibVLC("--quiet");
        });

        public double Seconds => (double)Samples.Length / SampleRate;

        /// <summary>Decodes any format VLC can play, much faster than real time.</summary>
        public static Song Load(string file)
        {
            string wav = Path.Combine(Path.GetTempPath(), $"beatled-energy-{Guid.NewGuid():N}.wav");
            try
            {
                using var media = new Media(VLC.Value, Path.GetFullPath(file), FromType.FromPath);
                media.AddOption(":no-sout-video");
                media.AddOption($":sout=#transcode{{acodec=s16l,channels=1}}:std{{access=file,mux=wav,dst='{wav}'}}");
                using var player = new MediaPlayer(media);
                using var finished = new ManualResetEventSlim();
                player.EndReached += (_, _) => finished.Set();
                player.EncounteredError += (_, _) => finished.Set();
                player.Play();
                if (!finished.Wait(TimeSpan.FromMinutes(1)))
                    throw new InvalidDataException("VLC did not finish decoding.");
                player.Stop(); // closes the file
                return Read(File.Exists(wav) ? File.ReadAllBytes(wav) : []);
            }
            finally
            {
                File.Delete(wav);
            }
        }

        private static Song Read(byte[] wav)
        {
            const int HeaderLength = 44;
            if (wav.Length <= HeaderLength || BitConverter.ToInt16(wav, 22) != 1)
                throw new InvalidDataException("VLC could not decode this file.");

            var samples = new float[(wav.Length - HeaderLength) / 2];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = BitConverter.ToInt16(wav, HeaderLength + i * 2) / 32768f;
            return new Song(samples, BitConverter.ToInt32(wav, 24));
        }
    }
}
