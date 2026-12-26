// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: ContextMenuTests.cs
// 
// ====================================================

using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Pardeh.Core.Library;
using Pardeh.Core.Playback;
using Pardeh.Skinning.Runtime.Elements;
using Pardeh.Skinning.Runtime.Menus;
using Pardeh.Skinning.Wmp;
using Pardeh.UI;
using Pardeh.UI.Rendering;

namespace Pardeh.Skinning.Tests;

public sealed class ContextMenuTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "pardeh-menus-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    // ---- The model ----------------------------------------------------------------------------------

    [Fact]
    public void Tidy_drops_loose_and_doubled_separators_and_empty_submenus()
    {
        var item = MenuEntry.Item("a", "A", () => { });
        var tidy = MenuEntries.Tidy(
        [
            MenuEntry.Separator, item, MenuEntry.Separator, MenuEntry.Submenu("empty", "Empty", [MenuEntry.Separator]),
            MenuEntry.Separator, item, MenuEntry.Separator,
        ]);
        Assert.Equal([MenuEntryKind.Action, MenuEntryKind.Separator, MenuEntryKind.Action], tidy.Select(e => e.Kind));
    }

    // ---- Play Next ----------------------------------------------------------------------------------

    private static Playlist Queue(params string[] names)
    {
        var list = new Playlist("q");
        foreach (var name in names)
            list.Add(new MediaItem($"/m/{name}.mp3"));
        return list;
    }

    [Theory]
    [InlineData(1, 3, "a,b,d,c")] // from below the current item
    [InlineData(2, 0, "b,c,a,d")] // from above it: the current item shifts up
    [InlineData(-1, 2, "c,a,b,d")] // nothing is current
    public void Play_next_puts_a_listed_item_after_the_current_one(int current, int chosen, string expected)
    {
        var list = Queue("a", "b", "c", "d");
        list.SetCurrent(current);
        var playing = list.Current;
        var item = list.Items[chosen];
        list.PlayNext(item);
        Assert.Equal(expected, string.Join(',', list.Items.Select(i => i.Name)));
        Assert.Same(playing, list.Current);
        if (current >= 0)
            Assert.Same(item, list.PeekNext());
    }

    [Fact]
    public void Play_next_is_what_plays_next_under_shuffle_and_keeps_the_rest_of_the_order()
    {
        // The shuffle order is random: several runs.
        for (var run = 0; run < 25; run++)
        {
            var list = Queue("a", "b", "c", "d", "e", "f");
            list.SetCurrent(2);
            list.Shuffle = true;
            var second = list.PeekNext()!;
            var added = new MediaItem("/m/new.mp3");
            list.PlayNext(added);
            Assert.Same(added, list.PeekNext());
            Assert.True(list.MoveNext());
            Assert.Same(second, list.PeekNext()); // what was next now comes after it

            var listed = list.Items.First(i => !ReferenceEquals(i, list.Current) && !ReferenceEquals(i, second));
            list.PlayNext(listed);
            Assert.Same(listed, list.PeekNext());
            Assert.Equal(7, list.Count);
        }
    }

    [Fact]
    public void Appending_to_a_playlist_keeps_its_songs_and_comment_lines()
    {
        var store = new PlaylistStore(_folder);
        Directory.CreateDirectory(_folder);
        File.WriteAllLines(Path.Combine(_folder, "Mix.m3u8"), ["#EXTM3U", "#EXTINF:1,One", "/m/one.mp3"]);
        store.Append("Mix", "/m/two.mp3");
        Assert.Equal(["#EXTM3U", "#EXTINF:1,One", "/m/one.mp3", "/m/two.mp3"], File.ReadAllLines(Path.Combine(_folder, "Mix.m3u8")));
        store.Append("Fresh", "/m/two.mp3");
        Assert.Equal(["/m/two.mp3"], store.Read("Fresh"));
    }

    // ---- The song menu ------------------------------------------------------------------------------

    private static IReadOnlyList<MenuEntry> SongRows(SongPlace place, string source, PlaylistStore? playlists = null)
    {
        var package = WmzLoader.FromFiles(new() { ["t.wms"] = Encoding.UTF8.GetBytes("""<THEME><VIEW width="100" height="100"/></THEME>""") }, "memory://menu");
        var (session, player, _, _) = TestSkins.Start(package);
        player.Favorites = new FavoritesStore();
        session.Playlists = playlists;
        return SongMenu.Build(session, session.CurrentView!, new SongTarget(new MediaItem(source), place, () => { }, () => { }));
    }

    private static string Ids(IEnumerable<MenuEntry> rows) =>
        string.Join(' ', rows.Select(r => r.Kind == MenuEntryKind.Separator ? "|" : r.Id.Replace("song.", string.Empty)));

    [Fact]
    public void A_song_has_the_same_rows_in_every_list_apart_from_the_ones_of_the_list()
    {
        var store = new PlaylistStore(_folder);
        const string folder = "showInFolder ";
        Assert.Equal($"play playNext addToQueue addToPlaylist | favourite | {folder}copy properties | remove",
            Ids(SongRows(SongPlace.Library, "/m/a.mp3", store)));
        Assert.Equal($"play playNext addToPlaylist | favourite | {folder}copy properties | moveUp moveDown remove",
            Ids(SongRows(SongPlace.Queue, "/m/a.mp3", store)));
        Assert.Equal($"play playNext addToQueue addToPlaylist | favourite | {folder}copy properties | moveUp moveDown remove",
            Ids(SongRows(SongPlace.SavedPlaylist, "/m/a.mp3", store)));
        Assert.Equal(["Remove from Library", "Remove from Queue", "Remove from Playlist"],
            new[] { SongPlace.Library, SongPlace.Queue, SongPlace.SavedPlaylist }.Select(p => SongRows(p, "/m/a.mp3")[^1].Text));
    }

    [Fact]
    public void A_stream_has_no_file_rows_and_a_row_that_cannot_move_is_greyed()
    {
        var rows = SongRows(SongPlace.Queue, "http://radio.example/stream", new PlaylistStore(_folder));
        Assert.Equal("play playNext | favourite | copy | moveUp moveDown remove", Ids(rows));
        Assert.False(rows.Single(r => r.Id == "song.moveUp").Enabled);
        Assert.True(rows[0].IsDefault);
        Assert.Equal("Address", rows.Single(r => r.Id == "song.copy").Children[^1].Text);
    }

    [Fact]
    public void The_library_menu_acts_on_its_own_row_and_greys_moves_at_the_ends()
    {
        const string wms = """<THEME><VIEW width="700" height="400"><LIBRARY id="lib" width="700" height="400"/></VIEW></THEME>""";
        var package = WmzLoader.FromFiles(new() { ["t.wms"] = Encoding.UTF8.GetBytes(wms) }, "memory://library");
        var (session, player, _, host) = TestSkins.Start(package);
        foreach (var name in new[] { "bravo", "alpha", "charlie" })
            player.CurrentPlaylist.Add(new MediaItem($"/m/{name}.mp3"));
        var library = (LibraryElement)session.CurrentView!.FindById("lib")!;
        library.Select("nowplaying");
        Assert.Equal(3, library.Tracks.Count);
        var x = library.ListLeft + 150;
        var first = Enumerable.Range(0, 400).First(y => library.OnContextMenu(x, y));

        IReadOnlyList<MenuEntry> RowMenu(int row)
        {
            Assert.True(library.OnContextMenu(x, first + library.RowH * row + 1));
            return host.LastMenu!;
        }

        MenuEntry Row(IReadOnlyList<MenuEntry> menu, string id) => menu.Single(e => e.Id == id);

        var top = RowMenu(0);
        Assert.False(Row(top, "song.moveUp").Enabled);
        Assert.True(Row(top, "song.moveDown").Enabled);
        Assert.Equal("Remove from Queue", top[^1].Text);

        // A choice acts on the song the menu was opened for, even if the queue changed while it was open.
        var alpha = RowMenu(1);
        player.CurrentPlaylist.RemoveAt(0);
        Assert.Equal(2, library.Tracks.Count);
        Row(alpha, "song.remove").Run!();
        Assert.Equal(["charlie"], player.CurrentPlaylist.Items.Select(i => i.Name));
    }

    // ---- Groups and the queue -----------------------------------------------------------------------

    private static (Pardeh.Skinning.Runtime.SkinSession Session, MediaPlayer Player, FakeHost Host) Bare()
    {
        var package = WmzLoader.FromFiles(new() { ["t.wms"] = Encoding.UTF8.GetBytes("""<THEME><VIEW width="100" height="100"/></THEME>""") }, "memory://menu");
        var (session, player, _, host) = TestSkins.Start(package);
        return (session, player, host);
    }

    private static MediaItem[] Songs(params string[] names) => names.Select(n => new MediaItem($"/m/{n}.mp3")).ToArray();

    private static MenuEntry Find(IEnumerable<MenuEntry> rows, string id) =>
        rows.SelectMany(r => r.Children.Prepend(r)).Single(r => r.Id == id);

    [Fact]
    public void A_group_plays_next_in_its_own_order_and_that_is_so_under_shuffle()
    {
        for (var run = 0; run < 24; run++)
        {
            var list = Queue("a", "b", "c", "d");
            list.SetCurrent(1);
            list.Shuffle = run % 2 == 0;
            var group = Songs("x", "y", "z").Append(list.Items[0]).ToList();
            list.PlayNext(group);
            Assert.Equal(7, list.Count);
            foreach (var expected in group)
            {
                Assert.True(list.MoveNext());
                Assert.Same(expected, list.Current);
            }
        }
    }

    [Fact]
    public void A_large_group_is_quick_to_play_next_under_shuffle()
    {
        var list = Queue("a", "b");
        list.SetCurrent(0);
        list.Shuffle = true;
        var group = Enumerable.Range(0, 20000).Select(i => new MediaItem($"/m/{i}.mp3")).ToList();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        list.PlayNext(group);
        Assert.True(clock.ElapsedMilliseconds < 2000, $"{clock.ElapsedMilliseconds} ms");
        Assert.Same(group[0], list.PeekNext());
    }

    [Fact]
    public void Shuffle_play_leaves_the_whole_group_ahead()
    {
        var (session, player, _) = Bare();
        var rows = GroupMenu.Build(session, session.CurrentView!, new GroupTarget(Songs("a", "b", "c", "d")));
        Find(rows, "group.shufflePlay").Run!();
        Assert.True(player.Shuffle);
        var heard = new HashSet<string> { player.CurrentPlaylist.Current!.Name };
        while (player.CurrentPlaylist.MoveNext())
            heard.Add(player.CurrentPlaylist.Current!.Name);
        Assert.Equal(4, heard.Count);
    }

    [Fact]
    public void A_playlist_can_be_renamed_copied_and_deleted_without_taking_another_ones_name()
    {
        var (session, _, host) = Bare();
        var store = new PlaylistStore(_folder);
        store.Save("Mix", ["/m/a.mp3"]);
        store.Save("Other", ["/m/b.mp3"]);
        session.Playlists = store;
        var changes = new List<string?>();
        IReadOnlyList<MenuEntry> Rows(string name) => GroupMenu.Build(session, session.CurrentView!,
            new GroupTarget(Songs("a")) { Playlist = name, PlaylistChanged = changes.Add });

        // A playlist is not offered as a place to add its own songs to.
        Assert.Equal(["New Playlist...", "Other"],
            Find(Rows("Mix"), "group.addToPlaylist").Children.Where(c => c.Id.Length > 0).Select(c => c.Text));

        Find(Rows("Mix"), "playlist.rename").Run!();
        var rename = Assert.IsType<Action<string>>(host.LastPrompt);
        rename("Other");
        Assert.Equal(["/m/b.mp3"], store.Read("Other"));
        Assert.Equal(["Mix", "Other"], store.Names);
        rename("Evening");
        Assert.Equal(["/m/a.mp3"], store.Read("Evening"));

        Find(Rows("Evening"), "playlist.export").Run!();
        Assert.Contains("exportPlaylist", host.Commands);
        Find(Rows("Evening"), "playlist.duplicate").Run!();
        Find(Rows("Evening"), "playlist.deleteConfirm").Run!();
        Assert.Equal(["Evening (2)", "Other"], store.Names);
        Assert.Equal(["Evening", "Evening (2)", null], changes);
    }

    [Fact]
    public void The_queue_menu_sorts_clears_after_a_second_step_and_leads_to_the_player_menu()
    {
        var (session, player, host) = Bare();
        foreach (var item in Songs("b", "a"))
            player.CurrentPlaylist.Add(item);
        var rows = QueueMenu.Build(session, session.CurrentView!);
        Find(rows, "queue.sort").Children[0].Run!();
        Assert.Equal(["a", "b"], player.CurrentPlaylist.Items.Select(i => i.Name));
        Assert.Equal(MenuEntryKind.Submenu, Find(rows, "queue.clear").Kind);
        Find(rows, "queue.addFiles").Run!();
        Find(rows, "queue.openFolder").Run!();
        Assert.Equal(["queueAddFiles", "openFolder"], host.Commands);
        Find(rows, "queue.playerMenu").Run!();
        Assert.Contains("appMenu", host.Commands);
        Find(rows, "queue.clearConfirm").Run!();
        Assert.Equal(0, player.CurrentPlaylist.Count);

        var empty = QueueMenu.Build(session, session.CurrentView!);
        Assert.False(Find(empty, "queue.sort").Enabled);
        Assert.False(Find(empty, "queue.clear").Enabled);
        Assert.True(Find(empty, "queue.playerMenu").Enabled);
    }

    [Fact]
    public void A_right_click_in_the_library_tree_or_below_the_queue_gets_the_matching_menu()
    {
        const string wms = """<THEME><VIEW width="700" height="400"><LIBRARY id="lib" width="700" height="250"/><PLAYLIST id="pl" top="260" width="300" height="120"/></VIEW></THEME>""";
        var package = WmzLoader.FromFiles(new() { ["t.wms"] = Encoding.UTF8.GetBytes(wms) }, "memory://tree");
        var (session, player, _, host) = TestSkins.Start(package);
        player.CurrentPlaylist.Add(new MediaItem("/m/a.mp3"));

        var library = (LibraryElement)session.CurrentView!.FindById("lib")!;
        var first = Enumerable.Range(0, 250).First(y => library.OnContextMenu(10, y));
        Assert.Equal("nowplaying", library.Nodes[0].Key);
        Assert.Contains(host.LastMenu!, r => r.Id == "queue.clear");
        Assert.Equal("music", library.SelectedNodeKey); // a right-click does not select
        // All Music holds nothing here: no group menu.
        Assert.False(library.OnContextMenu(10, first + library.RowH * 1.5));

        var playlist = (PlaylistElement)session.CurrentView!.FindById("pl")!;
        Assert.True(playlist.OnContextMenu(20, playlist.HeaderHeight + PlaylistElement.RowHeight * 3));
        Assert.Contains(host.LastMenu!, r => r.Id == "queue.playerMenu");
    }

    // ---- Finding things from a menu -----------------------------------------------------------------

    private async Task<(Pardeh.Skinning.Runtime.SkinSession Session, FakeHost Host, LibraryElement Library, MediaLibrary Media)> StartLibrary()
    {
        const string wms = """<THEME><VIEW width="700" height="400"><LIBRARY id="lib" width="700" height="400"/></VIEW></THEME>""";
        var package = WmzLoader.FromFiles(new() { ["t.wms"] = Encoding.UTF8.GetBytes(wms) }, "memory://goto");
        var (session, _, _, host) = TestSkins.Start(package);
        Directory.CreateDirectory(_folder);
        File.WriteAllBytes(Path.Combine(_folder, "one.mp3"), new byte[2048]);
        var media = new MediaLibrary(new FakeInfoReader(), Path.Combine(_folder, "library.json"));
        media.Folders.Clear();
        media.Folders.Add(_folder);
        await media.ScanAsync();
        session.Library = media;
        var library = (LibraryElement)session.CurrentView!.FindById("lib")!;
        library.Invalidate();
        return (session, host, library, media);
    }

    [Fact]
    public async Task Go_to_artist_and_album_open_the_library_down_to_their_songs()
    {
        var (session, host, library, media) = await StartLibrary();
        var song = media.Items.Single();
        var rows = SongMenu.Build(session, session.CurrentView!, new SongTarget(song.ToMediaItem(), SongPlace.Library, () => { }, () => { }));
        Assert.Contains(rows, r => r.Id == "song.goToArtist");
        rows.Single(r => r.Id == "song.goToAlbum").Run!();
        Assert.Contains("goToGroup", host.Commands);

        // The tree's own spelling is found whatever the case asked for.
        foreach (var (kind, asked, shown) in new[] { ("artist", "test artist", "Test Artist"), ("album", "Test Album", "Test Album") })
        {
            library.RevealGroup(kind, asked);
            Assert.Equal(kind + ":" + shown, library.SelectedNodeKey);
            Assert.Equal(song.Path, Assert.Single(library.Tracks).Path);
        }

        library.RevealGroup("artist", "Nobody");
        Assert.Equal("music", library.SelectedNodeKey);
    }

    [Fact]
    public async Task Empty_space_in_the_library_has_its_own_menu_with_the_sort_orders()
    {
        var (_, host, library, _) = await StartLibrary();
        library.Select("music");
        Assert.True(library.OnContextMenu(library.ListLeft + 150, library.Height / 2));
        var rows = host.LastMenu!;
        Assert.Equal("library.addFolder library.addFiles library.rescan | library.sort | library.playerMenu",
            string.Join(' ', rows.Select(r => r.Kind == MenuEntryKind.Separator ? "|" : r.Id)));
        Find(rows, "library.sort:0").Run!();
        Assert.Equal((0, false), (library.SortColumn, library.SortDescending));
        Assert.True(library.OnContextMenu(library.ListLeft + 150, library.Height / 2));
        Find(host.LastMenu!, "library.sort:0").Run!();
        Assert.Equal((0, true), (library.SortColumn, library.SortDescending));
    }

    [Fact]
    public void Properties_lists_what_is_known_and_leaves_out_the_rest()
    {
        var item = new MediaItem("/m/a.flac") { Name = "A", Duration = TimeSpan.FromSeconds(100) };
        var text = SongProperties.Describe(item, null, 2_500_000);
        Assert.Contains("Title: A", text);
        Assert.Contains("Format: FLAC", text);
        Assert.Contains("Average bit rate: 200 kbit/s", text);
        Assert.Contains("Location: /m/a.flac", text);
        Assert.DoesNotContain("Artist", text);
        Assert.DoesNotContain("Rating", text);
        Assert.DoesNotContain("Size", SongProperties.Describe(item, null, null));
    }

    // ---- Drawing and right-clicks -------------------------------------------------------------------

    [Fact]
    public void The_renderer_marks_ticks_greys_rows_and_keeps_underscores() => TestPlatform.OnUiThread(() =>
    {
        var items = MenuRenderer.Build(
        [
            MenuEntry.Check("c", "my_mix", true, () => { }),
            MenuEntry.Separator,
            MenuEntry.Submenu("s", "More", [MenuEntry.Item("i", "Off", () => { }) with { Enabled = false }]),
        ]);
        var check = Assert.IsType<MenuItem>(items[0]);
        Assert.Equal("my__mix", check.Header);
        Assert.Equal(MenuItemToggleType.CheckBox, check.ToggleType);
        Assert.True(check.IsChecked);
        Assert.NotNull(check.Icon);
        Assert.IsType<Separator>(items[1]);
        var inner = Assert.IsType<MenuItem>(((object[])Assert.IsType<MenuItem>(items[2]).ItemsSource!)[0]);
        Assert.False(inner.IsEnabled);
    });

    private static void Press(Control control, RawInputModifiers held, PointerUpdateKind kind)
    {
        using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
        control.RaiseEvent(new PointerPressedEventArgs(control, pointer, control, new Point(1, 1), 0,
            new PointerPointProperties(held, kind), KeyModifiers.None));
    }

    [Fact]
    public void A_right_click_on_an_ember_row_does_not_open_or_play_it() => TestPlatform.OnUiThread(() =>
    {
        var clicks = 0;
        var menus = 0;
        var withMenu = EmberStyle.Row("x", "Song", () => clicks++, menu: () => menus++);
        Press(withMenu, RawInputModifiers.RightMouseButton, PointerUpdateKind.RightButtonPressed);
        Assert.Equal((0, 1), (clicks, menus));
        foreach (var row in new[] { EmberStyle.Row("x", "Song", () => clicks++), EmberStyle.ActionRow("x", "Add", () => clicks++) })
        {
            Press(row, RawInputModifiers.RightMouseButton, PointerUpdateKind.RightButtonPressed);
            Assert.Equal(0, clicks);
        }

        Press(EmberStyle.Row("x", "Song", () => clicks++), RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
        Assert.Equal(1, clicks);
    });
}
