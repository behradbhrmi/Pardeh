// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning
// 
// > FileName: QueueMenu.cs
// 
// ====================================================

using Pardeh.Core.Library;
using Pardeh.Skinning.Runtime.Elements;

namespace Pardeh.Skinning.Runtime.Menus;

/// <summary>The menu of the queue itself: its empty space, and Now Playing in the library tree.</summary>
public static class QueueMenu
{

    private static readonly SortField[] Fields =
        [SortField.Title, SortField.Artist, SortField.Album, SortField.Duration, SortField.Year, SortField.Default];

    /// <param name="goToPlaying">Scrolls the list to the playing song; null where there is no such list.</param>
    public static IReadOnlyList<MenuEntry> Build(SkinSession session, SkinView view, Action? goToPlaying = null)
    {
        var player = session.Player;
        var list = player.CurrentPlaylist;
        var any = list.Count > 0;

        void Do(Action act)
        {
            act();
            view.Invalidate();
        }

        var sort = Fields.Select(field =>
        {
            var active = list.SortedBy is { } sorted && sorted.Field == field;
            var descending = active && list.SortedBy!.Value.Descending;
            var label = field == SortField.Default ? "Order Added" : SortSpec.Label(field);
            if (active)
                label += descending ? " (Descending)" : " (Ascending)";

            // Choosing the active field again turns it round.
            return MenuEntry.Radio("queue.sort:" + field, label, active,
                () => Do(() => list.Sort(new SortSpec(field, active && !descending))));
        });

        var entries = new List<MenuEntry>
        {
            // Add Files adds to what is queued; Open Folder plays the folder in its place.
            MenuEntry.Item("queue.addFiles", "Add Files...", () => session.Host.RunCommand("queueAddFiles", [])),
            MenuEntry.Item("queue.openFolder", "Open Folder...", () => session.Host.RunCommand("openFolder", [])) with
            {
                DesktopOnly = true
            },
            MenuEntry.Separator,
            MenuEntry.Submenu("queue.sort", "Sort By", sort) with { Enabled = any },
            MenuEntry.Item("queue.reverse", "Reverse Order", () => Do(list.Reverse)) with { Enabled = any },
            MenuEntry.Item("queue.shuffleNow", "Shuffle Now", () => Do(list.Randomize)) with { Enabled = any },
            MenuEntry.Item("queue.removeDuplicates", "Remove Duplicates",
                    () => Do(() => session.Host.Log($"Queue: {list.RemoveDuplicates()} duplicate(s) removed"))) with
                {
                    Enabled = any
                },
            MenuEntry.Separator
        };

        if (session.Playlists is { } store)
        {
            void SaveAs(string name)
            {
                if (string.IsNullOrWhiteSpace(name))
                    return;
                if (store.Names.Contains(name.Trim(), StringComparer.OrdinalIgnoreCase))
                    session.Host.ShowMessage($"\"{name.Trim()}\" is already the name of a playlist.");
                else
                    CollectionMenu.Save(session, view,
                        () => store.Append(name.Trim(),
                            list.Items.Where(CollectionMenu.Listable).Select(i => i.Source).ToList()));
            }

            entries.Add(MenuEntry.Item("queue.saveAsPlaylist", "Save as Playlist...",
                    () => session.Host.RunCommand("prompt",
                        ["Save the queue as a playlist", list.Name, (Action<string>)SaveAs]))
                with
                {
                    Enabled = list.Items.Any(CollectionMenu.Listable)
                });
        }

        if (goToPlaying is not null)
            entries.Add(MenuEntry.Item("queue.goToPlaying", "Go to Now Playing", goToPlaying) with
            {
                Enabled = list.CurrentIndex >= 0
            });
        entries.Add(MenuEntry.Separator);
        // The second step is the confirmation.
        entries.Add(MenuEntry.Submenu("queue.clear", "Clear Queue",
            [
                MenuEntry.Item("queue.clearConfirm",
                    list.Count == 1 ? "Yes, Remove the Song" : $"Yes, Remove All {list.Count} Songs", () => Do(() =>
                    {
                        player.Stop();
                        list.Clear();
                    }))
            ]) with
            {
                Enabled = any
            });
        // Where this menu takes the place of the app menu, the app menu stays one step away.
        entries.Add(MenuEntry.Separator);
        entries.Add(MenuEntry.Item("queue.playerMenu", "Player Menu...", () => session.Host.RunCommand("appMenu", [])));

        return MenuEntries.Tidy(entries);
    }

