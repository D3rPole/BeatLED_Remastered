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
            if (File.Exists(path) == false) return null;
            return null;

            string InfoJSON = File.ReadAllText(path);
            JsonDocument InfoJsonObject = JsonDocument.Parse(InfoJSON);
            JsonElement root = InfoJsonObject.RootElement;

            try
            {
                BeatmapPlaylist playlist = new BeatmapPlaylist();
                playlist.PlaylistTitle = root.GetProperty("playlistTitle").ToString();
                playlist.PlaylistAuthor = root.GetProperty("playlistAuthor").ToString();
                if(root.TryGetProperty("playlistDescription", out var descriptionElement)){
                    playlist.PlaylistDescription = descriptionElement.ToString();
                }

                if (root.TryGetProperty("image", out var imageElement))
                {
                    playlist.Base64Thumbnail = imageElement.ToString();
                }

                JsonElement songs = root.GetProperty("songs");

                foreach (JsonElement song in songs.EnumerateArray())
                {
                    try
                    {
                        var beatmap = new BeatmapInfo();
                        beatmap.Key = song.GetProperty("key").GetString() ?? "";
                        beatmap.Title = song.GetProperty("songName").GetString() ?? "";
                        beatmap.Mapper = song.GetProperty("levelAuthorName").GetString();
                        beatmap.NotDownloaded = true;
                        
                        playlist.AddBeatmap(beatmap);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine(ex.ToString());
                    }

                }

                return playlist;
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                return null;
            }
        }

        public static void SaveToBpList(string path, BeatmapPlaylist playlist)
        {

        }
    }
}
