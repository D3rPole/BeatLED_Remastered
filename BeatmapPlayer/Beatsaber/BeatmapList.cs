using BeatLED.Beatsaber;
using BeatmapPlayer.Beatsaber.Parsing;
using System.Diagnostics;

namespace BeatmapPlayer.Beatsaber
{
    public class BeatmapList
    {
        public List<IDirectoryItem> Items { get; private set; }
        public BeatmapList? ParentList { get; private set; }
        public BeatmapPlaylist? Playlist { get; private set; }
        public bool IsPlaylist => Playlist is not null;
        public string DirectoryPath { get; private set; }
        public Dictionary<string, BeatmapInfo> Beatmaps { get; private set; }
        private bool beatmapHashesIndexed;
        private static readonly SemaphoreSlim MetadataReadThrottle = new(4);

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
            Beatmaps = new(StringComparer.OrdinalIgnoreCase);
            DirectoryPath = directoryPath;
            ParentList = null;
            Items = new();
        }

        public BeatmapList(BeatmapPlaylist beatmapPlaylist, BeatmapList parent)
        {
            ParentList = parent;
            Playlist = beatmapPlaylist;
            Beatmaps = parent.Beatmaps;
            parent.EnsureBeatmapHashIndex();
            Items = CreatePlaylistItems();
        }

        private List<IDirectoryItem> CreatePlaylistItems()
        {
            var items = new List<IDirectoryItem>();
            foreach (var song in Playlist?.songs ?? Enumerable.Empty<PlaylistItem>())
            {
                if (!string.IsNullOrWhiteSpace(song.hash) && Beatmaps.TryGetValue(song.hash, out var beatmapInfo))
                {
                    items.Add(new BeatmapDirectoryItem(beatmapInfo.Title, beatmapInfo));
                    continue;
                }

                string key = !string.IsNullOrWhiteSpace(song.key) ? song.key : song.hash ?? string.Empty;
                var unavailableBeatmap = new BeatmapInfo
                {
                    Key = key,
                    Title = !string.IsNullOrWhiteSpace(song.songName) ? song.songName : key,
                    NotDownloaded = true
                };
                items.Add(new BeatmapDirectoryItem(unavailableBeatmap.Title, unavailableBeatmap));
            }
            return items;
        }

