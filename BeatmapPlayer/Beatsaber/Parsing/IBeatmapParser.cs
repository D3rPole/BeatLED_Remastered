using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace BeatmapPlayer.Beatsaber.Parsing
{
    internal interface IBeatmapParser
    {
        public BeatmapInfo? ParseInfo(JsonElement root, string path, string key, BeatmapInfo info);

        public Beatmap? ParseDifficulty(JsonElement root, string path, BeatmapInfo beatmapInfo);
    }
}
