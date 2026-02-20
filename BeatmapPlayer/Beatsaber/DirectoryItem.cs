using BeatLED.Beatsaber;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace BeatmapPlayer.Beatsaber
{
    public interface IDirectoryItem
    {
        public string Name { get; }
    }
    public class BeatmapDirectoryItem : IDirectoryItem
    {
        public string Name { get; }
        public BeatmapDirectory Directory { get; }
        public BeatmapDirectoryItem(string name, BeatmapDirectory directory)
        {
            Name = name;
            Directory = directory;
        }
    }

    public class PlaylistDirectoryItem : IDirectoryItem
    {
        public string Name { get; }
        public BeatmapPlaylist Playlist { get; }
        public PlaylistDirectoryItem(string name, BeatmapPlaylist playlist)
        {
            Name = name;
            Playlist = playlist;
        }
    }

    public class DirectoryDirectoryItem : IDirectoryItem
    {
        public string Name { get; }
        public BeatmapDirectory Directory { get; }
        public DirectoryDirectoryItem(string name, BeatmapDirectory directory)
        {
            Name = name;
            Directory = directory;
        }
    }
}
