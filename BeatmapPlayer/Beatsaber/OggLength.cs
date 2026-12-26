using System.Buffers.Binary;

namespace BeatmapPlayer.Beatsaber;

/// <summary>Reads the length of an Ogg Vorbis file (.ogg, .egg) from its first and last page, without decoding it.</summary>
public static class OggLength
{
    // The last page is at most 65,307 bytes long.
    private const int TailSize = 1 << 16;

    /// <summary>Null if it is not a readable Ogg Vorbis file.</summary>
    public static double? ReadSeconds(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            Span<byte> head = stackalloc byte[512];
            head = head[..file.ReadAtLeast(head, head.Length, throwOnEndOfStream: false)];
            int identification = head.IndexOf("\u0001vorbis"u8);
            if (identification < 0 || identification + 16 > head.Length)
                return null;
            uint sampleRate = BinaryPrimitives.ReadUInt32LittleEndian(head[(identification + 12)..]);

            file.Position = Math.Max(0, file.Length - TailSize);
            var tail = new byte[TailSize];
            var end = tail.AsSpan(0, file.ReadAtLeast(tail, tail.Length, throwOnEndOfStream: false));
            int lastPage = end.LastIndexOf("OggS"u8);
            if (lastPage < 0 || lastPage + 14 > end.Length || sampleRate == 0)
                return null;
            // Number of samples up to the end of this page.
            long samples = BinaryPrimitives.ReadInt64LittleEndian(end[(lastPage + 6)..]);
            return samples > 0 ? (double)samples / sampleRate : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}