    /// <summary>The queue sort/tools sheet used by the phone's dedicated sort button.</summary>
    public static IReadOnlyList<MenuEntry> BuildSortTools(SkinSession session, SkinView view)
    {
        var list = session.Player.CurrentPlaylist;
        var fields = Fields.Select(field =>
        {
            var active = list.SortedBy is { } sorted && sorted.Field == field;
            var descending = active && list.SortedBy!.Value.Descending;
            var label = field == SortField.Default ? "Order added" : SortSpec.Label(field);
            if (active)
                label += descending ? " (descending)" : " (ascending)";

            return MenuEntry.Radio("queue.sort:" + field, label, active, () =>
            {
                list.Sort(new SortSpec(field, active && !descending));
                view.Invalidate();
            });
        }).ToList();

        void Change(Action action)
        {
            action();
            view.Invalidate();
        }

        var entries = new List<MenuEntry>
        {
            MenuEntry.Submenu("queue.sort", "Sort by", fields) with { Enabled = list.Count > 0 },
            MenuEntry.Item("queue.reverse", "Reverse order", () => Change(list.Reverse)) with
            {
                Enabled = list.Count > 0
            },
            MenuEntry.Item("queue.shuffleNow", "Shuffle now", () => Change(list.Randomize)) with
            {
                Enabled = list.Count > 0
            },
            MenuEntry.Item("queue.removeDuplicates", "Remove duplicates",
                    () => Change(() => session.Host.Log($"Queue: {list.RemoveDuplicates()} duplicate(s) removed"))) with
                {
                    Enabled = list.Count > 0
                },
            MenuEntry.Submenu("queue.clear", "Clear the queue",
                [
                    MenuEntry.Item("queue.clearConfirm",
                        list.Count == 1 ? "Yes, clear the song" : $"Yes, clear all {list.Count} songs", () =>
                            Change(() =>
                            {
                                session.Player.Stop();
                                list.Clear();
                            }))
                ]) with
                {
                    Enabled = list.Count > 0
                }
        };

        if (FindQueueList(view.Root) is { } queueList && list.Count > 0)
        {
            entries.Add(MenuEntry.Item("queue.goToPlaying", "Go to now playing", queueList.ScrollToCurrent) with
            {
                Enabled = list.CurrentIndex >= 0
            });
            entries.Add(MenuEntry.Item("queue.goToFirst", "Jump to the first song", queueList.ScrollToTop));
            entries.Add(MenuEntry.Item("queue.goToLast", "Jump to the last song", queueList.ScrollToBottom));
        }

        return MenuEntries.Tidy(entries);
    }

    private static PlaylistElement? FindQueueList(SkinElement element)
    {
        if (element is PlaylistElement { Visible: true } found)
            return found;

        foreach (var child in element.Children)
            if (FindQueueList(child) is { } nested)
                return nested;

        return null;
    }

    /// <summary>The queue filter sheet used by the phone's dedicated filter button.</summary>
    public static IReadOnlyList<MenuEntry> BuildFilterTools(SkinSession session, SkinView view)
    {
        var filter = session.Player.CurrentPlaylist.Filter;
        var entries = new List<MenuEntry>
        {
            MenuEntry.Item("queue.filter.text",
                filter.Text.Length > 0 ? $"Filter by text... (\"{filter.Text}\")" : "Filter by text...",
                () => session.Host.RunCommand("prompt", [
                    "Show queue rows containing:", filter.Text, (Action<string>)(text =>
                    {
                        filter.Text = text;
                        view.Invalidate();
                    })
                ])),
            MenuEntry.Check("queue.filter.favorites", "Favourites only", filter.FavoritesOnly, () =>
            {
                filter.FavoritesOnly = !filter.FavoritesOnly;
                view.Invalidate();
            })
        };
        if (filter.IsActive)
            entries.Add(MenuEntry.Item("queue.filter.clear", "Show everything", () =>
            {
                filter.Clear();
                view.Invalidate();
            }));

        return MenuEntries.Tidy(entries);
    }

}