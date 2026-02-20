using BeatLED.Beatsaber;
using BeatmapPlayer.Beatsaber.Parsing;
using System.Diagnostics;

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

    public class BeatmapDirectory
    {
        public List<IDirectoryItem> Items { get; }
        public BeatmapDirectory? ParentDirectory { get; }

        public string DirectoryPath { get; }

        public BeatmapDirectory(string directoryPath)
        {
            if (!Directory.Exists(directoryPath))
            {
                throw new DirectoryNotFoundException(directoryPath);
            }
            DirectoryPath = directoryPath;
            ParentDirectory = null;
            PopulateDirectory(directoryPath, null);
        }

        /*public void ScanForPlaylists()
        {
            Playlists.Clear();
            foreach (string file in Directory.GetFiles(DirectoryPath, "*.bplist", SearchOption.TopDirectoryOnly))
            {
                BeatmapPlaylist? playlist = BpListParser.ParseBpList(file, DirectoryPath);
                if (playlist != null)
                {
                    Playlists.Add(playlist);
                }
            }

            foreach (BeatmapDirectory directory in BeatmapDirectories)
            {
                directory.ScanForPlaylists();
            }
        }*/

        /*public bool ContainsKey(string key)
        {
            if (DirectoryPlaylist.ContainsKey(key))
            {
                return true;
            }
            foreach(BeatmapDirectory directory in BeatmapDirectories)
            {
                if (directory.ContainsKey(key))
                {
                    return true;
                }
            }
            return false;
        }*/

        private BeatmapDirectory(string directoryPath, BeatmapDirectory? parent)
        {
            DirectoryPath = directoryPath;
            ParentDirectory = parent;
            PopulateDirectory(directoryPath, parent);
        }

        private void PopulateDirectory(string directoryPath, BeatmapDirectory? parent)
        {
            if (!Directory.Exists(directoryPath))
            {
                throw new DirectoryNotFoundException(directoryPath + " doesn't exist!");
            }

            string[] directories;

            try
            {
                directories = Directory.GetDirectories(directoryPath);
            }
            catch (UnauthorizedAccessException ex)
            {
                // Log the exception message or handle it as needed
                Console.WriteLine($"Access to the directory {directoryPath} is denied. Skipping this directory.");
                return; // Skip this directory and move on to the next
            }
            catch (Exception ex)
            {
                // Log other exceptions if necessary
                Console.WriteLine($"An error occurred while accessing the directory {directoryPath}: {ex.Message}");
                return; // Skip this directory and move on to the next
            }

            foreach (string directory in directories)
            {
                try
                {
                    if (!File.Exists(Path.Combine(directory, "Info.dat")))
                    {
                        Debug.WriteLine("Adding " + directory);
                        //BeatmapDirectories.Add(new BeatmapDirectory(directory, this));
                    }
                }
                catch (UnauthorizedAccessException ex)
                {
                    // Handle the case where we don't have access to a specific directory
                    Console.WriteLine($"Access to the directory {directory} is denied. Skipping this directory.");
                }
                catch (Exception ex)
                {
                    // Log other exceptions if necessary
                    Console.WriteLine($"An error occurred while accessing the directory {directory}: {ex.Message}");
                }
            }
        }

        public BeatmapInfo? FindBeatmapByKey(string key)
        {
            /*//BeatmapInfo? beatmapInfo = DirectoryPlaylist.GetBeatmapFromKey(key);
            if (beatmapInfo != null) return beatmapInfo;

            foreach (BeatmapDirectory directory in BeatmapDirectories)
            {
                beatmapInfo = directory.FindBeatmapByKey(key);
                if (beatmapInfo != null) return beatmapInfo;
            }

            return beatmapInfo;*/
            return null;
        }
    }
}
