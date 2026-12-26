// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: QueueStore.cs
// 
// ====================================================

using System.Text.Json;
using Pardeh.Core.Changes;
using Pardeh.Core.Playback;
using Pardeh.Core.Storage;

namespace Pardeh.UI;

/// <summary>
///     The queue of the last session (the items, the one that was current and where it was), saved as <c>queue.json</c> in
///     the data folder
///     and put back at start-up with the track loaded and paused, so the app does not open empty.
/// </summary>
internal sealed class QueueStore
{

    private static readonly string FilePath = Path.Combine(AppPaths.DataDirectory, "queue.json");

    private readonly BackgroundFile _file = new(FilePath);

    private readonly MediaPlayer _player;

    private State? _last;

    public QueueStore(MediaPlayer player)
    {
        _player = player;
    }

    /// <summary>Writes a queue still waiting to be saved: when the app closes or goes to the background.</summary>
    public void Flush()
    {
        _file.Flush();
    }

    /// <summary>Writes the queue when it differs from what is on disk (cheap when nothing changed).</summary>
    public void Save()
    {
        try
        {
            var playlist = _player.CurrentPlaylist;

            if (playlist.Count == 0)
                return; // a cleared queue keeps the last saved one only until the user plays something else; never overwrite with "nothing"
            // Addresses that carry a login or an access token are never written to disk.
            var current = Math.Max(0, playlist.CurrentIndex);
            var index = current - playlist.Items.Take(current).Count(i => NetworkMedia.HasSecret(i.Source));
            var keptCurrent = current >= playlist.Count || !NetworkMedia.HasSecret(playlist.Items[current].Source);
            var items = playlist.Items
                .Where(i => !NetworkMedia.HasSecret(i.Source))
                .Select(i => new Entry(i.Source, i.Name, i.Duration.TotalSeconds,
                    new Dictionary<string, string>(i.Attributes)))
                .ToList();

            if (items.Count == 0)
                return;
            var position = _player.CurrentMedia is null || !keptCurrent ? 0 : _player.CurrentPosition;
            var state = new State(items, Math.Clamp(index, 0, items.Count - 1), position);

            if (_last is { } last && Same(last, state))
                return;
            _last = state;
            // Saved every few seconds while playing, from the UI thread: the text is made and written elsewhere. The state
            // holds copies, so nothing changes under it.
            _file.Save(() => JsonSerializer.SerializeToUtf8Bytes(state));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // A queue that cannot be saved is not worth interrupting playback for.
        }
    }

    private static bool Same(State a, State b)
    {
        if (a.Index != b.Index || a.Position != b.Position || a.Items.Count != b.Items.Count)
            return false;

        for (var i = 0; i < a.Items.Count; i++)
        {
            Entry x = a.Items[i], y = b.Items[i];

            if (x.Source != y.Source || x.Name != y.Name || x.Duration != y.Duration ||
                x.Attributes.Count != y.Attributes.Count)
                return false;

            foreach (var (key, value) in x.Attributes)
                if (!y.Attributes.TryGetValue(key, out var other) || other != value)
                    return false;
        }

        return true;
    }

    /// <summary>Loads the saved queue into the player, paused. Returns false when there is none (or its files are gone).</summary>
    public bool Restore()
    {
        try
        {
            if (!File.Exists(FilePath) || JsonSerializer.Deserialize<State>(File.ReadAllText(FilePath)) is not
                    { Items.Count: > 0 } state)
                return false;
            var items = new List<MediaItem>();
            var index = state.Index;

            for (var i = 0; i < state.Items.Count; i++)
            {
                var entry = state.Items[i];
                var isUrl = entry.Source.Contains("://", StringComparison.Ordinal) &&
                            !entry.Source.StartsWith("file://", StringComparison.Ordinal);

                if (!isUrl && !entry.Source.StartsWith("content://", StringComparison.Ordinal) &&
                    !File.Exists(entry.Source))
                {
                    if (i < state.Index)
                        index--;

                    continue; // the file is gone
                }

                var item = new MediaItem(entry.Source)
                    { Name = entry.Name, Duration = TimeSpan.FromSeconds(entry.Duration) };
                foreach (var (key, value) in entry.Attributes)
                    item.Attributes[key] = value;
                items.Add(item);
            }

            if (items.Count == 0)
                return false;
            _last = null;
            _player.RestoreQueue(items, Math.Max(0, index), state.Position);

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }

    public sealed record Entry(string Source, string Name, double Duration, Dictionary<string, string> Attributes);

    public sealed record State(List<Entry> Items, int Index, double Position);

    /// <summary>
    ///     The saved queue while the app has none yet: when a change to a file is finished at start-up, <c>queue.json</c>
    ///     follows
    ///     it before it is restored.
    /// </summary>
    public sealed class SavedQueue : IQueueLink
    {

        public void Relink(string oldSource, string newSource, MediaItem fresh)
        {
            Rewrite(oldSource, entry =>
                new Entry(newSource, fresh.Name,
                    fresh.Duration > TimeSpan.Zero ? fresh.Duration.TotalSeconds : entry.Duration,
                    new Dictionary<string, string>(fresh.Attributes)));
        }

        public void Remove(string source)
        {
            Rewrite(source, _ => null);
        }

        private static void Rewrite(string source, Func<Entry, Entry?> change)
        {
            try
            {
                if (!File.Exists(FilePath) || JsonSerializer.Deserialize<State>(File.ReadAllText(FilePath)) is not
                        { } state)
                    return;
                var items = new List<Entry>();
                var index = state.Index;
                var changed = false;

                for (var i = 0; i < state.Items.Count; i++)
                {
                    var entry = state.Items[i];
                    var now = string.Equals(entry.Source, source, StringComparison.OrdinalIgnoreCase)
                        ? change(entry)
                        : entry;
                    changed |= !ReferenceEquals(now, entry);
                    if (now is not null)
                        items.Add(now);
                    else if (i < state.Index)
                        index--;
                }

                if (changed)
                    DataFiles.Write(FilePath,
                        JsonSerializer.Serialize(state with
                        {
                            Items = items, Index = Math.Clamp(index, 0, Math.Max(0, items.Count - 1))
                        }));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
            }
        }

    }

}