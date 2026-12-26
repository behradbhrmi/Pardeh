// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning
// 
// > FileName: CollectionMenu.cs
// 
// ====================================================

using Pardeh.Core.Library;
using Pardeh.Core.Playback;

namespace Pardeh.Skinning.Runtime.Menus;

/// <summary>The "Add to Playlist" submenu, shared by one song and a group of songs.</summary>
internal static class CollectionMenu
{

    /// <param name="prefix">The id prefix of the menu it is in ("song", "group").</param>
    /// <param name="except">A playlist to leave out: the one the songs come from.</param>
    public static MenuEntry AddToPlaylist(SkinSession session, SkinView view, PlaylistStore store, string prefix,
        IReadOnlyList<string> sources, string? except = null)
    {
        void Add(string name)
        {
            if (!string.IsNullOrWhiteSpace(name))
                // Appending also covers a "new" playlist with the name of one that exists: it keeps its songs.
                Save(session, view, () => store.Append(name.Trim(), sources));
        }

        List<MenuEntry> children =
        [
            MenuEntry.Item(prefix + ".newPlaylist", "New Playlist...",
                () => session.Host.RunCommand("prompt",
                    ["Name of the new playlist", "My Playlist", (Action<string>)Add])),
            MenuEntry.Separator
        ];
        children.AddRange(store.Names.Where(n => !string.Equals(n, except, StringComparison.OrdinalIgnoreCase))
            .Select(name => MenuEntry.Item(prefix + ".toPlaylist:" + name, name, () => Add(name))));

        return MenuEntry.Submenu(prefix + ".addToPlaylist", "Add to Playlist", children);
    }

    /// <summary>Runs a change to a playlist file, says so if it fails, and shows the result.</summary>
    public static void Save(SkinSession session, SkinView view, Action change)
    {
        try
        {
            change();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            session.Host.ShowMessage("The playlist could not be saved. " + ex.Message);
        }

        session.OnLibraryChanged();
        view.Invalidate();
    }

    /// <summary>A file that a playlist can list: not a stream (its address may carry a password).</summary>
    public static bool Listable(MediaItem item)
    {
        return !item.Source.Contains("://", StringComparison.Ordinal);
    }

}