using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection.Metadata.Ecma335;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Input;
using BeatLED.Beatsaber;
using Newtonsoft.Json;

namespace BeatmapPlayer.Beatsaber.Parsing
{
    public class BsParser
    {
        public static bool IsValidHex(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return false;

            var hexPattern = @"^(0x)?[0-9a-fA-F]+$";
            return Regex.IsMatch(input, hexPattern);
        }
        // for reference: https://bsmg.wiki/mapping/map-format/info.html

        public static BeatmapInfo? GetBeatmapInfo(string path, BeatmapInfo info) {
            string infoDatPath = Path.Combine(path, "Info.dat");
            if (File.Exists(infoDatPath) == false) return null;
            string InfoJSON = File.ReadAllText(infoDatPath);
            JsonDocument InfoJsonObject = JsonDocument.Parse(InfoJSON);

            JsonElement root = InfoJsonObject.RootElement;
            string? version = "2.0.0";
            if (root.TryGetProperty("_version", out JsonElement ver) || root.TryGetProperty("version", out ver))
            {
                version = ver.GetString();
            }
            string key = Path.GetFileName(path).Split(" ")[0];
            if (!IsValidHex(key))
            {
                key = "";
            }
            IBeatmapParser beatmapParser = null;
            switch(version[0])
            {
                case '2': beatmapParser = new BeatmapV2Parser(); break;
                case '4': beatmapParser = new BeatmapV4Parser(); break;
            };
            return beatmapParser?.ParseInfo(root, path, key, info);
        }

        public static BeatmapInfo? GetBeatmapInfo(string path)
        {
            return GetBeatmapInfo(path, new BeatmapInfo());
        }

        public static BeatmapPlaylist ScanForBeatmaps(string path)
        {
            BeatmapPlaylist playlist = new BeatmapPlaylist();
            foreach (string directory in Directory.GetDirectories(path))
            {
                BeatmapInfo? info = GetBeatmapInfo(directory);
                if (info != null)
                {
                    playlist.AddBeatmap(info);
                }
            }
            return playlist;
        }

        public static Beatmap? ParseDifficulty(string path, BeatmapInfo beatmapInfo)
        {
            if (File.Exists(path) == false) return null;
            string InfoJSON = File.ReadAllText(path);
            JsonDocument InfoJsonObject = JsonDocument.Parse(InfoJSON);

            JsonElement root = InfoJsonObject.RootElement;
            string? version = "2.0.0";

            if (root.TryGetProperty("_version", out JsonElement ver) || root.TryGetProperty("version", out ver))
            {
                version = ver.GetString();
            }

            IBeatmapParser beatmapParser = null;
            switch (version[0])
            {
                case '2': beatmapParser = new BeatmapV2Parser(); break;
                case '3': beatmapParser = new BeatmapV3Parser(); break;
                case '4': beatmapParser = new BeatmapV4Parser(); break;
            }
            ;
            return beatmapParser?.ParseDifficulty(root, path, beatmapInfo);
        }
    }
}
