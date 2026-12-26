using BeatLED.Beatsaber;
using BeatmapPlayer.Beatsaber.Parsing;
using System.Collections.Concurrent;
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
        /// <summary>All maps of the library by hash. Shared by all lists of the library, like <see cref="BeatmapsByKey"/>.</summary>
        public ConcurrentDictionary<string, BeatmapInfo> Beatmaps { get; private set; }
        /// <summary>All maps of the library by BeatSaver id. Finds maps whose version is not the one of the playlist.</summary>
        public ConcurrentDictionary<string, BeatmapInfo> BeatmapsByKey { get; private set; }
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
            BeatmapsByKey = new(StringComparer.OrdinalIgnoreCase);
            // Paths are compared as text later on, so "C:/Maps" has to become "C:\Maps".
            DirectoryPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directoryPath));
            ParentList = null;
            Items = new();
        }

        public BeatmapList(BeatmapPlaylist beatmapPlaylist, BeatmapList parent)
        {
            ParentList = parent;
            Playlist = beatmapPlaylist;
            Beatmaps = parent.Beatmaps;
            BeatmapsByKey = parent.BeatmapsByKey;
            parent.EnsureBeatmapHashIndex();
            Items = CreatePlaylistItems();
        }

        private List<IDirectoryItem> CreatePlaylistItems()
        {
            var items = new List<IDirectoryItem>();
            foreach (var song in Playlist?.songs ?? Enumerable.Empty<PlaylistItem>())
            {
                if (FindDownloaded(song) is { } beatmapInfo)
                {
                    items.Add(new BeatmapDirectoryItem(beatmapInfo.Title, beatmapInfo));
                    continue;
                }

                var unavailableBeatmap = CreateMissing(song);
                items.Add(new BeatmapDirectoryItem(unavailableBeatmap.Title, unavailableBeatmap));
            }
            return items;
        }

        private BeatmapInfo? FindDownloaded(PlaylistItem song)
        {
            if (song.MapHash.Length > 0 && Beatmaps.TryGetValue(song.MapHash, out var byHash))
                return byHash;
            return !string.IsNullOrWhiteSpace(song.key) && BeatmapsByKey.TryGetValue(song.key, out var byKey) ? byKey : null;
        }

        private static BeatmapInfo CreateMissing(PlaylistItem song)
        {
            string key = !string.IsNullOrWhiteSpace(song.key) ? song.key : song.MapHash;
            return new BeatmapInfo
            {
                Key = key,
                MissingHash = song.MapHash,
                Title = !string.IsNullOrWhiteSpace(song.songName) ? song.songName : key,
                NotDownloaded = true
            };
        }

        /// <summary>All maps in this directory and the ones below.</summary>
        public IEnumerable<BeatmapInfo> GetBeatmaps() => Items.SelectMany(item => item switch
        {
            BeatmapDirectoryItem beatmap => [beatmap.BeatmapInfo],
            DirectoryDirectoryItem directory => directory.Directory.GetBeatmaps(),
            _ => Enumerable.Empty<BeatmapInfo>()
        });

        /// <summary>All playlists in this directory and the ones below.</summary>
        public IEnumerable<BeatmapPlaylist> GetPlaylists() => Items.SelectMany(item => item switch
        {
            PlaylistDirectoryItem playlist => [playlist.Playlist],
            DirectoryDirectoryItem directory => directory.Directory.GetPlaylists(),
            _ => Enumerable.Empty<BeatmapPlaylist>()
        });

        /// <summary>
        /// Songs of all playlists that are not in the library, each one once. Hashes all maps that
        /// have no hash yet the first time, which can take a while.
        /// </summary>
        public List<BeatmapInfo> FindMissingPlaylistSongs()
        {
            EnsureBeatmapHashIndex();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var missing = new List<BeatmapInfo>();
            foreach (var song in GetPlaylists().SelectMany(playlist => playlist.songs ?? []))
            {
                // Without key and hash it is a song of the game itself.
                if (song is null || FindDownloaded(song) is not null || CreateMissing(song) is not { Key.Length: > 0 } info)
                    continue;
                bool isNewKey = seen.Add(info.Key);
                bool isNewHash = info.MissingHash.Length == 0 || info.MissingHash == info.Key || seen.Add(info.MissingHash);
                if (isNewKey && isNewHash)
                    missing.Add(info);
            }
            return missing;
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

            // A copy, because the UI may be reading the old list right now.
            var items = Items.ToList();
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] is not BeatmapDirectoryItem currentItem)
                    continue;

                var refreshedItem = playlistSource.Items
                    .OfType<BeatmapDirectoryItem>()
                    .FirstOrDefault(item =>
                        string.Equals(item.BeatmapInfo.Key, currentItem.BeatmapInfo.Key, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(item.BeatmapInfo.Hash, currentItem.BeatmapInfo.Key, StringComparison.OrdinalIgnoreCase));
                if (refreshedItem is not null)
                    items[i] = refreshedItem;
            }
            Items = items;
        }

        private BeatmapList(string directoryPath, BeatmapList parent)
        {
            if (!Directory.Exists(directoryPath))
            {
                throw new DirectoryNotFoundException(directoryPath);
            }
            Beatmaps = parent.Beatmaps;
            BeatmapsByKey = parent.BeatmapsByKey;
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
                        catch (Exception ex)
                        {
                            // Skips only this map, not the whole directory.
                            Console.WriteLine($"Could not read the map in {directory}: {ex.Message}");
                            onBeatmapProcessed?.Invoke();
                            return;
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

        /// <summary>Takes maps out of this directory and the ones below. Call it on the main directory.</summary>
        public void RemoveMaps(IReadOnlyCollection<BeatmapInfo> maps)
        {
            // By reference: maps are equal if they have the same id, but a copy in another folder stays.
            var removed = new HashSet<BeatmapInfo>(maps, ReferenceEqualityComparer.Instance);
            RemoveItems(removed);
            RemoveFromIndex(Beatmaps, removed);
            RemoveFromIndex(BeatmapsByKey, removed);
            if (!beatmapHashesIndexed)
                return;
            // Of several copies only the first one is in the index, so one that stayed has to take its place.
            foreach (var map in GetBeatmaps())
                AddBeatmapToIndex(map);
        }

        private void RemoveItems(HashSet<BeatmapInfo> removed)
        {
            foreach (var item in Items.OfType<DirectoryDirectoryItem>())
                item.Directory.RemoveItems(removed);
            // A new list, because the UI may be reading the old one.
            if (Items.Any(IsRemoved))
                Items = [.. Items.Where(item => !IsRemoved(item))];

            bool IsRemoved(IDirectoryItem item) => item is BeatmapDirectoryItem beatmap && removed.Contains(beatmap.BeatmapInfo);
        }

        private static void RemoveFromIndex(ConcurrentDictionary<string, BeatmapInfo> index, HashSet<BeatmapInfo> removed)
        {
            foreach (var (key, map) in index)
            {
                if (removed.Contains(map))
                    index.TryRemove(key, out _);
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
                    AddBeatmapToIndex(beatmapItem.BeatmapInfo);
                }
                else if (item is DirectoryDirectoryItem directoryItem)
                {
                    directoryItem.Directory.IndexBeatmapHashesInSubtree();
                }
            }
        }

        private void AddBeatmapToIndex(BeatmapInfo beatmapInfo)
        {
            if (!string.IsNullOrEmpty(beatmapInfo.Key))
                BeatmapsByKey.TryAdd(beatmapInfo.Key, beatmapInfo);

            string? hash = null;
            try
            {
                hash = beatmapInfo.Hash;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // One broken map must not keep the playlists from opening.
                Console.WriteLine($"Could not hash {beatmapInfo.BeatmapPath}: {ex.Message}");
            }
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
                    // A new list, because the UI may be reading the old one. Replaces the map if it was there already.
                    Items = [.. Items.Where(item => item is not BeatmapDirectoryItem existing
                                || !string.Equals(existing.BeatmapInfo.BeatmapPath, mapDirectory, StringComparison.OrdinalIgnoreCase)),
                        new BeatmapDirectoryItem(beatmapInfo.Title, beatmapInfo)];
                    AddBeatmapToIndex(beatmapInfo);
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
                            Items = [.. Items, new DirectoryDirectoryItem(Path.GetFileName(childPath), childList)];
                        }
                        return await childList.LoadMap(mapDirectory);
                    }
                }
            }
            return false;
        }
    }
}
