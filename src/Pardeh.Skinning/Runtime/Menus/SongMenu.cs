// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning
// 
// > FileName: SongMenu.cs
// 
// ====================================================

using Pardeh.Core.Library;
using Pardeh.Core.Playback;

namespace Pardeh.Skinning.Runtime.Menus;

/// <summary>
///     Where a song was right-clicked: it decides the rows that play, move or remove it. The playing song has none of
///     those.
/// </summary>
public enum SongPlace
{

    Library,

    SavedPlaylist,

    Queue,

    NowPlaying

}

/// <summary>The song a menu is about, and what only the list showing it can do.</summary>
public sealed record SongTarget(MediaItem Item, SongPlace Place, Action Play, Action Remove)
{

    /// <summary>Null: it cannot move that way (the row is greyed in the queue and in a saved playlist).</summary>
    public Action? MoveUp { get; init; }

    public Action? MoveDown { get; init; }

}

/// <summary>
///     The one menu of a song, the same in every list: play and queue, collection and details, find and file, and last the
///     rows that change the list itself. Rows that cannot apply to this song (rating a stream) are left out.
/// </summary>
public static class SongMenu
{

    public static IReadOnlyList<MenuEntry> Build(SkinSession session, SkinView view, SongTarget target)
    {
        var item = target.Item;
        var player = session.Player;
        var source = item.Source;
        var isAddress = source.Contains("://", StringComparison.Ordinal);
        var stored =
            session.Library?.Items.FirstOrDefault(i =>
                string.Equals(i.Path, source, StringComparison.OrdinalIgnoreCase));

        var playing = target.Place == SongPlace.NowPlaying;
        var entries = new List<MenuEntry>();

        if (!playing)
        {
            entries.Add(MenuEntry.Item("song.play", "Play", target.Play) with { IsDefault = true });
            entries.Add(MenuEntry.Item("song.playNext", "Play Next", () => PlayNext(session, item)) with
            {
                Enabled = !(target.Place == SongPlace.Queue && ReferenceEquals(player.CurrentPlaylist.Current, item))
            });
            if (target.Place != SongPlace.Queue)
                entries.Add(MenuEntry.Item("song.addToQueue", "Add to Queue",
                    () => GroupMenu.AddToQueue(player, [item])));
        }

        if (!isAddress && session.Playlists is { } store)
            entries.Add(CollectionMenu.AddToPlaylist(session, view, store, "song", [source]));

        entries.Add(MenuEntry.Separator);

        if (player.Favorites is not null)
        {
            var favorite = player.IsFavorite(item);
            entries.Add(MenuEntry.Check("song.favourite", "Favourite", favorite,
                () => player.SetFavorite(!favorite, item)));
        }

        if (stored is not null)
        {
            entries.Add(Rating(session, view, stored));
            entries.Add(MenuEntry.Item("song.editInfo", "Edit Info...",
                () => session.Host.RunCommand("editTags", [source])));
        }

        if (session.CanFixInfo?.Invoke(source) == true)
            entries.Add(MenuEntry.Item("song.fixInfo", "Fix Info...",
                () => session.Host.RunCommand("fixInfo", [source])));
        if (session.CanFindCopies?.Invoke(source) == true)
            entries.Add(MenuEntry.Item("song.findCopies", "Find Copies and Similar...",
                () => session.Host.RunCommand("findCopies", [source])));

        entries.Add(MenuEntry.Separator);

        // The library lists songs by artist and album; a video is in neither.
        if (stored is { IsVideo: false })
        {
            if (stored.Artist.Length > 0)
                entries.Add(GoTo(session, "song.goToArtist", "Go to Artist", "artist", stored.Artist));
            if (stored.Album.Length > 0)
                entries.Add(GoTo(session, "song.goToAlbum", "Go to Album", "album", stored.Album));
        }

        if (!isAddress)
            entries.Add(MenuEntry.Item("song.showInFolder", "Show in Folder",
                    () => session.Host.RunCommand("reveal", [source])) with
                {
                    DesktopOnly = true
                });
        entries.Add(Copy(session, item, isAddress));
        if (!isAddress)
            entries.Add(MenuEntry.Item("song.properties", "Properties...",
                () => session.Host.RunCommand("properties", [item, stored])));

        if (playing)
            return MenuEntries.Tidy(entries);

        entries.Add(MenuEntry.Separator);

        if (target.Place != SongPlace.Library)
        {
            entries.Add(Move("song.moveUp", "Move Up", target.MoveUp));
            entries.Add(Move("song.moveDown", "Move Down", target.MoveDown));
        }

        var from = target.Place switch
        {
            SongPlace.Queue => "Queue", SongPlace.SavedPlaylist => "Playlist", _ => "Library"
        };
        entries.Add(MenuEntry.Item("song.remove", "Remove from " + from, target.Remove));

        return MenuEntries.Tidy(entries);
    }

    private static MenuEntry GoTo(SkinSession session, string id, string text, string kind, string name)
    {
        return MenuEntry.Item(id, text, () => session.Host.RunCommand("goToGroup", [kind, name]));
    }

    private static MenuEntry Move(string id, string text, Action? move)
    {
        return MenuEntry.Item(id, text, move ?? (() => { })) with { Enabled = move is not null };
    }

    private static void PlayNext(SkinSession session, MediaItem item)
    {
        var player = session.Player;
        player.CurrentPlaylist.PlayNext(item);
        if (player.CurrentMedia is null && player.CurrentPlaylist.Count == 1)
            player.PlayItem(0); // nothing is on: next is now
    }

    private static MenuEntry Rating(SkinSession session, SkinView view, LibraryItem stored)
    {
        var children = new[] { 5, 4, 3, 2, 1, 0 }.Select(stars => MenuEntry.Radio(
            "song.rate:" + stars,
            stars == 0 ? "Unrated" : $"{new string('★', stars)}  {stars} {(stars == 1 ? "star" : "stars")}",
            stored.Rating == stars,
            () =>
            {
                session.Library?.SetRating(stored.Path, stars);
                session.OnLibraryChanged();
                view.Invalidate();
            }));

        return MenuEntry.Submenu("song.rating", "Rating", children);
    }

    private static MenuEntry Copy(SkinSession session, MediaItem item, bool isAddress)
    {
        var title = item.GetAttribute("title");
        var artist = item.GetAttribute("author");

        void Text(string value)
        {
            session.Host.RunCommand("copyText", [value]);
        }

        return MenuEntry.Submenu("song.copy", "Copy",
        [
            MenuEntry.Item("song.copyName", artist.Length > 0 ? "Artist and Title" : "Title",
                () => Text(artist.Length > 0 ? $"{artist} - {title}" : title)),
            MenuEntry.Item("song.copyPath", isAddress ? "Address" : "File Path", () => Text(item.Source))
        ]);
    }

}