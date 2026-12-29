using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace BeatmapPlayer.Beatsaber.Parsing.V2
{
    internal class Info
    {
        public string _version { get; set; }
        public string _songName { get; set; }
        public string _sonhSubName { get; set; }
        public string _songAuthorName { get; set; }
        public string _levelAuthorName { get; set; }
        public float _beatsPerMinute { get; set; }
        public string _songFilename { get; set; }
        public string _coverImageFilename { get; set; }
        public string? _environmentName { get; set; }
        public string[]? _environmentNames { get; set; }
        public double _songTimeOffset { get; set; }
        public DifficultyBeatmapSet[] _difficultyBeatmapSets { get; set; }
        public ColorScheme[]? _colorSchemes { get; set; }
        public CustomData? _customData { get; set; }

        public BeatmapInfo ToBeatmapInfo(string path)
        {
            string key = Path.GetFileName(path).Split(" ")[0];

            var info = new BeatmapInfo();
            info.Key = key;
            info.Artist = _songAuthorName;
            info.Mapper = _levelAuthorName;
            info.Version = _version;
            info.Title = _songName;
            info.BPM = _beatsPerMinute;
            info.AudioFilePath = Path.Combine(path, _songFilename);
            info.BeatmapPath = path;
            info.ThumbnailPath = Path.Combine(path, _coverImageFilename); 
            info.EnvironmentName = (_environmentName ?? _environmentNames[0]) ?? "";
            info.SongTimeOffset = (long)(_songTimeOffset * 1000);

            info.Difficulties = new();
            foreach(var diffSet in _difficultyBeatmapSets)
            {
                foreach(var diff in diffSet._difficultyBeatmaps)
                {
                    Beatsaber.Difficulty diffInfo = new();
                    diffInfo.DifficultyPath = Path.Combine(path, diff._beatmapFilename);
                    diffInfo.Name = $"{diffSet._beatmapCharacteristicName} - {diff._difficulty}";
                    diffInfo.BeatmapInfo = info;
                    diffInfo.Requirements = diff._customData?.Requirements ?? [];
                    diffInfo.Suggestions = diff._customData?.Suggestions ?? [];
                    info.Difficulties.Add(diffInfo);
                }
            }
            return info;
        }
    }

    public class DifficultyBeatmapSet
    {
        public string _beatmapCharacteristicName { get; set; }
        public DifficultyBeatmap[] _difficultyBeatmaps { get; set; }
    }

    public class DifficultyBeatmap
    {
        public string _difficulty { get; set; }
        public int _difficultyRank { get; set; }
        public string _beatmapFilename { get; set; }
        public CustomData? _customData { get; set; }

    }

    public class ColorScheme
    {
        public bool useOverride { get; set; }
        public ColorSchemeData colorSchemes { get; set; }
    }

    public class ColorSchemeData
    {
        public Color? environmentColor0 { get; set; }
        public Color? environmentColor1 { get; set; }
        public Color? environmentColor0Boost { get; set; }
        public Color? environmentColor1Boost { get; set; }
    }

    public class Color
    {
        public float r { get; set; }
        public float g { get; set; }
        public float b { get; set; }
        public float a { get; set; } = 1.0f;
    }

    public class CustomData
    {
        public Color? _envColorLeft { get; set; }
        public Color? _envColorRight { get; set; }
        public Color? _envColorLeftBoost { get; set; }
        public Color? _envColorRightBoost { get; set; }
        public string[]? _requirements { get; set; }
        public string[]? requirements { get; set; }

        public string[]? _suggestions { get; set; }
        public string[]? suggestions { get; set; }

        public string[] Requirements => _requirements ?? requirements ?? [];
        public string[] Suggestions => _suggestions ?? suggestions ?? [];
    }
}
