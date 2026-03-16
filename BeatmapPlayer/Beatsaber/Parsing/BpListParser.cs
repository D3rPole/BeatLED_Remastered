using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using BeatLED.Beatsaber;

namespace BeatmapPlayer.Beatsaber.Parsing
{
    internal class BpListParser
    {
        public static BeatmapPlaylist? ParseBpList(string path)
        {
            try
            {
                if (File.Exists(path) == false) return null;
                string InfoJSON = File.ReadAllText(path);
                return JsonSerializer.Deserialize<BeatmapPlaylist>(InfoJSON);
            }
            catch (Exception e)
            {
                return null;
            }
        }

        public static void SaveToBpList(string path, BeatmapPlaylist playlist)
        {

        }
    }
}
