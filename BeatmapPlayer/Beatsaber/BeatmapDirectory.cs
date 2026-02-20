using BeatLED.Beatsaber;
using BeatmapPlayer.Beatsaber.Parsing;
using System.Diagnostics;

namespace BeatmapPlayer.Beatsaber
{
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
            try
            {
                var directories = Directory.GetDirectories(directoryPath);
                foreach (string directory in directories)
                {
                    if (!File.Exists(Path.Combine(directory, "Info.dat")))
                    {
                        var beatmapInfo = BeatmapParser.GetBeatmapInfo(Path.Combine(directory, "Info.dat"));
                        if (beatmapInfo is not null)
                        {
                            Items.Add(new BeatmapDirectoryItem(beatmapInfo.Title, new BeatmapDirectory(directory, this)));
                            continue;
                        }
                    }
                    Items.Add(new DirectoryDirectoryItem(Path.GetFileName(directory), new BeatmapDirectory(directory, this)));
                }
                var files = Directory.GetFiles(directoryPath, "*.bplist", SearchOption.TopDirectoryOnly);
                foreach (string file in files)
                {
                    BeatmapPlaylist? playlist = BpListParser.ParseBpList(file, directoryPath);
                    if (playlist is null)
                        continue;
                    Items.Add(new PlaylistDirectoryItem(playlist.PlaylistTitle, playlist));
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                // Log the exception message or handle it as needed
                Console.WriteLine($"Access to the directory {directoryPath} is denied. Skipping this directory.");
                Console.WriteLine($"Exception message: {ex.Message}");
                return; // Skip this directory and move on to the next
            }
            catch (Exception ex)
            {
                // Log other exceptions if necessary
                Console.WriteLine($"An error occurred while accessing the directory {directoryPath}: {ex.Message}");
                return; // Skip this directory and move on to the next
            }
        }
    }
}
