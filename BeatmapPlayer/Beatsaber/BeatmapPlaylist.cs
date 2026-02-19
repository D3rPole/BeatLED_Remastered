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
        public IEnumerable<BeatmapInfo> Beatmaps
        {
            get { return beatmaps; }
        }
        private List<BeatmapInfo> beatmaps = new();
        private Dictionary<string, BeatmapInfo> beatmapDict = new();
        public string PlaylistTitle = string.Empty;
        public string PlaylistDescription = string.Empty;
        public string PlaylistAuthor = string.Empty;
        public string Base64Thumbnail = string.Empty;

        public int BeatmapsToDownload;
        public int BeatmapsDownloaded;
        public event EventHandler<Tuple<int, int>> BeatmapDownloadCountChanged; 
        public int Count
        {
            get { return beatmaps.Count; }
        }

        public BeatmapInfo SelectedBeatmap
        {
            get
            {
                return beatmaps[SelectedBeatmapIndex];
            }
        }
        public int SelectedBeatmapIndex;

        public BeatmapPlaylist(){}

        public BeatmapPlaylist(BeatmapPlaylist other)
        {
            beatmaps = new List<BeatmapInfo>(other.beatmaps);
            SelectedBeatmapIndex = other.SelectedBeatmapIndex;
        }

        public BeatmapPlaylist(IEnumerable<BeatmapInfo> beatmaps)
        {
            this.beatmaps.AddRange(beatmaps.Distinct());
            beatmapDict = this.beatmaps.ToDictionary(info => info.Key);
        }

        public bool ContainsKey(string key) {
            return beatmapDict.ContainsKey(key);
        }

        public BeatmapInfo? NextBeatmap()
        {
            if(beatmaps.Count == 0) return null;
            int counter = 0;
            do
            {
                if (counter > Count) return null; // abort when there is no downloaded beatmap in list
                SelectedBeatmapIndex++;
                if (SelectedBeatmapIndex >= beatmaps.Count)
                {
                    SelectedBeatmapIndex = 0;
                }

                counter++;
            } while (SelectedBeatmap.NotDownloaded);

            return beatmaps[SelectedBeatmapIndex];
        }

        public int IndexOf(BeatmapInfo beatmapInfo)
        {
            return beatmaps.IndexOf(beatmapInfo);
        }

        public void AddBeatmap(BeatmapInfo beatmap)
        {
            if (!beatmapDict.ContainsKey(beatmap.Key))
            {
                beatmapDict.Add(beatmap.Key, beatmap);
                beatmaps.Add(beatmap);
            }
            else
            {
                Debug.WriteLine(beatmap.Title + " couldn't be added (duplicate)");
            }
        }

        public BeatmapInfo? GetBeatmapFromKey(string key)
        {
            if(!beatmapDict.ContainsKey(key)) return null;
            return beatmapDict[key];
        }

        

        

        private void Info_BeatmapInfoUpdate(object? sender, EventArgs e)
        {
            BeatmapsDownloaded++;
            BeatmapDownloadCountChanged?.Invoke(this,
                new Tuple<int, int>(BeatmapsDownloaded, BeatmapsToDownload));
        }
    }
}
