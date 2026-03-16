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
    }

    public class PlaylistItem
    {
        public string songName { get; set; }
        public string key { get; set; }
        public string hash { get; set; }
        public string levelid { get; set; }
    }
}
