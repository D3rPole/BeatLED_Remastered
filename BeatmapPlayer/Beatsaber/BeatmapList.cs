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
        /// <summary>
        /// On a network drive nearly all the time is spent waiting for answers, so many folders are read at once.
        /// More than 16 were not faster when tested over Wi-Fi.
        /// </summary>
        private const int ParallelReads = 16;
        /// <summary>
        /// Like the default, but fetches many folders with each question to the drive. Listing 5,190 folders over a busy
        /// Wi-Fi took 1 second instead of 20.
        /// </summary>
        private static readonly EnumerationOptions FolderListing = new()
        {
            BufferSize = 64 * 1024,
            AttributesToSkip = 0,
            IgnoreInaccessible = false,
            MatchType = MatchType.Win32
        };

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
            // Not the missing hashes: calculating them reads the whole library. Songs are found by their id until then.
            parent.EnsureBeatmapHashIndex(calculateHashes: false);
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

        /// <summary>Folders by name on top, everything else below in the given order.</summary>
        public static List<IDirectoryItem> FoldersFirst(IEnumerable<IDirectoryItem> items)
        {
            var all = items.ToList();
            return
            [
                .. all.Where(item => item is DirectoryDirectoryItem).OrderBy(item => item.Name),
                .. all.Where(item => item is not DirectoryDirectoryItem)
            ];
        }

        /// <summary>All maps in this directory and the ones below.</summary>
        public IEnumerable<BeatmapInfo> GetBeatmaps() => Items.SelectMany(item => item switch
        {
            BeatmapDirectoryItem beatmap => [beatmap.BeatmapInfo],
            DirectoryDirectoryItem directory => directory.Directory.GetBeatmaps(),
            _ => Enumerable.Empty<BeatmapInfo>()
        });

        /// <summary>All playlists in this directory and the ones below.</summary>
        public IEnumerable<BeatmapPlaylist> GetPlaylists() => GetPlaylistsWithFolder().Select(item => item.Playlist);

        /// <summary>Like <see cref="GetPlaylists"/>, with the directory that contains each playlist.</summary>
        public IEnumerable<(BeatmapPlaylist Playlist, BeatmapList Folder)> GetPlaylistsWithFolder() => Items.SelectMany(item => item switch
        {
            PlaylistDirectoryItem playlist => [(playlist.Playlist, this)],
            DirectoryDirectoryItem directory => directory.Directory.GetPlaylistsWithFolder(),
            _ => Enumerable.Empty<(BeatmapPlaylist, BeatmapList)>()
        });

        /// <summary>Number of songs of a playlist that are not in the library, by the same rules as <see cref="FindMissingPlaylistSongs"/>.</summary>
        public int CountMissingSongs(BeatmapPlaylist playlist) => (playlist.songs ?? []).Count(song => FindMissing(song) is not null);

        /// <summary>Null if the song is in the library, is one of the game itself, or cannot be looked up yet.</summary>
        private BeatmapInfo? FindMissing(PlaylistItem? song)
        {
            if (song is null || FindDownloaded(song) is not null)
                return null;
            // Can only be found by hash, so it may belong to a map that has none yet.
            if (string.IsNullOrWhiteSpace(song.key) && !Root.beatmapHashesIndexed)
                return null;
            // Without key and hash it is a song of the game itself.
            return CreateMissing(song) is { Key.Length: > 0 } missing ? missing : null;
        }

        /// <summary>
        /// Songs of all playlists that are not in the library, each one once.
        /// </summary>
        /// <param name="calculateHashes">
        /// Hashes all maps that have no hash yet, which can take a while. Without it, songs are found by their BeatSaver id
        /// and the known hashes, and songs that a playlist names only by hash are left out.
        /// </param>
        public List<BeatmapInfo> FindMissingPlaylistSongs(bool calculateHashes = true)
        {
            EnsureBeatmapHashIndex(calculateHashes);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var missing = new List<BeatmapInfo>();
            foreach (var song in GetPlaylists().SelectMany(playlist => playlist.songs ?? []))
            {
                if (FindMissing(song) is not { } info)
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
                        string.Equals(item.BeatmapInfo.KnownHash, currentItem.BeatmapInfo.Key, StringComparison.OrdinalIgnoreCase));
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

        /// <summary>Lists the maps and folders. Maps in the cache are not read again unless their folder has changed.</summary>
        /// <param name="onFound">Called with the number of folders that were found and are now read. Negative if one was no map.</param>
        /// <param name="onProcessed">Called after each folder, from any thread.</param>
        public void Populate(BeatmapCache cache, Action<int>? onFound = null, Action? onProcessed = null)
        {
            try
            {
                // The listing already contains the dates, so this is one question to the drive and not one per folder.
                var directories = ListFolders(DirectoryPath);
                onFound?.Invoke(directories.Length);
                var maps = new BeatmapInfo?[directories.Length];
                var isFolder = new bool[directories.Length];
                var unread = new List<int>();

                for (int i = 0; i < directories.Length; i++)
                {
                    maps[i] = FromCache(cache, directories[i]);
                    if (maps[i] is null)
                        unread.Add(i);
                    else
                        onProcessed?.Invoke();
                }

                RunParallel(unread, i =>
                {
                    string path = directories[i].FullName;
                    try
                    {
                        maps[i] = ReadMap(cache, path, directories[i].LastWriteTimeUtc.Ticks);
                        isFolder[i] = maps[i] is null;
                    }
                    catch (Exception ex)
                    {
                        // Skips only this map, not the whole directory.
                        Console.WriteLine($"Could not read the map in {path}: {ex.Message}");
                        cache.IsIncomplete = true;
                    }
                    if (!isFolder[i])
                        onProcessed?.Invoke();
                });

                var items = new List<IDirectoryItem>();
                for (int i = 0; i < directories.Length; i++)
                {
                    if (maps[i] is { } map)
                    {
                        map.FolderCreated = directories[i].CreationTimeUtc;
                        items.Add(new BeatmapDirectoryItem(map.Title, map));
                    }
                    else if (isFolder[i])
                    {
                        // Its maps count instead of the folder.
                        onFound?.Invoke(-1);
                        var child = new BeatmapList(directories[i].FullName, this);
                        child.Populate(cache, onFound, onProcessed);
                        items.Add(new DirectoryDirectoryItem(directories[i].Name, child));
                    }
                }

                foreach (var file in new DirectoryInfo(DirectoryPath).EnumerateFiles("*.bplist", SearchOption.TopDirectoryOnly))
                {
                    if (BpListParser.ParseBpList(file.FullName) is not { } playlist)
                        continue;
                    playlist.FileModified = file.LastWriteTimeUtc;
                    items.Add(new PlaylistDirectoryItem(playlist.playlistTitle, playlist));
                }
                Items = FoldersFirst(items);
            }
            catch (Exception ex)
            {
                // Skips this directory and goes on with the next one.
                Console.WriteLine($"An error occurred while accessing the directory {DirectoryPath}: {ex.Message}");
                cache.IsIncomplete = true;
            }
        }

        /// <summary>The folders directly in a folder, with their dates. One question to the drive.</summary>
        public static DirectoryInfo[] ListFolders(string path) => new DirectoryInfo(path).GetDirectories("*", FolderListing);

        /// <summary>
        /// Opens a single map, for apps that do not need the whole library. Its Info.dat is only read if it is not in the
        /// cache or the folder has changed.
        /// </summary>
        /// <param name="folder">From <see cref="ListFolders"/>.</param>
        /// <returns>Null if the folder is no map.</returns>
        public static BeatmapInfo? OpenMap(BeatmapCache cache, DirectoryInfo folder)
        {
            // Maps that nobody opens are still there.
            cache.IsIncomplete = true;
            var map = FromCache(cache, folder) ?? ReadMap(cache, folder.FullName, folder.LastWriteTimeUtc.Ticks);
            map?.FolderCreated = folder.CreationTimeUtc;
            return map;
        }

        /// <summary>Sets <see cref="BeatmapInfo.Files"/> of a map from <see cref="OpenMap"/> and remembers them.</summary>
        public static void LoadFiles(BeatmapCache cache, BeatmapInfo map)
        {
            if (map.Files is not null)
                return;
            var files = ListFiles(map.BeatmapPath);
            map.Files = files;
            if (cache.Find(map.BeatmapPath) is { Files: null } cached)
                cache.Set(map.BeatmapPath, cached.WithFiles(files));
        }

        private static BeatmapInfo? FromCache(BeatmapCache cache, DirectoryInfo directory)
        {
            if (cache.Use(directory.FullName, directory.LastWriteTimeUtc.Ticks) is not { } cached)
                return null;
            var map = BsParser.ParseInfo(cached.Info, directory.FullName);
            map?.Files = cached.Files;
            return map;
        }

        /// <summary>Null if the folder is no map.</summary>
        private static BeatmapInfo? ReadMap(BeatmapCache cache, string path, long folderModifiedTicks)
        {
            byte[] info;
            long infoModifiedTicks;
            try
            {
                // Opens it without asking first if it exists, which would double the time on a network drive.
                using var file = File.OpenHandle(Path.Combine(path, "Info.dat"));
                infoModifiedTicks = File.GetLastWriteTimeUtc(file).Ticks;
                info = new byte[RandomAccess.GetLength(file)];
                int read = 0;
                while (read < info.Length && RandomAccess.Read(file, info.AsSpan(read), read) is > 0 and int count)
                    read += count;
                if (read < info.Length)
                    throw new EndOfStreamException("Info.dat became shorter while it was read.");
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return null;
            }

            var map = BsParser.ParseInfo(info, path);
            if (map is not null)
                cache.Set(path, new CachedBeatmap { FolderModifiedTicks = folderModifiedTicks, InfoModifiedTicks = infoModifiedTicks, Info = info });
            return map;
        }

        /// <summary>
        /// Lists the files of all maps, sets <see cref="BeatmapInfo.Files"/> and returns the maps that were edited since
        /// they were cached, read again. The date of the folder does not tell this. Takes a while on a network drive.
        /// </summary>
        public List<BeatmapInfo> FindChangedMaps(BeatmapCache cache, CancellationToken ct = default)
        {
            var changed = new ConcurrentBag<BeatmapInfo>();
            RunParallel(GetBeatmaps().ToList(), map =>
            {
                if (ct.IsCancellationRequested)
                    return;
                string path = map.BeatmapPath;
                try
                {
                    // Maps downloaded since the last refresh are not in the cache. They have just been read.
                    if (cache.Find(path) is not { } cached)
                        return;
                    var files = ListFiles(path);
                    var info = files.FirstOrDefault(file => file.Name.Equals("Info.dat", StringComparison.OrdinalIgnoreCase));
                    bool sameInfo = info.Length == cached.Info.Length && info.ModifiedTicks == cached.InfoModifiedTicks;
                    if (sameInfo && (cached.Files is null || cached.Files.SequenceEqual(files)))
                    {
                        map.Files = files;
                        if (cached.Files is null)
                            cache.Set(path, cached.WithFiles(files));
                        return;
                    }

                    if (ReadMap(cache, path, cached.FolderModifiedTicks) is not { } current)
                        return;
                    // The new Info.dat may be newer than the list of files. Then the next check finds the difference.
                    cache.Set(path, cache.Find(path)!.WithFiles(files));
                    current.Files = files;
                    current.FolderCreated = map.FolderCreated;
                    changed.Add(current);
                }
                catch (Exception ex)
                {
                    // Being edited right now, or deleted. The next refresh reads it again.
                    Console.WriteLine($"Could not check the map in {path}: {ex.Message}");
                    cache.Remove(path);
                }
            });
            ct.ThrowIfCancellationRequested();
            return [.. changed];
        }

        /// <summary>The files directly in a folder, with one question to the drive.</summary>
        public static BeatmapFile[] ListFiles(string path) => new DirectoryInfo(path).GetFiles()
            .Select(file => new BeatmapFile(file.Name, file.Length, file.LastWriteTimeUtc.Ticks))
            .OrderBy(file => file.Name, StringComparer.Ordinal)
            .ToArray();

        /// <summary>
        /// Uses own threads: opening files blocks, and the thread pool, which also serves the pages, adds new threads only slowly.
        /// </summary>
        private static void RunParallel<T>(IReadOnlyList<T> items, Action<T> action)
        {
            int next = -1;
            var threads = Enumerable.Range(0, Math.Min(ParallelReads, items.Count)).Select(_ =>
            {
                var thread = new Thread(() =>
                {
                    for (int i; (i = Interlocked.Increment(ref next)) < items.Count;)
                        action(items[i]);
                })
                { IsBackground = true, Name = "Read beatmaps" };
                thread.Start();
                return thread;
            }).ToList();
            foreach (var thread in threads)
                thread.Join();
        }

        /// <summary>Puts new versions in the place of the maps with the same folder. Call it on the main directory.</summary>
        public void ReplaceMaps(IReadOnlyCollection<BeatmapInfo> maps)
        {
            var byPath = maps.ToDictionary(map => map.BeatmapPath, StringComparer.OrdinalIgnoreCase);
            var replaced = GetBeatmaps().Where(map => byPath.ContainsKey(map.BeatmapPath))
                .ToHashSet<BeatmapInfo>(ReferenceEqualityComparer.Instance);
            ReplaceItems(byPath);
            RemoveFromIndex(Beatmaps, replaced);
            RemoveFromIndex(BeatmapsByKey, replaced);
            // The index of the hashes is made anew when it is needed.
            beatmapHashesIndexed = false;
            // The new versions can be found at once, by id.
            EnsureBeatmapHashIndex(calculateHashes: false);
        }

        /// <summary>Like <see cref="ReplaceMaps"/>, but only for the lists. Use it for a filtered copy.</summary>
        public void ReplaceItems(IReadOnlyDictionary<string, BeatmapInfo> byPath)
        {
            foreach (var item in Items.OfType<DirectoryDirectoryItem>())
                item.Directory.ReplaceItems(byPath);
            // A new list, because the UI may be reading the old one.
            if (Items.Any(item => GetNew(item) is not null))
                Items = [.. Items.Select(item => GetNew(item) is { } map ? new BeatmapDirectoryItem(map.Title, map) : item)];

            BeatmapInfo? GetNew(IDirectoryItem item) =>
                item is BeatmapDirectoryItem { BeatmapInfo: { NotDownloaded: false } old } ? byPath.GetValueOrDefault(old.BeatmapPath) : null;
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
                AddBeatmapToIndex(map, calculateHash: true);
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

        private BeatmapList Root => ParentList?.Root ?? this;

        private void EnsureBeatmapHashIndex(bool calculateHashes = true)
        {
            BeatmapList root = Root;
            if (root.beatmapHashesIndexed)
                return;

            root.IndexBeatmapHashesInSubtree(calculateHashes);
            root.beatmapHashesIndexed = calculateHashes;
        }

        private void IndexBeatmapHashesInSubtree(bool calculateHashes)
        {
            foreach (var item in Items)
            {
                if (item is BeatmapDirectoryItem beatmapItem)
                {
                    AddBeatmapToIndex(beatmapItem.BeatmapInfo, calculateHashes);
                }
                else if (item is DirectoryDirectoryItem directoryItem)
                {
                    directoryItem.Directory.IndexBeatmapHashesInSubtree(calculateHashes);
                }
            }
        }

        private void AddBeatmapToIndex(BeatmapInfo beatmapInfo, bool calculateHash)
        {
            if (!string.IsNullOrEmpty(beatmapInfo.Key))
                BeatmapsByKey.TryAdd(beatmapInfo.Key, beatmapInfo);

            string? hash = null;
            try
            {
                hash = calculateHash ? beatmapInfo.Hash : beatmapInfo.KnownHash;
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
                    AddBeatmapToIndex(beatmapInfo, calculateHash: true);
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
                            Items = FoldersFirst([.. Items, new DirectoryDirectoryItem(Path.GetFileName(childPath), childList)]);
                        }
                        return await childList.LoadMap(mapDirectory);
                    }
                }
            }
            return false;
        }
    }
}
