using LibVLCSharp.Shared;

namespace BeatmapPlayer.Beatsaber
{
    /// <summary>
    /// A song file in memory. Opening one on a network drive takes up to seconds, so whoever knows the next song early
    /// reads it before it is played.
    /// </summary>
    public sealed class LoadedSong
    {
        private readonly byte[] file;
        internal OggSeekIndex? SeekIndex { get; }

        private LoadedSong(byte[] file)
        {
            this.file = file;
            SeekIndex = OggSeekIndex.Read(file);
        }

        public static async Task<LoadedSong> ReadAsync(string path, CancellationToken ct = default) => new(await File.ReadAllBytesAsync(path, ct));

        /// <summary>For VLC. Must be disposed after the media that uses it.</summary>
        internal StreamMediaInput Open() => new(new MemoryStream(file, writable: false));

        private const string TempName = "beatled-song-";

        private static readonly Lazy<LibVLC> decoder = new(() =>
        {
            // Left over if the app was closed while it decoded a song.
            foreach (string old in Directory.GetFiles(Path.GetTempPath(), $"{TempName}*.wav"))
            {
                try
                {
                    File.Delete(old);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // In use by another app.
                }
            }
            return new LibVLC("--quiet");
        });

        /// <summary>Decodes the whole song to mono at its own sample rate, much faster than real time and without playing it.</summary>
        /// <exception cref="InvalidDataException">VLC cannot decode it.</exception>
        public (float[] Samples, int SampleRate) Decode(CancellationToken ct = default)
        {
            var vlc = decoder.Value;
            string wav = Path.Combine(Path.GetTempPath(), $"{TempName}{Guid.NewGuid():N}.wav");
            try
            {
                using var input = Open();
                using (var media = new Media(vlc, input))
                using (var player = new MediaPlayer(vlc))
                using (var finished = new ManualResetEventSlim())
                {
                    media.AddOption(":no-sout-video");
                    media.AddOption($":sout=#transcode{{acodec=s16l,channels=1}}:std{{access=file,mux=wav,dst='{wav}'}}");
                    void Finish(object? sender, EventArgs e) => finished.Set();
                    player.EndReached += Finish;
                    player.EncounteredError += Finish;
                    player.Play(media);
                    try
                    {
                        if (!finished.Wait(TimeSpan.FromMinutes(2), ct))
                            throw new InvalidDataException("VLC did not finish decoding.");
                    }
                    finally
                    {
                        player.Stop(); // closes the file
                    }
                }
                return ReadWav(File.Exists(wav) ? File.ReadAllBytes(wav) : []);
            }
            finally
            {
                File.Delete(wav);
            }
        }

        private static (float[], int) ReadWav(byte[] wav)
        {
            const int headerLength = 44;
            if (wav.Length <= headerLength || BitConverter.ToInt16(wav, 22) != 1)
                throw new InvalidDataException("VLC could not decode this song.");
            var samples = new float[(wav.Length - headerLength) / 2];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = BitConverter.ToInt16(wav, headerLength + i * 2) / 32768f;
            return (samples, BitConverter.ToInt32(wav, 24));
        }
    }
}
