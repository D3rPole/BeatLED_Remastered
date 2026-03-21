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
            return null; 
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
        public string songFileName { get; set; }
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
    }
    public class BeatmapAuthors
    {
        public string[] mappers { get; set; }
        public string[] lighters { get; set; }
    }
}
