using BeatmapPlayer.Beatsaber.Parsing.V2;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace BeatmapPlayer.Beatsaber.Parsing.V4
{
    internal class Info
    {
        public string version { get; set; }
        public string coverImageFilename { get; set; }
        public string[] environmentNames { get; set; }
        public Song song { get; set; }
        public Audio audio { get; set; }
        public ColorScheme[] colorSchemes { get; set; }
        public DifficultyBeatmap[] difficultyBeatmaps { get; set; }

        public BeatmapInfo? ToBeatmapInfo(string path)
        {
            string key = Path.GetFileName(path).Split(" ")[0];

            var info = new BeatmapInfo();
            info.Key = key;
            info.Artist = song.author;
            info.Title = song.title;
            info.Version = version;
            info.Mapper = string.Join(",", difficultyBeatmaps.Select(d => $"{string.Join(",", d.beatmapAuthors.mappers)},{string.Join(",", d.beatmapAuthors.lighters)}"));
            info.BPM = audio.bpm;
            info.AudioFilePath = Path.Combine(path, audio.songFilename);
            info.BeatmapPath = path;
            info.ThumbnailPath = Path.Combine(path, coverImageFilename);
            info.EnvironmentName = environmentNames[0] ?? "";
            info.SongTimeOffset = 0;
            info.AudioDataFile = Path.Combine(path, audio.audioDataFilename);

            info.Difficulties = new();
            foreach (var diff in difficultyBeatmaps)
            {
                Beatsaber.Difficulty diffInfo = new();
                diffInfo.DifficultyPath = Path.Combine(path, diff.beatmapDataFilename);
                diffInfo.LightShowFilePath = Path.Combine(path, diff.lightshowDataFilename);
                diffInfo.Name = $"{diff.characteristic} - {diff.difficulty}";
                diffInfo.BeatmapInfo = info;
                diffInfo.Requirements = (diff.requirements ?? [])
                    .Concat(diff.customData?.Requirements ?? [])
                    .Concat(diff._customData?.Requirements ?? [])
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                diffInfo.Suggestions = [.. diff.customData?.Suggestions ?? [], .. diff._customData?.Suggestions ?? []];
                info.Difficulties.Add(diffInfo);
            }
           //return null;
            return info;
        }
    }

    public class Song
    {
        public string title { get; set; }
        public string subTitle { get; set; }
        public string author { get; set; }
    }
    public class Audio
    {
        public string songFilename { get; set; }
        public string audioDataFilename { get; set; }
        public float bpm { get; set; }
    }
    public class ColorScheme
    {
        public bool useOverride { get; set; }
        public string colorSchemeName { get; set; }
        public string environmentColor0 { get; set; }
        public string environmentColor1 { get; set; }
        public string environmentColor0Boost { get; set; }
        public string environmentColor1Boost { get; set; }

    }
    public class DifficultyBeatmap
    {
        public string characteristic { get; set; }
        public string difficulty { get; set; }
        public string beatmapDataFilename { get; set; }
        public string lightshowDataFilename { get; set; }
        public BeatmapAuthors beatmapAuthors { get; set; }
        public string[] requirements { get; set; } = [];
        public global::BeatmapPlayer.Beatsaber.Parsing.V2.CustomData? customData { get; set; }
        public global::BeatmapPlayer.Beatsaber.Parsing.V2.CustomData? _customData { get; set; }
    }
    public class BeatmapAuthors
    {
        public string[] mappers { get; set; }
        public string[] lighters { get; set; }
    }
}
