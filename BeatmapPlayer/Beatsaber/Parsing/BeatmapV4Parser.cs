using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace BeatmapPlayer.Beatsaber.Parsing
{
    class BeatmapV4Parser : IBeatmapParser
    {
        public Beatmap? ParseDifficulty(JsonElement root, string path, BeatmapInfo beatmapInfo)
        {
            throw new NotImplementedException();
        }

        public BeatmapInfo? ParseInfo(JsonElement root, string path, string key, BeatmapInfo info)
        {
            throw new NotImplementedException();
        }
    }
}
