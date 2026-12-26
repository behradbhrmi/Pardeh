// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: AppMenuTests.cs
// 
// ====================================================

using System.Text;
using Pardeh.Core.Input;
using Pardeh.Core.Library;
using Pardeh.Core.Playback;
using Pardeh.Skinning.Runtime;
using Pardeh.Skinning.Runtime.Menus;
using Pardeh.Skinning.Wmp;
using Pardeh.UI.Menus;

namespace Pardeh.Skinning.Tests;

public sealed class AppMenuTests : IAsyncLifetime
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "pardeh-appmenu-" + Guid.NewGuid().ToString("N"));
    private FakeApp _app = null!;

    public async ValueTask InitializeAsync() => _app = await FakeApp.Loaded(_folder);

    public ValueTask DisposeAsync()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
        return ValueTask.CompletedTask;
    }

    // ---- Everything the old menus had ---------------------------------------------------------------
    // Each line is "label in the old menu => id now". The old menus: the right-click menu, the "..." button, the menu
    // bar, the Now Playing options, and the song rows of the library and queue lists.

    private static readonly string[] OldRightClickAndDots =
    [
        "Open File... => open.file", "Open URL... => open.address", "Open Recent Address => open.recent:0", "Clear This List => open.forgetRecent",
        "Add Folder to Library... => library.addFolder",
        "Play / Pause => transport.playPause", "Stop => transport.stop", "Previous => transport.previous", "Next => transport.next",
        "Shuffle => playback.shuffle", "Repeat => playback.repeat", "Mute => audio.mute", "Volume Up => audio.volumeUp", "Volume Down => audio.volumeDown",
        "Skins: full mode => view.fullModeSkin:0", "Skins: skin file => view.skin:0", "Add Skin... => view.addSkin", "Open Skins Folder => view.skinsFolder",
        "Settings (the skin chooser) => view.skinChooser",
        "Full Screen => view.fullScreen", "Title Bar and Menu Bar => view.windowStyle:0", "Window Style => view.windowStyle:1",
        "Sleep Timer, A-B Repeat, Markers... => playback.phoneTools",
        "Fix Info for This Song... => song.fixInfo", "Find Copies and Similar... => song.findCopies",
        "Clean Up Library... => library.cleanUp", "Check Library Online... => library.checkOnline",
        "Search Online... => library.searchOnline", "Looked-Up Songs... => library.lookedUp", "Downloads... => library.downloads",
        "Find Duplicates... => library.duplicates", "Removed Files... => library.removedFiles", "Undo => library.undo",
        "Options... => app.options", "Exit => app.exit",
        // Playback Tools
        "Faster => speed.faster", "Normal => speed.normal", "Slower => speed.slower", "Speed 1.5 => speed.rate:1.5×", "Jump to Time... => playback.jump",
        "Sleep 15 minutes => sleep.minutes:15", "Sleep end of track => sleep.endOfTrack", "Sleep off => sleep.off", "A-B Repeat => playback.abRepeat",
        "Levelling off => levelling.mode:Off", "Levelling track => levelling.mode:Track", "Levelling album => levelling.mode:Album",
        "Gapless Playback => playback.gapless", "Crossfading => effects.crossfade", "Auto Volume Leveling => levelling.auto",
        "Bass and Width => effects.wow", "Quiet Mode off => effects.quiet:0", "Quiet Mode medium => effects.quiet:1", "Quiet Mode little => effects.quiet:2",
        "Add Marker Here => marker.add", "Add Named Marker... => marker.addNamed", "Marker: jump => marker.jump:0", "Marker: repeat => marker.repeat:0",
        "Marker: set A => marker.setA:0", "Marker: set B => marker.setB:0", "Marker: rename => marker.rename:0", "Marker: delete => marker.delete:0",
        "Resume Videos Where Left => playback.resumeVideos",
        // Audio tracks, picture, subtitles
        "Audio track => audioTrack.choose:1", "Load Audio File... => audioTrack.load", "Next Audio Track => audioTrack.next",
        "Aspect ratio => video.aspect:16:9", "Next Aspect Ratio => video.nextAspect",
        "Subtitles: Show => subtitle.show", "Subtitle file => subtitle.choose:0", "Show Earlier by 0.1 s => subtitle.earlier",
        "Show Later by 0.1 s => subtitle.later", "Show Earlier by 1 s => subtitle.earlierSecond", "Show Later by 1 s => subtitle.laterSecond",
        "No Delay => subtitle.noDelay", "Load Subtitle File... => subtitle.load",
        // Lyrics
        "Show Lyrics => lyrics.show", "Show in Own Window => lyrics.window", "Paste or Edit Lyrics... => lyrics.paste",
        "Import Lyrics or Chords File... => lyrics.import", "Add or Edit My Chords... => lyrics.chords", "Search Online... => lyrics.search",
        "Refresh => lyrics.refresh",
    ];

    /// <summary>What only the "..." button reached, through its Play, View, Tools and Help submenus, and the menu bar.</summary>
    private static readonly string[] OldMenuBar =
    [
        "Search Library Again => library.rescan", "Media Library => library.open", "Import from Windows XP... => file.importXp",
        "Full Mode => view.fullMode", "Skin Mode => view.skinMode", "Full Mode Look => view.look:0", "Skin Size: larger => size.larger",
        "Skin Size: smaller => size.smaller", "Skin Size: actual => size.actual", "Skin Size 150% => size.zoom:150", "Now Playing => view.nowPlaying",
        "Show Enhancements => enhancement.show", "Color Chooser => enhancement.pane:AppColorView",
        "Crossfading pane => enhancement.pane:CrossFadeView", "Graphic Equalizer => enhancement.pane:EQView",
        "Quiet Mode pane => enhancement.pane:AdvancedAudioView", "SRS WOW pane => enhancement.pane:SRSView",
        "Video Settings pane => enhancement.pane:VideoSettingsView",
        "Equalizer On => audio.equalizerOn", "Equalizer Presets => audio.preset:1", "Always on Top => view.alwaysOnTop",
        "Keyboard Shortcuts... => help.keyboard", "About Pardeh => help.about",
    ];

    private static readonly string[] OldNowPlayingOptions =
    [
        "Show Enhancements => nowPlaying.showSettings", "Show Title => nowPlaying.showTitles", "Show Media Information => nowPlaying.showMetadata",
        "Show Playlist => nowPlaying.showPlaylist", "Maximize the Video and Visualization Pane => nowPlaying.quickHide",
        "Enhancements => enhancement.pane:EQView", "Playback Tools => playback.gapless", "Audio and Language Tracks => audioTrack.load",
        "Aspect Ratio => video.aspect:4:3", "Captions and Subtitles => subtitle.load", "Full Screen => view.fullScreen",
    ];

    /// <summary>The old song rows of the library and queue lists.</summary>
    private static readonly string[] OldSongRows =
    [
        "Play => song.play", "Add to Now Playing => song.addToQueue", "Rate => song.rate:5", "Unrated => song.rate:0", "Edit Info... => song.editInfo",
        "Remove => song.remove", "Open File Location => song.showInFolder", "Favourites => song.favourite", "Move up => song.moveUp",
        "Move down => song.moveDown", "Fix Info... => song.fixInfo", "Find Copies and Similar... => song.findCopies",
    ];

    private static IEnumerable<MenuEntry> All(IEnumerable<MenuEntry> rows) =>
        rows.SelectMany(r => All(r.Children).Prepend(r));

    /// <summary>The rows that can be chosen: enabled, under submenus that are enabled.</summary>
    private static IEnumerable<MenuEntry> Choosable(IEnumerable<MenuEntry> rows) => rows
        .Where(r => r.Enabled && r.Kind != MenuEntryKind.Separator)
        .SelectMany(r => r.Kind == MenuEntryKind.Submenu ? Choosable(r.Children) : [r]);

    private static void AssertReachable(IEnumerable<string> inventory, IEnumerable<MenuEntry> menus)
    {
        var ids = Choosable(menus).Select(r => r.Id).ToHashSet();
        var missing = inventory.Where(line => !ids.Contains(line[(line.IndexOf("=> ", StringComparison.Ordinal) + 3)..])).ToList();
        Assert.True(missing.Count == 0, "Not reachable: " + string.Join(" | ", missing));
    }

    /// <summary>The rows of a desktop look and of a phone look together: each has rows the other lacks.</summary>
    private List<MenuEntry> InBothLooks(Func<IEnumerable<MenuEntry>> build)
    {
        var rows = build().ToList();
        _app.PhoneLook = true;
        rows.AddRange(build());
        _app.PhoneLook = false;
        return rows;
    }

    [Fact]
    public void Every_row_of_the_old_right_click_menu_is_in_the_new_one() => AssertReachable(OldRightClickAndDots, InBothLooks(() => AppMenus.App(_app)));

    [Fact]
    public void Every_row_of_the_old_menu_bar_is_on_the_new_one()
    {
        var bar = InBothLooks(() => AppMenus.BarNames.SelectMany(name => AppMenus.Bar(_app, name)));
        AssertReachable(OldRightClickAndDots.Concat(OldMenuBar), bar);
    }

    [Fact]
    public void The_dots_button_menu_still_reaches_what_its_own_submenus_held()
    {
        // The old "..." menu is the right-click menu now. Rows that were on its Tools, View and Help submenus:
        var dots = InBothLooks(() => AppMenus.App(_app));
        AssertReachable(OldMenuBar.Where(line => !line.Contains("importXp", StringComparison.Ordinal)), dots);
    }

    [Fact]
    public void Every_now_playing_option_is_still_there() => AssertReachable(OldNowPlayingOptions, AppMenus.NowPlayingOptions(_app));

    [Fact]
    public void Every_old_song_row_is_in_the_song_menu()
    {
        _app.Player.CurrentPlaylist.Add(new MediaItem(_app.Song));
        var queued = _app.SongRows(SongPlace.Queue);
        var library = _app.SongRows(SongPlace.Library);
        // A queued song needs no "add to queue" and a library song cannot move: between them they have every old row.
        AssertReachable(OldSongRows, queued.Concat(library));
    }

    // ---- The rules ----------------------------------------------------------------------------------

    private static VisualizationTarget Visualizations => new([new MenuChoice("Bars", true, () => { })], () => { }, () => { },
        [new MenuChoice("Never", true, () => { })]);

    private static IEnumerable<IReadOnlyList<MenuEntry>> Zones(FakeApp app) =>
    [
        AppMenus.VideoZone(app), AppMenus.VisualizationZone(app, Visualizations), AppMenus.SeekZone(app, 30), AppMenus.VolumeZone(app),
        AppMenus.NowPlayingZone(app), AppMenus.TitleBarZone(app, maximized: false),
    ];

    private static IEnumerable<IReadOnlyList<MenuEntry>> Menus(FakeApp app) => AppMenus.BarNames.Select(name => AppMenus.Bar(app, name))
        .Append(AppMenus.App(app)).Append(AppMenus.NowPlayingOptions(app)).Concat(Zones(app));

    [Fact]
    public void Each_zone_has_its_designed_rows_and_leads_to_the_player_menu()
    {
        Assert.Equal("transport.playPause view.fullScreen | menu.aspect video.crop video.adjustments video.savePicture | menu.audioTrack menu.subtitles | menu.speed",
            ZoneIds(AppMenus.VideoZone(_app)));
        Assert.Equal("view.fullScreen | menu.vizStyle viz.next viz.previous menu.vizAuto", ZoneIds(AppMenus.VisualizationZone(_app, Visualizations)));
        Assert.Equal("seek.jumpHere seek.markerHere seek.setA seek.setB | playback.jump menu.markers seek.clearSection",
            ZoneIds(AppMenus.SeekZone(_app, 30)));
        Assert.Equal("audio.mute | menu.levelling levelling.auto audio.equalizer", ZoneIds(AppMenus.VolumeZone(_app)));
        Assert.Equal("window.minimize window.maximize | view.alwaysOnTop menu.windowStyle menu.size | window.close",
            ZoneIds(AppMenus.TitleBarZone(_app, maximized: false)));
        // A visualization that never changes by itself has no row for it.
        Assert.DoesNotContain(AppMenus.VisualizationZone(_app, Visualizations with { Automatic = [] }), r => r.Id == "menu.vizAuto");
        var song = AppMenus.NowPlayingZone(_app);
        Assert.Contains(song, r => r.Id == "song.properties");
        Assert.DoesNotContain(song, r => r.Id is "song.play" or "song.remove");

        foreach (var zone in Zones(_app))
        {
            zone[^1].Run!();
            Assert.Equal(AppAction.PlayerMenu, _app.Actions[^1]);
        }
    }

    /// <summary>The rows above the last two, which are a separator and the player menu.</summary>
    private static string ZoneIds(IReadOnlyList<MenuEntry> rows)
    {
        Assert.Equal("zone.playerMenu", rows[^1].Id);
        Assert.Equal(MenuEntryKind.Separator, rows[^2].Kind);
        return Ids(rows.Take(rows.Count - 2));
    }

    [Fact]
    public void The_seek_menu_acts_on_the_time_pointed_at()
    {
        var player = _app.Player;
        MenuEntry At(double seconds, string id) => AppMenus.SeekZone(_app, seconds).Single(r => r.Id == id);

        Assert.Equal("Jump to 00:42", At(42, "seek.jumpHere").Text);
        At(42, "seek.jumpHere").Run!();
        Assert.Equal(42, player.CurrentPosition);

        Assert.False(At(80, "seek.setB").Enabled); // no A yet
        At(60, "seek.setA").Run!();
        Assert.False(At(60.2, "seek.setB").Enabled); // too close to A
        At(80, "seek.setB").Run!();
        Assert.Equal((60.0, 80.0), (player.LoopStart, player.LoopEnd));

        At(120, "seek.jumpHere").Run!(); // out of the section: the repeat ends
        Assert.Null(player.LoopStart);

        var before = player.CurrentMarkers.Count;
        At(100, "seek.markerHere").Run!();
        Assert.Equal(before + 1, player.CurrentMarkers.Count);
        Assert.Contains(player.CurrentMarkers, m => m.Seconds == 100);
    }

    private static void AssertTidy(IReadOnlyList<MenuEntry> rows)
    {
        Assert.Equal(MenuEntries.Tidy(rows).Count, rows.Count);
        foreach (var row in rows.Where(r => r.Kind == MenuEntryKind.Submenu))
            AssertTidy(row.Children);
    }

    private static int Depth(MenuEntry row) => row.Kind == MenuEntryKind.Submenu ? 1 + row.Children.Max(Depth) : 0;

    [Fact]
    public void No_menu_has_loose_separators_repeated_ids_or_unknown_keys()
    {
        foreach (var phone in new[] { false, true })
        {
            foreach (var fullScreen in new[] { false, true })
            {
                _app.Phone = phone;
                _app.FullScreen = fullScreen;
                foreach (var menu in Menus(_app))
                {
                    AssertTidy(menu);
                    var rows = All(menu).Where(r => r.Kind != MenuEntryKind.Separator).ToList();
                    Assert.Empty(rows.GroupBy(r => r.Id).Where(g => g.Count() > 1).Select(g => g.Key));
                    Assert.All(rows, r => Assert.NotEqual(string.Empty, r.Id));
                    Assert.All(rows.Where(r => r.Shortcut is not null), r => Assert.NotNull(KeyCommandCatalog.Find(r.Shortcut!)));
                }
            }
        }
    }

    [Fact]
    public void The_app_menu_is_short_and_at_most_two_levels_deep()
    {
        foreach (var fullScreen in new[] { false, true })
        {
            _app.FullScreen = fullScreen;
            var menu = AppMenus.App(_app);
            Assert.InRange(menu.Count(r => r.Kind != MenuEntryKind.Separator), 1, 16);
            // One marker's actions are the one place that goes a level further: each marker needs a menu of its own.
            foreach (var row in menu)
                Assert.InRange(Depth(row), 0, row.Id == "menu.playback" ? 3 : 2);
            var deep = All(menu).Where(r => r.Kind == MenuEntryKind.Submenu && r.Id.StartsWith("menu.marker.", StringComparison.Ordinal));
            Assert.All(deep, marker => Assert.Equal(1, Depth(marker)));
        }
    }

    private static string Ids(IEnumerable<MenuEntry> rows) =>
        string.Join(' ', rows.Select(r => r.Kind == MenuEntryKind.Separator ? "|" : r.Id));

    [Fact]
    public void The_app_menu_has_the_designed_rows_in_order()
    {
        Assert.Equal("transport.playPause transport.previous transport.next transport.stop | menu.open | " +
            "menu.playback menu.audio menu.video menu.lyrics | menu.song menu.library | " +
            "view.fullScreen menu.view app.options menu.help app.exit", Ids(AppMenus.App(_app)));
    }

    [Fact]
    public void In_full_screen_the_way_out_is_first_and_the_window_rows_are_gone()
    {
        _app.FullScreen = true;
        var menu = AppMenus.App(_app);
        Assert.Equal("view.fullScreen", menu[0].Id);
        Assert.Equal("Exit Full Screen", menu[0].Text);
        var ids = All(menu).Select(r => r.Id).ToList();
        Assert.Single(ids, "view.fullScreen");
        Assert.DoesNotContain("menu.looks", ids);
        Assert.DoesNotContain("menu.skins", ids);
        Assert.DoesNotContain("menu.windowStyle", ids);
        Assert.DoesNotContain("menu.size", ids);
        Assert.DoesNotContain("view.skinMode", ids);
    }

    [Fact]
    public void A_phone_gets_no_desktop_rows_at_any_level()
    {
        _app.Phone = true;
        foreach (var menu in Menus(_app))
            Assert.All(All(menu), r => Assert.False(r.DesktopOnly, r.Id));
        var ids = All(AppMenus.App(_app)).Select(r => r.Id).ToHashSet();
        foreach (var gone in new[] { "app.exit", "menu.windowStyle", "menu.size", "view.alwaysOnTop", "view.widget", "menu.recent", "menu.lyrics", "help.keyboard", "song.showInFolder" })
            Assert.DoesNotContain(gone, ids);
        Assert.Contains("open.address", ids);
        Assert.Contains("view.fullScreen", ids);
    }

    [Fact]
    public void With_nothing_open_the_rows_that_cannot_apply_are_gone_and_the_rest_are_greyed()
    {
        var app = FakeApp.Empty();
        var menu = AppMenus.App(app);
        var ids = All(menu).Select(r => r.Id).ToList();
        Assert.DoesNotContain("menu.video", ids);
        Assert.DoesNotContain("menu.song", ids);
        MenuEntry Row(string id) => All(menu).Single(r => r.Id == id);
        foreach (var greyed in new[] { "transport.previous", "transport.next", "transport.stop", "playback.jump", "menu.recent", "menu.enhancements", "library.savePlaylist", "lyrics.paste" })
            Assert.False(Row(greyed).Enabled, greyed);
        // On the bar the video rows keep their place.
        Assert.False(AppMenus.Bar(app, "view").Single(r => r.Id == "menu.video").Enabled);
    }

    [Fact]
    public void Next_is_greyed_at_the_end_of_the_queue_unless_it_repeats()
    {
        var player = _app.Player;
        player.PlayItem(player.CurrentPlaylist.Count - 1);
        MenuEntry Next() => AppMenus.App(_app).Single(r => r.Id == "transport.next");
        Assert.False(Next().Enabled);
        player.Loop = true;
        Assert.True(Next().Enabled);
    }

    [Fact]
    public void Headers_show_the_choice_and_the_count_and_labels_do_not_change_with_the_state()
    {
        _app.Player.Rate = 1.5;
        _app.CleanupWaiting = 12;
        var rows = All(AppMenus.App(_app)).ToDictionary(r => r.Id == string.Empty ? Guid.NewGuid().ToString() : r.Id);
        Assert.Equal("Speed (1.5×)", rows["menu.speed"].Text);
        Assert.Equal("Library (12)", rows["menu.library"].Text);
        Assert.Equal("\"first\"", rows["menu.song"].Text);
        Assert.False(rows["playback.shuffle"].Checked);
        _app.Player.Shuffle = true;
        var after = All(AppMenus.App(_app)).Single(r => r.Id == "playback.shuffle");
        Assert.True(after.Checked);
        Assert.Equal(rows["playback.shuffle"].Text, after.Text);
    }

    [Fact]
    public void Rows_do_what_they_say_through_the_same_paths_as_the_keys()
    {
        var menu = All(AppMenus.App(_app)).ToList();
        void Choose(string id) => menu.Single(r => r.Id == id).Run!();
        foreach (var id in new[] { "open.folder", "playback.jump", "view.fullScreen", "app.options", "app.exit", "view.alwaysOnTop", "library.savePlaylist" })
            Choose(id);
        Assert.Equal([KeyCmd.OpenFolder, KeyCmd.JumpToTime, KeyCmd.FullScreen, KeyCmd.Preferences, KeyCmd.Quit, KeyCmd.AlwaysOnTop, KeyCmd.SavePlaylist], _app.Commands);
        Choose("library.addFolder");
        Choose("view.skinChooser");
        Choose("video.adjustments");
        Assert.Equal([AppAction.AddFolder, AppAction.SkinChooser, AppAction.VideoAdjustments], _app.Actions);
        Choose("video.crop");
        Assert.Equal("crop", _app.Player.Video.Aspect);
        Choose("audio.mute");
        Assert.True(_app.Player.Mute);
        Choose("lyrics.paste");
        Assert.Equal("paste", _app.LastLyricsAction);
        Choose("library.cleanUp");
        Assert.Equal("library.cleanUp", _app.LastJob);
    }

    // ---- The fake app -------------------------------------------------------------------------------

    /// <summary>The player view as the menus see it, with everything on: a video with tracks, markers and subtitles.</summary>
    private sealed class FakeApp : IAppMenuHost
    {
        private SkinSession _session = null!;

        public MediaPlayer Player { get; private set; } = null!;
        public string Song { get; private set; } = string.Empty;
        public bool Phone { get; set; }
        public bool FullScreen { get; set; }
        public bool FullMode => true;
        public bool PhoneLook { get; set; }
        public bool AlwaysOnTop => false;
        public bool HasDesktopWidget { get; private set; }
        public double Zoom => 1;
        public void SetZoom(double zoom) { }

        public List<string> Commands { get; } = [];
        public List<AppAction> Actions { get; } = [];
        public string? LastLyricsAction { get; private set; }
        public string? LastJob { get; private set; }
        public void Command(string keyCommand) => Commands.Add(keyCommand);
        public void Do(AppAction action) => Actions.Add(action);

        public IReadOnlyList<MenuChoice> RecentAddresses { get; private set; } = [];
        public bool CanImportFromWindowsXp => true;
        public void SetReplayGain(ReplayGainMode mode) => Player.ReplayGain = mode;
        public void SetGapless(bool on) => Player.Gapless = on;
        public void SetResumeVideos(bool on) => Player.ResumeVideos = on;
        public void SetAspect(string key) => Player.Video.Aspect = key;
        public bool CanAdjustVideo => Player.HasVideo;
        public IReadOnlyList<MenuChoice> Subtitles { get; private set; } = [];
        public void RenameMarker(int index) { }
        public bool LyricsOnStage => false;
        public bool LyricsWindowOpen => false;
        public void Lyrics(string action) => LastLyricsAction = action;

        private static IReadOnlyList<MenuChoice> One(string name) => [new MenuChoice(name, false, () => { })];

        private IReadOnlyList<MenuChoice> _skins = [];
        public IReadOnlyList<MenuChoice> Looks => One("Automatic");
        public IReadOnlyList<MenuChoice> FullModeSkins => One("Luna (full mode)");
        public IReadOnlyList<MenuChoice> Skins => _skins;
        public IReadOnlyList<MenuChoice> WindowStyles => [new("Title Bar and Menu Bar", false, () => { }), new("Compact (No Bars)", true, () => { })];
        public bool EnhancementsAvailable { get; private set; }
        public bool EnhancementsShown => false;
        public void ShowEnhancement(string view) { }
        public bool NowPlayingOption(string name) => false;
        public void ToggleNowPlayingOption(string name) { }

        public IReadOnlyList<MenuEntry> SongRows(SongPlace place) => SongMenu.Build(_session, _session.CurrentView!,
            new SongTarget(new MediaItem(Song), place, () => { }, () => { }) { MoveUp = () => { }, MoveDown = () => { } });

        public IReadOnlyList<MenuEntry> PlayingSong() => Player.CurrentMedia is { } media
            ? SongMenu.Build(_session, _session.CurrentView!, new SongTarget(media, SongPlace.NowPlaying, () => { }, () => { }))
            : [];

        private IReadOnlyList<LibraryJob> Jobs(params string[] ids) => _skins.Count == 0 ? []
            : ids.Select(id => new LibraryJob(id, id, () => LastJob = id)).ToList();

        public IReadOnlyList<LibraryJob> OnlineJobs => Jobs("library.searchOnline", "library.downloads", "library.lookedUp");
        public IReadOnlyList<LibraryJob> CleanupJobs => Jobs("library.cleanUp", "library.checkOnline", "library.duplicates", "library.removedFiles");
        public int CleanupWaiting { get; set; }
        public LibraryJob? Undo => _skins.Count == 0 ? null : new LibraryJob("library.undo", "Undo \"Rename\"", () => { });

        private static (SkinSession Session, MediaPlayer Player, FakeEngine Engine) Start()
        {
            var package = WmzLoader.FromFiles(new() { ["t.wms"] = Encoding.UTF8.GetBytes("""<THEME><VIEW width="100" height="100"/></THEME>""") }, "memory://app");
            var (session, player, engine, _) = TestSkins.Start(package);
            return (session, player, engine);
        }

        public static FakeApp Empty()
        {
            var (session, player, _) = Start();
            return new FakeApp { _session = session, Player = player };
        }

        public static async Task<FakeApp> Loaded(string folder)
        {
            Directory.CreateDirectory(folder);
            var song = Path.Combine(folder, "first.mp3");
            File.WriteAllBytes(song, [0]);
            var subtitles = Path.Combine(folder, "first.srt");
            File.WriteAllText(subtitles, "1\n00:00:01,000 --> 00:00:02,000\nHello\n");

            var (session, player, engine) = Start();
            engine.VideoSize = (640, 360);
            engine.Tracks.AddRange([new AudioTrack("embedded", 0, "English"), new AudioTrack("embedded", 1, "Deutsch")]);
            player.Favorites = new FavoritesStore();
            player.Bookmarks = new BookmarkStore(Path.Combine(folder, "bookmarks.json"));
            var library = new MediaLibrary(new FakeInfoReader(), Path.Combine(folder, "library.json"));
            library.Folders.Clear();
            library.Folders.Add(folder);
            await library.ScanAsync();
            session.Library = library;
            session.Playlists = new PlaylistStore(Path.Combine(folder, "Playlists"));
            session.CanFixInfo = _ => true;
            session.CanFindCopies = _ => true;

            // Two songs with the first one playing: Previous and Next both apply.
            player.CurrentPlaylist.Add(new MediaItem(song) { Name = "first" });
            player.CurrentPlaylist.Add(new MediaItem(Path.Combine(folder, "second.mp3")));
            player.PlayItem(0);
            player.AddMarker();
            Assert.True(player.LoadSubtitles(subtitles));

            return new FakeApp
            {
                _session = session,
                Player = player,
                Song = song,
                HasDesktopWidget = true,
                EnhancementsAvailable = true,
                RecentAddresses = One("http://radio.example/stream"),
                Subtitles = One("first.srt"),
                _skins = One("Test skin"),
            };
        }
    }
}
