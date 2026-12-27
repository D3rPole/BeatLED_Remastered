using BeatmapPlayer.Beatsaber;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;

namespace BeatLED.Beatsaber
{
    public class BeatmapPlaylist
    {
        
        public string playlistTitle { get; set; }
        public string playlistAuthor { get; set; }
        public string playlistDescription { get; set; }
        public string image { get; set; }
        public IEnumerable<PlaylistItem> songs { get; set; }

        /// <summary>When the file was last written, which is the time of the download unless it was edited since.</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public DateTime FileModified { get; set; }
    }

    public class PlaylistItem
    {
        public string songName { get; set; }
        public string key { get; set; }
        public string hash { get; set; }
        public string levelid { get; set; }

        /// <summary>Hash of the map, also taken from the level id if the playlist has no separate one. Empty for built-in songs.</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public string MapHash
        {
            get
            {
                const string Prefix = "custom_level_";
                if (!string.IsNullOrWhiteSpace(hash))
                    return hash.Trim();
                return levelid?.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) == true && levelid.Length >= Prefix.Length + 40
                    ? levelid.Substring(Prefix.Length, 40)
                    : "";
            }
        }
    }
}
