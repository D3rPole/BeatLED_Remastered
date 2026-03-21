using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace BeatmapPlayer.Beatsaber.Parsing.V2
{
    internal class Info
    {
        public string _version {  get; set; }
        public string _songName { get; set; }
        public string _sonhSubName { get; set; }
        public string _songAuthorName { get; set; }
        public string _levelAuthorName { get; set; }
        public int _beatPerMinute { get; set; }
        public string _songFileName { get; set; }
        public string _coverImageFileName { get; set; }
        public string _environmentName { get; set; }
        public DifficultyBeatmapSet[] _difficultyBeatmapSets { get; set; }
    }

    public class DifficultyBeatmapSet
    {
        public string _beatmapCharacteristicName { get; set; }
        public DifficultyBeatmap[] _difficultyBeatmapSets { get; set; }
    }

    public class DifficultyBeatmap
    {
        public string _difficulty {  get; set; }
        public int _difficultyRank { get; set; }
        public string _beatmapFilename { get; set; }
        
    }

    public class CustomData
    {

    }
}