        public void RefreshPlaylistItems(BeatmapList? playlistSource = null)
        {
            if (Playlist is not null)
            {
                Items = CreatePlaylistItems();
                return;
            }

            if (playlistSource?.Playlist is null)
                return;

            for (int i = 0; i < Items.Count; i++)
            {
                if (Items[i] is not BeatmapDirectoryItem currentItem)
                    continue;

                var refreshedItem = playlistSource.Items
                    .OfType<BeatmapDirectoryItem>()
                    .FirstOrDefault(item =>
                        string.Equals(item.BeatmapInfo.Key, currentItem.BeatmapInfo.Key, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(item.BeatmapInfo.Hash, currentItem.BeatmapInfo.Key, StringComparison.OrdinalIgnoreCase));
                if (refreshedItem is not null)
                    Items[i] = refreshedItem;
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

        public int CountBeatmaps()
        {
            int CountInDirectory(string directoryPath)
            {
                int count = 0;
                try
                {
                    foreach (string directory in Directory.EnumerateDirectories(directoryPath))
                    {
                        if (File.Exists(Path.Combine(directory, "Info.dat")))
                            count++;
                        else
                            count += CountInDirectory(directory);
                    }
                }
                catch (UnauthorizedAccessException ex)
                {
                    Console.WriteLine($"Access to the directory {directoryPath} is denied. Skipping this directory.");
                    Console.WriteLine($"Exception message: {ex.Message}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"An error occurred while accessing the directory {directoryPath}: {ex.Message}");
                }

                return count;
            }

            return CountInDirectory(DirectoryPath);
        }

        public async Task PopulateDirectory(Action? onBeatmapProcessed = null)
        {
            string directoryPath = this.DirectoryPath;
            if (!Directory.Exists(directoryPath))
            {
                throw new DirectoryNotFoundException(directoryPath + " doesn't exist!");
            }
            try
            {
                Items.Clear();
                var directories = Directory.EnumerateDirectories(directoryPath).ToArray();
                var directoryItems = new IDirectoryItem?[directories.Length];
                await Parallel.ForEachAsync(
                    Enumerable.Range(0, directories.Length),
                    new ParallelOptions { MaxDegreeOfParallelism = 4 },
                    async (index, _) =>
                    {
                        string directory = directories[index];
                        await MetadataReadThrottle.WaitAsync();
                        BeatmapInfo? beatmapInfo;
                        try
                        {
                            beatmapInfo = await BsParser.GetBeatmapInfo(directory);
                        }
                        finally
                        {
                            MetadataReadThrottle.Release();
                        }
                        onBeatmapProcessed?.Invoke();

                        if (beatmapInfo is not null)
                        {
                            directoryItems[index] = new BeatmapDirectoryItem(beatmapInfo.Title, beatmapInfo);
                            return;
                        }

                        var newBeatmapList = new BeatmapList(directory, this);
                        await newBeatmapList.PopulateDirectory(onBeatmapProcessed);
                        directoryItems[index] = new DirectoryDirectoryItem(Path.GetFileName(directory), newBeatmapList);
                    });

                foreach (var item in directoryItems)
                {
                    if (item is not null)
                        Items.Add(item);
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
            BeatmapInfo? beatmapInfo = (Items.FirstOrDefault(item => item is BeatmapDirectoryItem beatmapItem && beatmapItem.BeatmapInfo?.Key == key) as BeatmapDirectoryItem)?.BeatmapInfo;
            if (beatmapInfo is not null)
                return beatmapInfo;
            foreach (var item in Items.Where(item => item is DirectoryDirectoryItem))
            {
                var directoryItem = item as DirectoryDirectoryItem;
                if (directoryItem?.Directory.FindBeatmapByKey(key) is not null and BeatmapInfo beatmap)
                    return beatmap;
            }
            return null;
        }

        private void EnsureBeatmapHashIndex()
        {
            BeatmapList root = this;
            while (root.ParentList is not null)
                root = root.ParentList;

            if (root.beatmapHashesIndexed)
                return;

            root.IndexBeatmapHashesInSubtree();
            root.beatmapHashesIndexed = true;
        }

        private void IndexBeatmapHashesInSubtree()
        {
            foreach (var item in Items)
            {
                if (item is BeatmapDirectoryItem beatmapItem)
                {
                    string? hash = beatmapItem.BeatmapInfo.Hash;
                    if (!string.IsNullOrEmpty(hash))
                        Beatmaps.TryAdd(hash, beatmapItem.BeatmapInfo);
                }
                else if (item is DirectoryDirectoryItem directoryItem)
                {
                    directoryItem.Directory.IndexBeatmapHashesInSubtree();
                }
            }
        }

        private void AddBeatmapToIndexIfInitialized(BeatmapInfo beatmapInfo)
        {
            BeatmapList root = this;
            while (root.ParentList is not null)
                root = root.ParentList;

            if (!root.beatmapHashesIndexed)
                return;

            string? hash = beatmapInfo.Hash;
            if (!string.IsNullOrEmpty(hash))
                Beatmaps.TryAdd(hash, beatmapInfo);
        }

        public async Task<bool> LoadMap(string mapDirectory)
        {
            string? directory = Directory.GetParent(mapDirectory)?.FullName;
            if (directory is null)
                return false;

            if (DirectoryPath == directory)
            {
                var beatmapInfo = await BsParser.GetBeatmapInfo(mapDirectory);
                if (beatmapInfo is not null)
                {
                    Items.Add(new BeatmapDirectoryItem(beatmapInfo.Title, beatmapInfo));
                    AddBeatmapToIndexIfInitialized(beatmapInfo);
                }
                return true;
            }
            else
            {
                foreach (var item in Items.OfType<DirectoryDirectoryItem>())
                {
                    if (await item.Directory.LoadMap(mapDirectory))
                        return true;
                }

                string relativeDirectory = Path.GetRelativePath(DirectoryPath, directory);
                string[] pathSegments = relativeDirectory.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (pathSegments.Length > 0 && pathSegments[0] is not "." and not "..")
                {
                    string childPath = Path.Combine(DirectoryPath, pathSegments[0]);
                    if (Directory.Exists(childPath))
                    {
                        var childList = Items.OfType<DirectoryDirectoryItem>()
                            .Select(item => item.Directory)
                            .FirstOrDefault(child => string.Equals(
                                Path.GetFullPath(child.DirectoryPath),
                                Path.GetFullPath(childPath),
                                StringComparison.OrdinalIgnoreCase));
                        if (childList is null)
                        {
                            childList = new BeatmapList(childPath, this);
                            Items.Add(new DirectoryDirectoryItem(Path.GetFileName(childPath), childList));
                        }
                        return await childList.LoadMap(mapDirectory);
                    }
                }
            }
            return false;
        }
    }
}
