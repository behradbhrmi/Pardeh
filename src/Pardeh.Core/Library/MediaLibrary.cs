// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Core
// 
// > FileName: MediaLibrary.cs
// 
// ====================================================

using System.Text.Json;
using Pardeh.Core.Playback;
using Pardeh.Core.Storage;

namespace Pardeh.Core.Library;

/// <summary>A track or video known to the library.</summary>
public sealed record LibraryItem(
    string Path,
    string Title,
    string Artist,
    string Album,
    string Genre,
    string Year,
    int TrackNumber,
    double DurationSeconds,
    bool IsVideo,
    long FileSize,
    DateTime Modified)
{

    /// <summary>Star rating, 0 (unrated) – 5.</summary>
    public int Rating { get; init; }

    public int PlayCount { get; init; }

    public DateTime LastPlayed { get; init; }

    public MediaItem ToMediaItem()
    {
        var item = new MediaItem(Path) { Name = Title, Duration = TimeSpan.FromSeconds(DurationSeconds) };
        item.Attributes["Title"] = Title;
        if (Artist.Length > 0) item.Attributes["Author"] = Artist;
        if (Album.Length > 0) item.Attributes["Album"] = Album;
        if (Genre.Length > 0) item.Attributes["Genre"] = Genre;
        if (Year.Length > 0) item.Attributes["Year"] = Year;

        return item;
    }

}

/// <summary>
///     The Media Library: scans folders for media, reads tags, and caches the result as JSON so the next start is instant.
///     A SQLite store can replace the JSON cache later without changing callers.
/// </summary>
public sealed class MediaLibrary
{

