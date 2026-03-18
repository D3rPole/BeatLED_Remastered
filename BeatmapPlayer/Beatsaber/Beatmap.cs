using BeatmapPlayer.Beatsaber.Parsing;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using static System.Net.WebRequestMethods;

namespace BeatmapPlayer.Beatsaber
{
    public class BeatmapInfo
    {
        public string Key = "";
        public string Title = "";
        public string? Artist;
        public string? Mapper;
        public string Hash
        {
            get
            {
                if(field is null)
                {
                    List<byte> bytes = System.IO.File.ReadAllBytes(Path.Combine(BeatmapPath, "Info.dat")).ToList();
                    foreach(Difficulty diff in Difficulties)
                    {
                        bytes.AddRange(System.IO.File.ReadAllBytes(diff.DifficultyPath));
                    }
                    using var sha1 = SHA1.Create();
                    var buffer = new byte[8192];

                    sha1.TransformBlock(bytes.ToArray(), 0, bytes.Count(), null, 0);

                    sha1.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                    return ByteToHexBitFiddle(sha1.Hash).ToUpper();
                }
                return field;
            }
        }

        private string ByteToHexBitFiddle(byte[] bytes)
        {
            char[] c = new char[bytes.Length * 2];
            int b;
            for (int i = 0; i < bytes.Length; i++)
            {
                b = bytes[i] >> 4;
                c[i * 2] = (char)(55 + b + (((b - 10) >> 31) & -7));
                b = bytes[i] & 0xF;
                c[i * 2 + 1] = (char)(55 + b + (((b - 10) >> 31) & -7));
            }
            return new string(c);
        }

        public float BPM;
        public string AudioFilePath = "";
        public string BeatmapPath = "";
        public string ThumbnailPath = "";
        public string ThumbnailBase64 => field ??= CreateBase64Thumbnail();
        public bool NotDownloaded;

        public List<Difficulty>? Difficulties;
        public string EnvironmentName = "DefaultEnvironment";
        public long SongTimeOffset = 0;

        public event EventHandler BeatmapInfoUpdate;

        private string CreateBase64Thumbnail()
        {
            if (!System.IO.File.Exists(ThumbnailPath))
                return null;
            byte[] imageArray = System.IO.File.ReadAllBytes(ThumbnailPath);
            return Convert.ToBase64String(imageArray);
        }

        public Color Color0 = new Color(0.8f, 0, 0);
        public Color Color1 = new Color(0, 0, 0.8f);

        public Color Color0Boost = new Color(1, 0, 0);
        public Color Color1Boost = new Color(0, 0, 1);

        public override bool Equals(object? obj)
        {
            if (obj is not BeatmapInfo other)
                return false;

            if (string.IsNullOrEmpty(this.Key) || string.IsNullOrEmpty(other.Key))
                return false;

            return this.Key == other.Key;
        }

        public override int GetHashCode()
        {
            return string.IsNullOrEmpty(Key) ? 0 : Key.GetHashCode();
        }
    }

    public class Difficulty
    {
        public BeatmapLightEvent[] BeatmapLightEvents;
        public string Name = "";
        public string DifficultyPath = "";
        public BeatmapInfo? BeatmapInfo;
        public bool IsChroma { get; set; }
        public string Version { get; set; }

        public Difficulty Parse()
        {
            return BsParser.ParseDifficulty(DifficultyPath, this);
        }

        public override string ToString()
        {
            return Name;
        }
    }
}
