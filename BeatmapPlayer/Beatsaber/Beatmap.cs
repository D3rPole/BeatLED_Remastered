using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using BeatmapPlayer.Beatsaber.Parsing;

namespace BeatmapPlayer.Beatsaber
{
    public class Beatmap
    {
        public BeatmapLightEvent[] BeatmapLightEvents = Array.Empty<BeatmapLightEvent>();
        public BeatmapInfo BeatmapInfo = new BeatmapInfo();
        public string DifficultyName = "";
        public string Version = "1.0.0";
        public Boolean IsChroma = false;
    }

    public class BeatmapInfo
    {
        public string Key = "";
        public string Title = "";
        public string? Artist;
        public string? Mapper;


        public float BPM;
        public string AudioFilePath = "";
        public string BeatmapPath = "";
        public string ThumbnailPath = "";
        public string ThumbnailBase64 => field ??= CreateBase64Thumbnail();
        public bool NotDownloaded;

        public List<DifficultyInfo>? Difficulties;
        public string EnvironmentName = "DefaultEnvironment";
        public long SongTimeOffset = 0;

        public event EventHandler BeatmapInfoUpdate;

        private string CreateBase64Thumbnail()
        {
            if (!File.Exists(ThumbnailPath))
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

    public class DifficultyInfo
    {
        public string Name = "";
        public string DifficultyPath = "";
        public BeatmapInfo? BeatmapInfo;
        public Beatmap? Beatmap;

        public void Parse()
        {
            if(Beatmap is not null)
                return;
            if(BeatmapInfo is null)
                return;
            Beatmap = BeatmapParser.ParseDifficulty(DifficultyPath, BeatmapInfo);
        }

        public override string ToString()
        {
            return Name;
        }
    }
}
