using System.Buffers.Binary;

namespace BeatmapPlayer.Beatsaber
{
    /// <summary>
    /// Where each moment of an Ogg Vorbis song is in its file. VLC jumps to time * bitrate, and the bitrate is only
    /// what the header promises, so it misses by up to 20 seconds. The time it reports afterwards is right.
    /// </summary>
    public sealed class OggSeekIndex
    {
        private readonly List<(double Seconds, long Offset)> pages = [];
        private readonly long length;
        private int nominalBitrate;

        private OggSeekIndex(long length) => this.length = length;

        /// <returns>Null if the file is not Ogg Vorbis.</returns>
        public static OggSeekIndex? Read(string path) => Read(File.ReadAllBytes(path));

        public static OggSeekIndex? Read(ReadOnlySpan<byte> file)
        {
            // Page: "OggS", version, flags, granule position (8), serial, sequence, checksum, number of segments and their sizes.
            const int headerLength = 27;
            var index = new OggSeekIndex(file.Length);
            int sampleRate = 0;
            int at = 0;
            while (at + headerLength <= file.Length && file[at..].StartsWith("OggS"u8))
            {
                int segments = file[at + 26];
                int start = at + headerLength + segments;
                if (start > file.Length)
                    break;
                int size = 0;
                foreach (byte segment in file.Slice(at + headerLength, segments))
                    size += segment;
                if (sampleRate == 0)
                {
                    // The first packet: type 1, "vorbis", version (4), channels, sample rate (4), highest and nominal bitrate (4 each).
                    if (size < 24 || start + 24 > file.Length || !file.Slice(start + 1, 6).SequenceEqual("vorbis"u8))
                        return null;
                    sampleRate = BinaryPrimitives.ReadInt32LittleEndian(file[(start + 12)..]);
                    index.nominalBitrate = BinaryPrimitives.ReadInt32LittleEndian(file[(start + 20)..]);
                    if (sampleRate <= 0)
                        return null;
                }
                // The position at the end of the page, -1 if no packet ends in it.
                long samples = BinaryPrimitives.ReadInt64LittleEndian(file[(at + 6)..]);
                at = start + size;
                if (samples > 0)
                    index.pages.Add(((double)samples / sampleRate, at));
            }
            return index.pages.Count > 1 ? index : null;
        }

        /// <summary>The time to ask VLC for, so that it plays from <paramref name="timeMs"/>.</summary>
        public long GetRequest(long timeMs, long durationMs)
        {
            double seconds = timeMs / 1000d;
            int next = pages.FindIndex(page => page.Seconds >= seconds);
            if (next < 0 || durationMs <= 0)
                return timeMs;
            var before = next > 0 ? pages[next - 1] : (Seconds: 0, Offset: 0);
            var after = pages[next];
            double part = after.Seconds > before.Seconds ? (seconds - before.Seconds) / (after.Seconds - before.Seconds) : 0;
            double offset = before.Offset + part * (after.Offset - before.Offset);
            // VLC takes the real average if it is higher than the header says.
            double bytesPerMs = Math.Max(nominalBitrate / 8000d, (double)length / durationMs);
            return (long)(offset / bytesPerMs);
        }
    }
}
