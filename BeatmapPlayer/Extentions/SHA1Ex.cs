using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace BeatmapPlayer.Extentions
{
    public static class SHA1Ex
    {
        /// <summary>
        /// Incrementally updates the SHA1 hash with the contents of the provided stream.
        /// This method DOES NOT call <see cref="HashAlgorithm.TransformFinalBlock"/>; the caller is expected to call that when all streams/blocks are supplied.
        /// </summary>
        /// <param name="sha1">The SHA1 instance to update.</param>
        /// <param name="stream">The stream to read and feed into the SHA1 instance.</param>
        public static void TransformStream(this SHA1 sha1, Stream stream)
        {
            if (sha1 is null) throw new ArgumentNullException(nameof(sha1));
            if (stream is null) throw new ArgumentNullException(nameof(stream));
            if (!stream.CanRead) throw new ArgumentException("Stream must be readable.", nameof(stream));

            // Buffer size chosen to be modest and efficient for file IO.
            Span<byte> buffer = stackalloc byte[8192];
            int bytesRead;
            while ((bytesRead = stream.Read(buffer)) > 0)
            {
                // TransformBlock requires a byte[]; use a rented array when the read size is larger than the span.
                // For simplicity and safety allocate a small managed array for each chunk read.
                // This avoids pinning and works for typical usage.
                byte[] chunk = buffer.Slice(0, bytesRead).ToArray();
                sha1.TransformBlock(chunk, 0, bytesRead, null, 0);
            }
        }

        /// <summary>
        /// Generic overload for any <see cref="HashAlgorithm"/> so callers using the base type can use the extension as well.
        /// </summary>
        /// <param name="hash">The hash algorithm instance to update.</param>
        /// <param name="stream">The stream to read and feed into the hash instance.</param>
        public static void TransformStream(this HashAlgorithm hash, Stream stream)
        {
            if (hash is null) throw new ArgumentNullException(nameof(hash));
            if (stream is null) throw new ArgumentNullException(nameof(stream));
            if (!stream.CanRead) throw new ArgumentException("Stream must be readable.", nameof(stream));

            Span<byte> buffer = stackalloc byte[8192];
            int bytesRead;
            while ((bytesRead = stream.Read(buffer)) > 0)
            {
                byte[] chunk = buffer.Slice(0, bytesRead).ToArray();
                hash.TransformBlock(chunk, 0, bytesRead, null, 0);
            }
        }
    }
}
