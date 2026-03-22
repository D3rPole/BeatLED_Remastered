using BeatLED.Beatsaber;
using BeatmapPlayer.Beatsaber.Parsing;
using System.Diagnostics;

namespace BeatmapPlayer.Beatsaber
{
    public class BeatmapList
    {
        public List<IDirectoryItem> Items { get; private set; }
        public BeatmapList? ParentList { get; private set; }
        public string DirectoryPath { get; private set; }
        public Dictionary<string, BeatmapInfo> Beatmaps { get; private set; }

        public BeatmapList(List<IDirectoryItem> items, BeatmapList? parent)
        {
            Items = items;
            ParentList = parent;
        }
        public BeatmapList(string directoryPath)
        {
            if (!Directory.Exists(directoryPath))
            {
                throw new DirectoryNotFoundException(directoryPath);
            }
            Beatmaps = new();
            DirectoryPath = directoryPath;
            ParentList = null;
            Items = new();
        }

        public BeatmapList(BeatmapPlaylist beatmapPlaylist, BeatmapList parent)
        {
            Items = new();
            ParentList = parent;
            Beatmaps = parent.Beatmaps;
            foreach (var song in beatmapPlaylist.songs)
            {
                if (Beatmaps.TryGetValue(song.hash.ToUpper(), out var beatmapInfo))
                    Items.Add(new BeatmapDirectoryItem(beatmapInfo.Title, beatmapInfo));
            }
        }

        private BeatmapList(string directoryPath, BeatmapList parent)
        {
            if (!Directory.Exists(directoryPath))
            {
                throw new DirectoryNotFoundException(directoryPath);
            }
            Beatmaps = parent.Beatmaps;
            DirectoryPath = directoryPath;
            ParentList = parent;
            Items = new();
        }

        public async Task PopulateDirectory()
        {
            string directoryPath = this.DirectoryPath;
            if (!Directory.Exists(directoryPath))
            {
                throw new DirectoryNotFoundException(directoryPath + " doesn't exist!");
            }
            try
            {
                Items.Clear();
                var directories = Directory.EnumerateDirectories(directoryPath);
                foreach (string directory in directories)
                {
                    string infoDatPath = Path.Combine(directory, "Info.dat");
                    if (File.Exists(infoDatPath))
                    {
                        var beatmapInfo = await BsParser.GetBeatmapInfo(directory);
                        if (beatmapInfo is not null)
                        {
                            Items.Add(new BeatmapDirectoryItem(beatmapInfo.Title, beatmapInfo));
                            string hash = beatmapInfo.Hash;
                            if (hash is not null)
                                Beatmaps.Add(hash.ToUpper(), beatmapInfo);
                            continue;
                        }
                    }
                    var newBeatmapList = new BeatmapList(directory, this);
                    await newBeatmapList.PopulateDirectory();
                    Items.Add(new DirectoryDirectoryItem(Path.GetFileName(directory), newBeatmapList));

                }
                var files = Directory.EnumerateFiles(directoryPath, "*.bplist", SearchOption.TopDirectoryOnly);
                foreach (string file in files)
                {
                    BeatmapPlaylist? playlist = BpListParser.ParseBpList(file);
                    if (playlist is null)
                        continue;
                    Items.Add(new PlaylistDirectoryItem(playlist.playlistTitle, playlist));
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

        public BeatmapInfo? FindBeatmapByKey(string key)
        {
            foreach (var item in Items)
            {
                if (item is BeatmapDirectoryItem beatmapItem)
                {
                    return beatmapItem.BeatmapInfo;
                }
                else if (item is DirectoryDirectoryItem directoryItem)
                {
                    return directoryItem.Directory.FindBeatmapByKey(key);
                }
            }
            return null;
        }
    }
}
