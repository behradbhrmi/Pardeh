// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning
// 
// > FileName: GroupMenu.cs
// 
// ====================================================

using Pardeh.Core.Playback;

namespace Pardeh.Skinning.Runtime.Menus;

/// <summary>A group of songs: an artist, album, genre or saved playlist in the library tree.</summary>
public sealed record GroupTarget(IReadOnlyList<MediaItem> Items)
{

    /// <summary>The saved playlist's name; null for the other groups.</summary>
    public string? Playlist { get; init; }

    /// <summary>The playlist now has another name, is a new copy, or is gone (null).</summary>
    public Action<string?>? PlaylistChanged { get; init; }

}

/// <summary>The menu of a group: play and queue, collection, and for a saved playlist what can be done with its file.</summary>
public static class GroupMenu
{

    public static IReadOnlyList<MenuEntry> Build(SkinSession session, SkinView view, GroupTarget target)
    {
        var player = session.Player;
        var items = target.Items;
        var any = items.Count > 0;
        var entries = new List<MenuEntry>
        {
            MenuEntry.Item("group.play", "Play", () => player.OpenItems(items, 0)) with
            {
                IsDefault = true, Enabled = any
            },
            MenuEntry.Item("group.shufflePlay", "Shuffle Play", () => ShufflePlay(player, items)) with
            {
                Enabled = any
            },
            MenuEntry.Item("group.playNext", "Play Next", () => PlayNext(player, items)) with { Enabled = any },
            MenuEntry.Item("group.addToQueue", "Add to Queue", () => AddToQueue(player, items)) with { Enabled = any }
        };
        var files = items.Where(CollectionMenu.Listable).Select(i => i.Source).ToList();
        if (files.Count > 0 && session.Playlists is { } store)
            entries.Add(CollectionMenu.AddToPlaylist(session, view, store, "group", files, target.Playlist));

        if (target.Playlist is { } name && session.Playlists is not null)
        {
            entries.Add(MenuEntry.Separator);
            entries.AddRange(PlaylistRows(session, view, name, target.PlaylistChanged));
        }

        return MenuEntries.Tidy(entries);
    }

    private static void ShufflePlay(MediaPlayer player, IReadOnlyList<MediaItem> items)
    {
        player.Shuffle = false;
        player.OpenItems(items, Random.Shared.Next(items.Count));
        player.Shuffle = true; // turned on with the first song current: the whole group is still ahead
    }

    private static void PlayNext(MediaPlayer player, IReadOnlyList<MediaItem> items)
    {
        var wasEmpty = player.CurrentPlaylist.Count == 0;
        player.CurrentPlaylist.PlayNext(items);
        if (wasEmpty && player.CurrentMedia is null)
            player.PlayItem(0); // nothing is on: next is now
    }

    internal static void AddToQueue(MediaPlayer player, IReadOnlyList<MediaItem> items)
    {
        var wasEmpty = player.CurrentPlaylist.Count == 0;
        foreach (var item in items)
            player.CurrentPlaylist.Add(item);
        if (wasEmpty && player.CurrentMedia is null)
            player.PlayItem(0);
    }

    private static IEnumerable<MenuEntry> PlaylistRows(SkinSession session, SkinView view, string name,
        Action<string?>? changed)
    {
        var store = session.Playlists!;

        void Rename(string typed)
        {
            var newName = typed.Trim();

            if (newName.Length == 0 || newName == name)
                return;
            CollectionMenu.Save(session, view, () =>
            {
                if (store.Rename(name, newName))
                    changed?.Invoke(newName);
                else
                    session.Host.ShowMessage($"\"{newName}\" is already the name of a playlist.");
            });
        }

        yield return MenuEntry.Item("playlist.rename", "Rename...",
            () => session.Host.RunCommand("prompt", ["Rename the playlist", name, (Action<string>)Rename]));
        yield return MenuEntry.Item("playlist.duplicate", "Duplicate", () => CollectionMenu.Save(session, view, () =>
        {
            if (store.Duplicate(name) is { } copy)
                changed?.Invoke(copy);
        }));
        yield return MenuEntry.Item("playlist.export", "Export...",
            () => session.Host.RunCommand("exportPlaylist", [name]));
        yield return MenuEntry.Item("playlist.showInFolder", "Show in Folder",
                () => session.Host.RunCommand("reveal", [store.FilePath(name)])) with
            {
                DesktopOnly = true
            };
        yield return MenuEntry.Separator;

        // The second step is the confirmation.
        yield return MenuEntry.Submenu("playlist.delete", "Delete Playlist",
        [
            MenuEntry.Item("playlist.deleteConfirm", $"Yes, Delete \"{name}\"", () => CollectionMenu.Save(session, view,
                () =>
                {
                    store.Delete(name);
                    changed?.Invoke(null);
                }))
        ]);
    }

}