    public static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wma", ".wav", ".flac", ".m4a", ".aac", ".ogg", ".opus", ".aif", ".aiff", ".ape", ".wv", ".mpc",
        ".ac3", ".mid", ".midi"
    };

    public static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".m4v", ".mkv", ".webm", ".avi", ".wmv", ".asf", ".mov", ".mpg", ".mpeg", ".ts", ".m2ts", ".flv", ".3gp"
    };

    private readonly BackgroundFile _cache;

    private readonly string _cachePath;

    private readonly HashSet<string> _files = new(StringComparer.OrdinalIgnoreCase);

    private readonly Lock _gate = new();

    private readonly IMediaInfoReader _reader;

    private readonly HashSet<string> _removed = new(StringComparer.OrdinalIgnoreCase);

    private readonly List<Task> _running = [];

    private readonly List<FileSystemWatcher> _watchers = [];

    private List<LibraryItem> _items = [];

    private Timer? _rescanSoon;

    private CancellationTokenSource? _scan;

    private bool _scanWanted;

    private int _scanning; // a cancelled scan may still be ending while its replacement runs

    private int _suspended;

    public MediaLibrary(IMediaInfoReader reader, string cachePath)
    {
        _reader = reader;
        _cachePath = cachePath;
        _cache = new BackgroundFile(cachePath);
    }

    /// <summary>Folders the library watches (default: the user's Music and Videos folders).</summary>
    public List<string> Folders { get; } =
    [
        Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
        Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)
    ];

    public bool IsScanning => Volatile.Read(ref _scanning) > 0;

    public IReadOnlyList<LibraryItem> Items
    {
        get
        {
            lock (_gate)
            {
                return _items;
            }
        }
    }

    public IEnumerable<LibraryItem> Music => Items.Where(i => !i.IsVideo);

    public IEnumerable<LibraryItem> Video => Items.Where(i => i.IsVideo);

    private string SettingsPath => Path.Combine(Path.GetDirectoryName(_cachePath)!, "library-settings.json");

    /// <summary>Writes a play count still waiting to be saved: when the app closes or goes to the background.</summary>
    public void Flush()
    {
        _cache.Flush();
    }

    /// <summary>Raised (on any thread) when items were added or the scan finished.</summary>
    public event EventHandler? Changed;

    public void LoadCache()
    {
        try
        {
            if (!File.Exists(_cachePath))
                return;
            var cached = JsonSerializer.Deserialize<List<LibraryItem>>(File.ReadAllText(_cachePath));

            if (cached is null)
                return;

            lock (_gate)
            {
                _items = Deduplicate(cached.Where(i => MediaSources.Exists(i.Path) || IsAway(i.Path)).ToList());
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // A broken cache just means a full rescan.
        }
    }

    /// <summary>Scans the folders in the background; unchanged files reuse their cached tags.</summary>
    public Task ScanAsync()
    {
        lock (_gate)
        {
            if (_suspended > 0)
            {
                _scanWanted = true; // it runs when the file changes are done

                return Task.CompletedTask;
            }

            _scan?.Cancel();
            var cancel = new CancellationTokenSource();
            _scan = cancel;
            var task = Task.Run(() => Scan(cancel.Token));
            _running.RemoveAll(t => t.IsCompleted);
            _running.Add(task);

            return task;
        }
    }

    /// <summary>
    ///     Holds scans off while files are being changed: waits for a running one to finish, and the scans asked for meanwhile
    ///     (by the folder watcher, say) become one, run when the returned object is disposed.
    /// </summary>
    public async Task<IDisposable> SuspendScansAsync()
    {
        Task[] running;

        lock (_gate)
        {
            _suspended++;
            running = [.. _running];
        }

        await Task.WhenAll(running);

        return new Suspension(this);
    }

    // ---- A file the app itself renamed, retagged, removed or brought back ------------------------

    public LibraryItem? Find(string path)
    {
        return Items.FirstOrDefault(i => string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     A file that was at <paramref name="oldPath" /> is now <paramref name="file" /> (the same path after a tag change).
    ///     The
    ///     item is read again and keeps its rating and play history; the "single files" and "removed" lists follow. When the
    ///     item has gone from the list meanwhile, <paramref name="history" /> (taken before the change) brings it back.
    ///     Safe to run twice.
    /// </summary>
    public void Relink(string oldPath, SourceFile file, LibraryItem? history)
    {
        bool Is(LibraryItem item, string path)
        {
            return string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase);
        }

        var listed = Items.Any(i => Is(i, oldPath) || Is(i, file.Path));
        var fresh = listed || history is not null ? Read(file) : null;

        List<LibraryItem>? items = null;

        lock (_gate)
        {
            if (fresh is not null)
            {
                items = [.. _items];
                var at = items.FindIndex(i => Is(i, oldPath));
                if (at < 0)
                    at = items.FindIndex(i => Is(i, file.Path));
                var previous = at >= 0 ? items[at] : null;
                var other = items.FirstOrDefault(i => Is(i, file.Path));
                // What the user gave the track: from the old entry, else from the picture taken before the change.
                var keep = previous is not null && Is(previous, oldPath) ? previous : history ?? other;
                if (keep is not null)
                    fresh = fresh with
                    {
                        Rating = keep.Rating != 0 ? keep.Rating : other?.Rating ?? 0,
                        PlayCount = Math.Max(keep.PlayCount, other?.PlayCount ?? 0),
                        LastPlayed = other is not null && other.LastPlayed > keep.LastPlayed
                            ? other.LastPlayed
                            : keep.LastPlayed
                    };
                items.RemoveAll(i => Is(i, oldPath) || Is(i, file.Path));
                items.Insert(Math.Clamp(at, 0, items.Count), fresh);
                _items = items;
            }
        }

        var settings = false;

        if (!string.Equals(oldPath, file.Path, StringComparison.Ordinal))
            lock (_gate)
            {
                if (_files.Remove(oldPath))
                {
                    _files.Add(file.Path);
                    settings = true;
                }

                if (_removed.Remove(oldPath))
                {
                    _removed.Add(file.Path);
                    settings = true;
                }
            }

        if (settings)
            SaveSettings();
        if (items is not null)
            SaveCache();
        if (items is not null || settings)
            Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    ///     The file has left (to a trash or a holding folder): its item goes. The saved lists stay, for when it comes
    ///     back.
    /// </summary>
    public void Detach(string path)
    {
        List<LibraryItem> items;

        lock (_gate)
        {
            items = _items.Where(i => !string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase)).ToList();

            if (items.Count == _items.Count)
                return;
            _items = items;
        }

        SaveCache();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>True when the path was added as a single file, or was removed from the library by the user.</summary>
    public bool IsHidden(string path)
    {
        lock (_gate)
        {
            return _removed.Contains(path);
        }
    }

    private void Scan(CancellationToken cancel)
    {
        Interlocked.Increment(ref _scanning);
        Dictionary<string, LibraryItem> known = [];

        try
        {

            lock (_gate)
            {
                known = _items.ToDictionary(i => i.Path, StringComparer.OrdinalIgnoreCase);
            }

            var found = new List<LibraryItem>();
            var identity = MediaSources.IdentityKey;
            var firstSeen = new HashSet<string>(StringComparer.Ordinal);
            var lastNotify = DateTime.UtcNow;

            foreach (var source in EnumerateMedia(cancel))
            {
                var file = source.Path;

                if (identity is not null && MediaSources.IsContent(file) && identity(file) is { } same &&
                    !known.ContainsKey(file) && !firstSeen.Add(same))
                    continue; // a document-tree URI of a file already listed by its real path: not read again
                if (identity is not null && !MediaSources.IsContent(file) && identity(file) is { } real)
                    firstSeen.Add(real);

                if (known.TryGetValue(file, out var cached) && cached.FileSize == source.Size &&
                    cached.Modified == source.ModifiedUtc)
                {
                    found.Add(cached);
                }
                else
                {
                    // Re-read the tags, but keep what the user gave it (rating, play history).
                    var fresh = Read(source);
                    found.Add(cached is null
                        ? fresh
                        : fresh with
                        {
                            Rating = cached.Rating, PlayCount = cached.PlayCount, LastPlayed = cached.LastPlayed
                        });
                }

                if (DateTime.UtcNow - lastNotify > TimeSpan.FromSeconds(1))
                {
                    lastNotify = DateTime.UtcNow;
                    Publish(found, known, false, cancel);
                }
            }

            Publish(found, known, true, cancel);
            SaveCache();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A source that cannot be read is not an empty library. Restore the last complete snapshot
            // (while retaining edits made during the scan) rather than publishing a destructive partial result.
            try
            {
                Publish(known.Values.ToList(), known, false, cancel);
            }
            catch (OperationCanceledException)
            {
            }
        }
        finally
        {
            Interlocked.Decrement(ref _scanning);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    ///     Folds the same file seen through several routes (a real path, the media store, a document-tree URI) into one entry.
    ///     Same <see cref="MediaSources.IdentityKey" /> means the same file; otherwise, when the file behind one of the two is
    ///     unknown (another provider's content URI), equal size, duration, title, artist and album do. Two routes that are
    ///     known to
    ///     lead to different files stay apart: they are real copies. A real path wins over a content URI; ratings and play
    ///     history are kept.
    ///     Does nothing when no identity hook is installed (Windows).
    /// </summary>
    public static List<LibraryItem> Deduplicate(List<LibraryItem> items)
    {
        var identity = MediaSources.IdentityKey;

        if (identity is null || items.Count < 2)
            return items;

        var result = new List<LibraryItem>(items.Count);
        var byKey = new Dictionary<string, int>(StringComparer.Ordinal);
        var bySignature = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var changed = false;

        foreach (var item in items)
        {
            var key = identity(item.Path) ?? item.Path;
            var signature = item.FileSize > 0
                ? $"{item.FileSize}|{Math.Round(item.DurationSeconds)}|{item.Title}|{item.Artist}|{item.Album}"
                : null;
            var at = -1;
            if (byKey.TryGetValue(key, out var sameKey))
                at = sameKey;
            else if (signature is not null && bySignature.TryGetValue(signature, out var sameTags)
                                           && (identity(item.Path) is null || identity(result[sameTags].Path) is null))
                at = sameTags;

            if (at < 0)
            {
                byKey[key] = result.Count;
                if (signature is not null)
                    bySignature.TryAdd(signature, result.Count);
                result.Add(item);

                continue;
            }

            changed = true;
            var kept = result[at];
            var winner = MediaSources.IsContent(kept.Path) && !MediaSources.IsContent(item.Path) ? item : kept;
            result[at] = winner with
            {
                Rating = Math.Max(kept.Rating, item.Rating),
                PlayCount = Math.Max(kept.PlayCount, item.PlayCount),
                LastPlayed = kept.LastPlayed > item.LastPlayed ? kept.LastPlayed : item.LastPlayed
            };
            byKey.TryAdd(key, at);
        }

        return changed ? result : items;
    }

    /// <summary>
    ///     Shows what a scan has found. Anything saved while it runs (a play, a rating) writes the list shown, so that list is
    ///     never only a part of the library: until the scan is <paramref name="complete" />, the items it has not reached
    ///     stay.
    ///     What the user did since the scan began is kept: ratings and plays given meanwhile, and removals.
    ///     <paramref name="known" /> is the library as the scan began.
    /// </summary>
    private void Publish(List<LibraryItem> found, Dictionary<string, LibraryItem> known, bool complete,
        CancellationToken cancel)
    {
        var seen = new HashSet<string>(found.Select(i => i.Path), StringComparer.OrdinalIgnoreCase);
        // The end of a scan drops what is gone, but not what is only out of reach.
        var away = complete
            ? known.Values.Where(i => !seen.Contains(i.Path) && IsAway(i.Path)).Select(i => i.Path)
                .ToHashSet(StringComparer.OrdinalIgnoreCase)
            : null;

        lock (_gate)
        {
            cancel.ThrowIfCancellationRequested();
            var current = new Dictionary<string, LibraryItem>(_items.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var item in _items)
                current[item.Path] = item;

            var result = new List<LibraryItem>(Math.Max(found.Count, _items.Count));

            foreach (var item in found)
            {
                if (_removed.Contains(item.Path))
                    continue;
                var changed = current.TryGetValue(item.Path, out var now)
                              && (!known.TryGetValue(item.Path, out var before) || before.Rating != now.Rating ||
                                  before.PlayCount != now.PlayCount || before.LastPlayed != now.LastPlayed);
                result.Add(changed
                    ? item with { Rating = now!.Rating, PlayCount = now.PlayCount, LastPlayed = now.LastPlayed }
                    : item);
            }

            foreach (var item in _items)
                if (!seen.Contains(item.Path) && (away is null || away.Contains(item.Path)))
                    result.Add(item);

            _items = Deduplicate(result);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    ///     True for a file in one of the library's folders, or added by itself, whose whole drive or share is not there (a USB
    ///     drive unplugged, a network share off line). It stays in the library, with its rating and play history; a file or
    ///     folder deleted from a drive that is there leaves it.
    /// </summary>
    private bool IsAway(string path)
    {
        if (path.Contains("://", StringComparison.Ordinal) || path.StartsWith("mediastore:", StringComparison.Ordinal))
            return false;
        var root = Path.GetPathRoot(path);

        if (string.IsNullOrEmpty(root) || Directory.Exists(root))
            return false;

        lock (_gate)
        {
            return _files.Contains(path) || Folders.Any(f => path.StartsWith(f, StringComparison.OrdinalIgnoreCase));
        }
    }

    // Android keeps a trashed file, and one still being written, next to the others under such a name. Its media store
    // leaves them out; a walk through a folder has to do that itself.
    private static bool IsSetAside(string name)
    {
        return name.StartsWith(".trashed-", StringComparison.Ordinal) ||
               name.StartsWith(".pending-", StringComparison.Ordinal);
    }

    private IEnumerable<SourceFile> EnumerateMedia(CancellationToken cancel)
    {
        // Snapshots: the UI thread may add or remove while a scan runs.
        HashSet<string> removed;
        List<string> files, folders;

        lock (_gate)
        {
            removed = new HashSet<string>(_removed, StringComparer.OrdinalIgnoreCase);
            files = [.. _files];
            folders = [.. Folders];
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var options = new EnumerationOptions
            { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System };

        foreach (var folder in folders.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (MediaSources.Provider is { } provider && provider.Handles(folder))
            {
                // An Android document tree or the device's media store.
                foreach (var found in provider.Enumerate(folder, cancel))
                {
                    cancel.ThrowIfCancellationRequested();
                    var extension = Path.GetExtension(found.DisplayName);

                    if (!removed.Contains(found.Path) && !IsSetAside(found.DisplayName) &&
                        (AudioExtensions.Contains(extension) || VideoExtensions.Contains(extension)) &&
                        seen.Add(found.Path))
                        yield return found;
                }

                continue;
            }

            if (!Directory.Exists(folder))
                continue;

            foreach (var file in Directory.EnumerateFiles(folder, "*", options))
            {
                cancel.ThrowIfCancellationRequested();
                var extension = Path.GetExtension(file);

                if (!removed.Contains(file) && !IsSetAside(Path.GetFileName(file)) &&
                    (AudioExtensions.Contains(extension) || VideoExtensions.Contains(extension)) && seen.Add(file))
                    if (Describe(file) is { } listed)
                        yield return listed;
            }
        }

        foreach (var file in files)
        {
            if (!MediaSources.Exists(file) ||
                folders.Any(f => file.StartsWith(f, StringComparison.OrdinalIgnoreCase)) || !seen.Add(file))
                continue;

            if (MediaSources.IsContent(file))
                yield return new SourceFile(file, 0, DateTime.MinValue,
                    Uri.UnescapeDataString(file[(file.LastIndexOf('/') + 1)..]));
            else if (Describe(file) is { } listed)
                yield return listed;
        }
    }

    /// <summary>Null for a file that went away after it was listed: the scan goes on.</summary>
    private static SourceFile? Describe(string file)
    {
        try
        {
            var info = new FileInfo(file);

            return new SourceFile(file, info.Length, info.LastWriteTimeUtc, info.Name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private LibraryItem Read(SourceFile file)
    {
        MediaItem media;

        try
        {
            media = _reader.Read(file.Path);
        }
        catch (Exception)
        {
            media = new MediaItem(file.Path);
        }

        // A content URI has no file name in it: the title falls back to the display name.
        var name = MediaSources.IsContent(file.Path) || media.Name == Path.GetFileNameWithoutExtension(file.Path)
            ? Path.GetFileNameWithoutExtension(file.DisplayName)
            : media.Name;
        if (!media.Attributes.ContainsKey("Title") && name.Length > 0)
            media.Name = name;
        var extensionOfName = Path.GetExtension(file.DisplayName);
        int.TryParse(media.GetAttribute("TrackNumber"), out var track);

        return new LibraryItem(
            file.Path,
            media.Name,
            media.GetAttribute("Author"),
            media.GetAttribute("Album"),
            media.GetAttribute("Genre"),
            media.GetAttribute("Year"),
            track,
            media.Duration.TotalSeconds,
            VideoExtensions.Contains(extensionOfName) || media.VideoWidth > 0,
            file.Size,
            file.ModifiedUtc);
    }

    /// <summary>
    ///     Restores the folders, files and removals saved by <see cref="AddFolder" />, <see cref="AddFiles" /> and
    ///     <see cref="Remove" />.
    /// </summary>
    public void LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath) ||
                JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath)) is not { } settings)
                return;

            lock (_gate)
            {
                Folders.Clear();
                Folders.AddRange(settings.Folders);
                _files.UnionWith(settings.Files);
                _removed.UnionWith(settings.Removed);
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
        }
    }

    private void SaveSettings()
    {
        try
        {
            Settings settings;

            lock (_gate)
            {
                settings = new Settings([.. Folders], [.. _files], [.. _removed]);
            }

            DataFiles.Write(SettingsPath, JsonSerializer.Serialize(settings));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Watches another folder (saved) and rescans.</summary>
    public void AddFolder(string folder)
    {
        lock (_gate)
        {
            if (!Folders.Contains(folder, StringComparer.OrdinalIgnoreCase))
                Folders.Add(folder);
            _removed.RemoveWhere(p => p.StartsWith(folder, StringComparison.OrdinalIgnoreCase));
        }

        WatchFolders();
        SaveSettings();
        _ = ScanAsync();
    }

    /// <summary>Stops watching a folder (its items leave the library at the next scan).</summary>
    public void RemoveFolder(string folder)
    {
        lock (_gate)
        {
            Folders.RemoveAll(f => string.Equals(f, folder, StringComparison.OrdinalIgnoreCase));
        }

        SaveSettings();
        WatchFolders();
        _ = ScanAsync();
    }

    /// <summary>Adds single files (outside the watched folders too) and rescans.</summary>
    public void AddFiles(IEnumerable<string> files)
    {
        var added = files.ToList(); // read outside the lock: it may be a lazy sequence

        lock (_gate)
        {
            foreach (var file in added)
            {
                _files.Add(file);
                _removed.Remove(file);
            }
        }

        SaveSettings();
        _ = ScanAsync();
    }

    /// <summary>Removes items from the library (the files stay on disk; later scans skip them).</summary>
    public void Remove(IEnumerable<string> paths)
    {
        var set = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);

        lock (_gate)
        {
            _removed.UnionWith(set);
            _files.ExceptWith(set);
            _items = _items.Where(i => !set.Contains(i.Path)).ToList();
        }

        SaveSettings();
        SaveCache();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Lists items hidden by <see cref="Remove" /> again (the next scan finds them).</summary>
    public void Unhide(IEnumerable<string> paths, IEnumerable<string>? singleFiles = null)
    {
        var back = paths.ToList();
        var single = singleFiles?.ToList();

        lock (_gate)
        {
            _removed.ExceptWith(back);
            if (single is not null)
                _files.UnionWith(single);
        }

        SaveSettings();
    }

    /// <summary>True for a file added by itself rather than found in a watched folder.</summary>
    public bool IsAddedFile(string path)
    {
        lock (_gate)
        {
            return _files.Contains(path);
        }
    }

    // ---- Ratings, play history, folder watching -------------------------------------------------

    /// <summary>Sets rating, play count and last played together (an extra copy's history joining another's).</summary>
    public void SetHistory(string path, int rating, int playCount, DateTime lastPlayed)
    {
        Update(path,
            item => item with
            {
                Rating = Math.Clamp(rating, 0, 5), PlayCount = Math.Max(0, playCount), LastPlayed = lastPlayed
            });
    }

    /// <summary>Sets a star rating (0 – 5).</summary>
    public void SetRating(string path, int stars)
    {
        Update(path, item => item with { Rating = Math.Clamp(stars, 0, 5) });
    }

    /// <summary>Counts a play (called when an item starts).</summary>
    public void RecordPlay(string path)
    {
        Update(path, item => item with { PlayCount = item.PlayCount + 1, LastPlayed = DateTime.UtcNow }, false);
    }

    private void Update(string path, Func<LibraryItem, LibraryItem> change, bool atOnce = true)
    {
        List<LibraryItem> items;

        lock (_gate)
        {
            var index = _items.FindIndex(i => string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase));

            if (index < 0)
                return;
            items = _items.ToList();
            items[index] = change(items[index]);
            _items = items;
        }

        // What the user gave a track is on disk before this returns. A play count comes with every track that starts, on the UI
        // thread: the whole library is not written while that waits.
        if (atOnce)
            SaveCache();
        else
            QueueCache();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Rescans a few seconds after files change in the watched folders.</summary>
    public void WatchFolders()
    {
        foreach (var watcher in _watchers)
            watcher.Dispose();
        _watchers.Clear();

        foreach (var folder in Folders.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
            try
            {
                var watcher = new FileSystemWatcher(folder)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite,
                    InternalBufferSize = 64 * 1024
                };
                // Too many changes at once overflow the buffer and some are lost: only a scan tells what they were.
                watcher.Error += (_, _) => ScheduleRescan();
                FileSystemEventHandler changed = (_, e) =>
                {
                    var extension = Path.GetExtension(e.FullPath);
                    if (extension.Length == 0 || AudioExtensions.Contains(extension) ||
                        VideoExtensions.Contains(extension))
                        ScheduleRescan();
                };
                watcher.Created += changed;
                watcher.Deleted += changed;
                watcher.Changed += changed;
                watcher.Renamed += (_, e) => ScheduleRescan();
                watcher.EnableRaisingEvents = true;
                _watchers.Add(watcher);
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
            {
            }
    }

    private void ScheduleRescan()
    {
        // Watchers call from several threads.
        lock (_watchers)
        {
            _rescanSoon ??= new Timer(_ => ScanAsync(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _rescanSoon.Change(TimeSpan.FromSeconds(3), Timeout.InfiniteTimeSpan);
        }
    }

    // A published list is never changed afterwards (every change makes a new one), so it can be written from any thread.
    // The list is taken when it is written: a save asked for earlier can never put an older list over a newer one.
    private void QueueCache()
    {
        _cache.Save(() => JsonSerializer.SerializeToUtf8Bytes((List<LibraryItem>)Items));
    }

    /// <summary>Writes the library before returning, for the changes that must not be lost.</summary>
    private void SaveCache()
    {
        QueueCache();
        _cache.Flush();
    }

    private sealed class Suspension(MediaLibrary library) : IDisposable
    {

        private bool _done;

        public void Dispose()
        {
            if (_done)
                return;
            _done = true;
            bool scan;

            lock (library._gate)
            {
                scan = --library._suspended == 0 && library._scanWanted;
                if (scan)
                    library._scanWanted = false;
            }

            if (scan)
                _ = library.ScanAsync();
        }

    }


    // ---- What the user changed: added folders and files, removed items --------------------------

    private sealed record Settings(List<string> Folders, List<string> Files, List<string> Removed);

}