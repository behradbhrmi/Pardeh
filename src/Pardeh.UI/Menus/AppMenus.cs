// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: AppMenus.cs
// 
// ====================================================

using System.Globalization;
using Pardeh.Core.Input;
using Pardeh.Core.Playback;
using Pardeh.Skinning.Runtime.Menus;

namespace Pardeh.UI.Menus;

/// <summary>
///     The app menu (right-click on the background, and the "..." button) and the menu bar, built from the same pieces, so
///     labels, order, ticks and keys match.
/// </summary>
internal static partial class AppMenus
{

    public const double VolumeStep = 5;

    // ---- The playing song and the library -----------------------------------------------------------

    private const int TitleLimit = 40;

    // ---- The menu bar -------------------------------------------------------------------------------

    public static readonly string[] BarNames = ["File", "View", "Play", "Tools", "Help"];

    // ---- Lyrics -------------------------------------------------------------------------------------

    private static readonly (string Id, string Text, string Action)[] LyricsActions =
    [
        ("lyrics.paste", "Paste or Edit Lyrics...", "paste"),
        ("lyrics.import", "Import Lyrics or Chords File...", "import"),
        ("lyrics.chords", "Add or Edit My Chords...", "chords"), ("lyrics.search", "Search Online...", "search"),
        ("lyrics.refresh", "Refresh", "refresh")
    ];

    private static MenuEntry Sep => MenuEntry.Separator;

    private static MenuEntry Item(string id, string text, Action run, string? key = null, bool enabled = true)
    {
        return MenuEntry.Item(id, text, run) with { Shortcut = key, Enabled = enabled };
    }

    private static MenuEntry Key(IAppMenuHost host, string id, string text, string command, bool enabled = true)
    {
        return Item(id, text, () => host.Command(command), command, enabled);
    }

    private static MenuEntry Act(IAppMenuHost host, string id, string text, AppAction action, bool enabled = true)
    {
        return Item(id, text, () => host.Do(action), enabled: enabled);
    }

    private static MenuEntry Check(string id, string text, bool on, Action run, string? key = null, bool enabled = true)
    {
        return MenuEntry.Check(id, text, on, run) with { Shortcut = key, Enabled = enabled };
    }

    private static MenuEntry Sub(string id, string text, IEnumerable<MenuEntry> children)
    {
        return MenuEntry.Submenu(id, text, children);
    }

    private static IReadOnlyList<MenuEntry> Done(IAppMenuHost host, IEnumerable<MenuEntry> rows)
    {
        return host.Phone ? MenuEntries.ForPhone(rows) : MenuEntries.Tidy(rows);
    }

    // ---- The app menu -------------------------------------------------------------------------------

    /// <summary>At most 16 rows. In full screen the way out is first, and the rows that change the window are left out.</summary>
    public static IReadOnlyList<MenuEntry> App(IAppMenuHost host)
    {
        var rows = new List<MenuEntry>();
        if (host.FullScreen)
            rows.AddRange([FullScreen(host), Sep]);

        rows.AddRange(Transport(host));
        rows.AddRange(
        [
            Sep,
            Sub("menu.open", "Open", OpenRows(host)),
            Sep,
            Sub("menu.playback", "Playback", PlaybackRows(host)),
            Sub("menu.audio", "Audio", AudioRows(host))
        ]);
        if (host.Player.HasVideo)
            rows.Add(Video(host));
        rows.Add(Lyrics(host) with { DesktopOnly = true });
        rows.Add(Sep);
        if (Song(host) is { } song)
            rows.Add(song);
        rows.Add(Library(host));
        rows.Add(Sep);
        if (!host.FullScreen)
            rows.Add(FullScreen(host));
        rows.AddRange(
        [
            Sub("menu.view", "View", ViewRows(host)),
            Key(host, "app.options", "Options...", KeyCmd.Preferences),
            Sub("menu.help", "Help", HelpRows(host)),
            Key(host, "app.exit", "Exit", KeyCmd.Quit) with { DesktopOnly = true }
        ]);

        return Done(host, rows);
    }

    /// <summary>One menu of the menu bar, by name ("file", "view", "play", "tools"; anything else is Help).</summary>
    public static IReadOnlyList<MenuEntry> Bar(IAppMenuHost host, string name)
    {
        return Done(host, name.ToLowerInvariant() switch
        {
            "file" => FileRows(host),
            "view" =>
            [
                .. ViewRows(host), Sep,
                // On the bar the rows stay where they are, greyed without a video.
                Video(host) with { Enabled = host.Player.HasVideo },
                Lyrics(host) with { DesktopOnly = true },
                FullScreen(host)
            ],
            "play" =>
                [.. Transport(host), Sep, .. PlaybackRows(host), Sep, Sub("menu.audio", "Audio", AudioRows(host))],
            "tools" => ToolsRows(host),
            _ => HelpRows(host)
        });
    }

    private static List<MenuEntry> FileRows(IAppMenuHost host)
    {
        var rows = new List<MenuEntry>(OpenRows(host)) { Sep, Library(host) };
        if (host.CanImportFromWindowsXp)
            rows.Add(Act(host, "file.importXp", "Import from Windows XP...", AppAction.ImportFromWindowsXp));
        rows.AddRange([Sep, Key(host, "app.exit", "Exit", KeyCmd.Quit) with { DesktopOnly = true }]);

        return rows;
    }

    private static List<MenuEntry> ToolsRows(IAppMenuHost host)
    {
        var rows = new List<MenuEntry>(EqualizerRows(host)) { Sep };
        if (Song(host) is { } song)
            rows.Add(song);
        rows.AddRange(
        [
            Library(host),
            Sep,
            Key(host, "app.options", "Options...", KeyCmd.Preferences),
            KeyboardShortcuts(host)
        ]);

        return rows;
    }

    // ---- The pieces ---------------------------------------------------------------------------------

    private static MenuEntry FullScreen(IAppMenuHost host)
    {
        return Key(host, "view.fullScreen", host.FullScreen ? "Exit Full Screen" : "Full Screen", KeyCmd.FullScreen);
    }

    private static List<MenuEntry> Transport(IAppMenuHost host)
    {
        var player = host.Player;
        var playing = player.PlayState == PlayState.Playing;
        var any = player.CurrentPlaylist.Count > 0;

        return
        [
            Item("transport.playPause", playing ? "Pause" : "Play", () =>
            {
                if (playing)
                    player.Pause();
                else
                    player.Play();
            }, KeyCmd.PlayPause),
            Item("transport.previous", "Previous", player.Previous, KeyCmd.Previous, any),
            Item("transport.next", "Next", player.Next, KeyCmd.Next, player.CurrentPlaylist.PeekNext() is not null),
            Item("transport.stop", "Stop", player.Stop, KeyCmd.Stop, player.CurrentMedia is not null)
        ];
    }

    private static List<MenuEntry> OpenRows(IAppMenuHost host)
    {
        var recent = host.RecentAddresses;
        var recentRows = Choices("open.recent", recent, false).ToList();
        if (recent.Count > 0)
            recentRows.AddRange([Sep, Act(host, "open.forgetRecent", "Clear This List", AppAction.ForgetAddresses)]);

        return
        [
            Key(host, "open.file", "File...", KeyCmd.OpenFile),
            Key(host, "open.files", "Files...", KeyCmd.OpenFiles) with { DesktopOnly = true },
            Key(host, "open.folder", "Folder...", KeyCmd.OpenFolder) with { DesktopOnly = true },
            Key(host, "open.address", "Address...", KeyCmd.OpenUrl),
            Key(host, "open.clipboard", "From Clipboard", KeyCmd.PasteLocation) with { DesktopOnly = true },
            Sep,
            // An empty list stays, greyed: an empty submenu would be dropped.
            (recentRows.Count > 0
                    ? Sub("menu.recent", "Recent", recentRows)
                    : Item("menu.recent", "Recent", () => { }, enabled: false))
                with
                {
                    DesktopOnly = true
                }
        ];
    }

    private static List<MenuEntry> PlaybackRows(IAppMenuHost host)
    {
        var player = host.Player;
        var loaded = player.CurrentMedia is not null;
        var rows = new List<MenuEntry>
        {
            Check("playback.shuffle", "Shuffle", player.Shuffle, () => player.Shuffle = !player.Shuffle,
                KeyCmd.Shuffle),
            Check("playback.repeat", "Repeat", player.Loop, () => player.Loop = !player.Loop, KeyCmd.Repeat),
            Sep,
            Speed(host),
            Key(host, "playback.jump", "Jump to Time...", KeyCmd.JumpToTime, loaded),
            Sep,
            // Three steps on one key, so the label says what the next press does.
            Check("playback.abRepeat",
                player.SectionLoopActive ? "A-B Repeat: Clear" :
                player.LoopStart is not null ? "A-B Repeat: Set B Here" : "A-B Repeat: Set A Here",
                player.SectionLoopActive, player.CycleSectionLoop, KeyCmd.AbRepeat, loaded),
            Sub("menu.markers", "Markers", Markers(host)),
            Sep,
            Sleep(host),
            Check("playback.gapless", "Gapless Playback", player.Gapless, () => host.SetGapless(!player.Gapless)),
            Check("playback.resumeVideos", "Resume Videos Where Left", player.ResumeVideos,
                () => host.SetResumeVideos(!player.ResumeVideos))
        };
        if (host.PhoneLook)
            rows.AddRange([
                Sep, Act(host, "playback.phoneTools", "Sleep Timer, A-B Repeat, Markers...", AppAction.PhoneTools)
            ]);

        return rows;
    }

    private static string Times(double rate)
    {
        return rate.ToString("0.##", CultureInfo.InvariantCulture) + "×";
    }

    private static MenuEntry Speed(IAppMenuHost host)
    {
        var player = host.Player;
        var rows = new List<MenuEntry>
        {
            Item("speed.faster", "Faster", () => player.StepRate(1), KeyCmd.Faster),
            Item("speed.normal", "Normal", () => player.Rate = 1, KeyCmd.NormalSpeed),
            Item("speed.slower", "Slower", () => player.StepRate(-1), KeyCmd.Slower),
            Sep
        };
        rows.AddRange(MediaPlayer.RatePresets.Select(rate =>
            MenuEntry.Radio("speed.rate:" + Times(rate), Times(rate), Math.Abs(player.Rate - rate) < 1e-6,
                () => player.Rate = rate)));

        return Sub("menu.speed", $"Speed ({Times(player.Rate)})", rows);
    }

    /// <summary>"Add Marker Here" and one submenu per marker of the playing track.</summary>
    public static IReadOnlyList<MenuEntry> Markers(IAppMenuHost host)
    {
        var player = host.Player;
        var loaded = player.CurrentMedia is not null;
        var rows = new List<MenuEntry>
        {
            Item("marker.add", "Add Marker Here", () => player.AddMarker(), KeyCmd.MarkerAdd, loaded),
            Act(host, "marker.addNamed", "Add Named Marker...", AppAction.AddNamedMarker, loaded),
            Sep
        };
        var markers = player.CurrentMarkers;

        for (var i = 0; i < markers.Count; i++)
        {
            var index = i;
            rows.Add(Sub($"menu.marker.{i}",
                $"{MediaPlayer.FormatTime(markers[i].Seconds)}  {MediaPlayer.MarkerLabel(markers[i], i)}",
                [
                    Item($"marker.jump:{i}", "Jump Here", () => player.JumpToMarker(index)),
                    Item($"marker.repeat:{i}", "Repeat This Section", () => player.LoopMarkerSection(index)),
                    Item($"marker.setA:{i}", "Set as A", () => player.SetSectionPointAtMarker(index, false)),
                    Item($"marker.setB:{i}", "Set as B", () => player.SetSectionPointAtMarker(index, true)),
                    Sep,
                    Item($"marker.rename:{i}", "Rename...", () => host.RenameMarker(index)),
                    Item($"marker.delete:{i}", "Delete", () => player.RemoveMarker(index))
                ]));
        }

        return MenuEntries.Tidy(rows);
    }

    private static MenuEntry Sleep(IAppMenuHost host)
    {
        var player = host.Player;
        var header = player.SleepAtEndOfTrack ? "Sleep Timer (end of track)"
            : player.SleepRemaining is { } left ? $"Sleep Timer ({Math.Ceiling(left.TotalMinutes):0} min left)"
            : "Sleep Timer";
        var rows = MediaPlayer.SleepPresetMinutes
            .Select(m => Item($"sleep.minutes:{m}", $"{m} Minutes",
                () => player.StartSleepTimer(TimeSpan.FromMinutes(m))))
            .ToList();
        rows.AddRange(
        [
            Check("sleep.endOfTrack", "End of This Track", player.SleepAtEndOfTrack, player.StartSleepAtEndOfTrack),
            Sep,
            Check("sleep.off", "Off", !player.SleepTimerActive, player.CancelSleepTimer)
        ]);

        return Sub("menu.sleep", header, rows);
    }

    private static List<MenuEntry> AudioRows(IAppMenuHost host)
    {
        var player = host.Player;
        var sound = player.Equalizer;
        List<MenuEntry> effects =
        [
            Check("effects.crossfade", "Crossfading", sound.CrossFade, () => sound.CrossFade = !sound.CrossFade),
            Check("effects.wow", "Bass and Width (SRS WOW)", sound.Enhanced, () => sound.Enhanced = !sound.Enhanced),
            Sep,
            // In this submenu and not in one of their own, which would be a third level.
            .. new[] { "Quiet Mode Off", "Quiet Mode: Medium Difference", "Quiet Mode: Little Difference" }
                .Select((name, mode) => MenuEntry.Radio("effects.quiet:" + mode, name, sound.QuietMode == mode,
                    () => sound.QuietMode = mode))
        ];

        return
        [
            Item("audio.volumeUp", "Volume Up", () => player.Volume += VolumeStep, KeyCmd.VolumeUp),
            Item("audio.volumeDown", "Volume Down", () => player.Volume -= VolumeStep, KeyCmd.VolumeDown),
            Check("audio.mute", "Mute", player.Mute, () => player.Mute = !player.Mute, KeyCmd.Mute),
            Sep,
            AudioTracks(host),
            Sep,
            .. EqualizerRows(host),
            Sep,
            Sub("menu.levelling", "Volume Levelling", LevellingRows(host)),
            Sub("menu.effects", "Sound Effects", effects)
        ];
    }

    private static List<MenuEntry> LevellingRows(IAppMenuHost host)
    {
        var player = host.Player;
        var sound = player.Equalizer;
        (ReplayGainMode Mode, string Name)[] modes =
        [
            (ReplayGainMode.Off, "Off"), (ReplayGainMode.Track, "Even Out Each Track"),
            (ReplayGainMode.Album, "Even Out Albums (needs album tags)")
        ];

        return
        [
            .. modes.Select(l => MenuEntry.Radio("levelling.mode:" + l.Mode, l.Name, player.ReplayGain == l.Mode,
                () => host.SetReplayGain(l.Mode))),
            Sep,
            Check("levelling.auto", "Auto Volume Leveling", sound.AutoVolume,
                () => sound.AutoVolume = !sound.AutoVolume)
        ];
    }

    private static MenuEntry AudioTracks(IAppMenuHost host)
    {
        var player = host.Player;
        var tracks = player.AudioTracks;
        var rows = tracks.Select((track, index) =>
            MenuEntry.Radio("audioTrack.choose:" + index, track.Label, index == player.CurrentAudioTrack,
                () => player.SelectAudioTrack(index))).ToList();
        if (rows.Count == 0)
            rows.Add(Item("audioTrack.none", "(no other audio tracks)", () => { }, enabled: false));
        rows.AddRange(
        [
            Sep,
            Act(host, "audioTrack.load", "Load Audio File...", AppAction.LoadAudioFile,
                player.CurrentMedia is not null),
            Item("audioTrack.next", "Next Audio Track", () => host.Do(AppAction.NextAudioTrack), KeyCmd.NextAudioTrack,
                tracks.Count > 1)
        ]);

        return Sub("menu.audioTrack", "Audio Track", rows);
    }

    private static List<MenuEntry> EqualizerRows(IAppMenuHost host)
    {
        var eq = host.Player.Equalizer;

        return
        [
            Check("audio.equalizerOn", "Equalizer On", !eq.Bypass, () => eq.Bypass = !eq.Bypass),
            Item("audio.equalizer", "Equalizer...", () => host.Do(AppAction.Equalizer), KeyCmd.Effects),
            Sub("menu.presets", "Equalizer Presets", EqualizerSettings.Presets.Select((preset, index) =>
                MenuEntry.Radio("audio.preset:" + index, preset.Name, !eq.Bypass && eq.CurrentPreset == index, () =>
                {
                    eq.CurrentPreset = index;
                    eq.Bypass = false;
                })))
        ];
    }

    // ---- Picture and subtitles ----------------------------------------------------------------------

    public static MenuEntry Video(IAppMenuHost host)
    {
        return Sub("menu.video", "Video and Subtitles",
        [
            Aspect(host),
            Crop(host),
            Adjustments(host),
            SavePicture(host),
            Sep,
            Subtitles(host)
        ]);
    }

    private static MenuEntry Adjustments(IAppMenuHost host)
    {
        return Act(host, "video.adjustments", "Adjustments...", AppAction.VideoAdjustments, host.CanAdjustVideo);
    }

    private static MenuEntry SavePicture(IAppMenuHost host)
    {
        return Key(host, "video.savePicture", "Save Picture", KeyCmd.Snapshot, host.Player.HasVideo);
    }

    public static MenuEntry Aspect(IAppMenuHost host)
    {
        var video = host.Player.Video;
        var rows = VideoSettings.Aspects.Select(a =>
                MenuEntry.Radio("video.aspect:" + a.Key, a.Name, video.Aspect == a.Key, () => host.SetAspect(a.Key)))
            .ToList();
        rows.AddRange([
            Sep, Key(host, "video.nextAspect", "Next Aspect Ratio", KeyCmd.AspectRatio, host.Player.HasVideo)
        ]);

        return Sub("menu.aspect", $"Aspect Ratio ({VideoSettings.Aspects.First(a => a.Key == video.Aspect).Name})",
            rows);
    }

    public static MenuEntry Crop(IAppMenuHost host)
    {
        var cropped = host.Player.Video.Aspect == "crop";

        return Check("video.crop", "Crop to Fill", cropped, () => host.SetAspect(cropped ? "auto" : "crop"),
            KeyCmd.Crop);
    }

    public static MenuEntry Subtitles(IAppMenuHost host)
    {
        var player = host.Player;
        var loaded = player.Subtitles is not null;
        var found = host.Subtitles;
        var rows = new List<MenuEntry>
        {
            Check("subtitle.show", "Show", player.ShowSubtitles && loaded,
                () => player.ShowSubtitles = !player.ShowSubtitles, KeyCmd.SubtitleToggle),
            Sep
        };
        rows.AddRange(Choices("subtitle.choose", found));
        if (found.Count == 0)
            rows.Add(Item("subtitle.none",
                player.CurrentMedia is null ? "(open a video first)" : "(no subtitles in or next to the video)",
                () => { }, enabled: false));
        // The delay rows sit here and not in a submenu of their own, which would be a third level.
        rows.AddRange(
        [
            Sep,
            Item("subtitle.earlier", "Show Earlier by 0.1 s", () => player.NudgeSubtitleDelay(-1),
                KeyCmd.SubtitleEarlier, loaded),
            Item("subtitle.later", "Show Later by 0.1 s", () => player.NudgeSubtitleDelay(1), KeyCmd.SubtitleLater,
                loaded),
            Item("subtitle.earlierSecond", "Show Earlier by 1 s", () => player.NudgeSubtitleDelay(-10),
                enabled: loaded),
            Item("subtitle.laterSecond", "Show Later by 1 s", () => player.NudgeSubtitleDelay(10), enabled: loaded),
            Check("subtitle.noDelay",
                loaded && player.SubtitleDelay != TimeSpan.Zero
                    ? $"No Delay (now {MediaPlayer.DescribeDelay(player.SubtitleDelay)})"
                    : "No Delay",
                player.SubtitleDelay == TimeSpan.Zero, () => player.SetSubtitleDelay(TimeSpan.Zero), enabled: loaded),
            Sep,
            Act(host, "subtitle.load", "Load Subtitle File...", AppAction.LoadSubtitleFile)
        ]);

        return Sub("menu.subtitles", "Subtitles", rows);
    }

    public static MenuEntry Lyrics(IAppMenuHost host)
    {
        var onStage = host.FullMode && !host.PhoneLook;
        var rows = new List<MenuEntry>
        {
            Check("lyrics.show", onStage ? "Show Over the Video Area" : "Show Lyrics", onStage && host.LyricsOnStage,
                () => host.Do(AppAction.ShowLyrics), KeyCmd.Lyrics)
        };
        if (!host.PhoneLook)
            rows.Add(Check("lyrics.window", "Show in Own Window", host.LyricsWindowOpen,
                () => host.Do(AppAction.LyricsWindow)));
        rows.Add(Sep);
        rows.AddRange(LyricsActions.Select(a =>
            Item(a.Id, a.Text, () => host.Lyrics(a.Action), enabled: host.Player.CurrentMedia is not null)));

        return Sub("menu.lyrics", "Lyrics and Chords", rows);
    }

    /// <summary>The playing song, under its title. Null when nothing is playing.</summary>
    private static MenuEntry? Song(IAppMenuHost host)
    {
        if (host.Player.CurrentMedia is not { } media)
            return null;
        var rows = host.PlayingSong();

        if (rows.Count == 0)
            return null;
        var title = media.GetAttribute("title");
        if (title.Length > TitleLimit)
            title = title[..(char.IsHighSurrogate(title[TitleLimit - 2]) ? TitleLimit - 2 : TitleLimit - 1)] + "…";

        return Sub("menu.song", $"\"{title}\"", rows);
    }

    public static MenuEntry Library(IAppMenuHost host)
    {
        List<MenuEntry> rows =
        [
            Act(host, "library.open", "Open Media Library", AppAction.OpenLibrary),
            Act(host, "library.addFolder", "Add Folder...", AppAction.AddFolder),
            Act(host, "library.rescan", "Search Library Again", AppAction.RescanLibrary),
            Key(host, "library.savePlaylist", "Save Queue as Playlist...", KeyCmd.SavePlaylist,
                host.Player.CurrentPlaylist.Count > 0),
            Sep,
            .. host.OnlineJobs.Select(j => Item(j.Id, j.Text, j.Run)),
            Sep,
            .. host.CleanupJobs.Select(j => Item(j.Id, j.Text, j.Run)),
            Sep
        ];
        if (host.Undo is { } undo)
            rows.Add(Item(undo.Id, undo.Text, undo.Run));

        return Sub("menu.library", host.CleanupWaiting > 0 ? $"Library ({host.CleanupWaiting})" : "Library", rows);
    }

    // ---- View and Help ------------------------------------------------------------------------------

    private static List<MenuEntry> ViewRows(IAppMenuHost host)
    {
        var rows = new List<MenuEntry>();

        // The skin and the window's style cannot change under the full screen.
        if (!host.FullScreen)
        {
            List<MenuEntry> skins =
            [
                .. Choices("view.fullModeSkin", host.FullModeSkins),
                Sep,
                .. Choices("view.skin", host.Skins),
                Sep,
                Act(host, "view.addSkin", "Add Skin...", AppAction.AddSkin),
                Act(host, "view.skinsFolder", "Open Skins Folder", AppAction.OpenSkinsFolder) with
                {
                    DesktopOnly = true
                },
                Act(host, "view.skinChooser", "Skin Chooser", AppAction.SkinChooser)
            ];
            rows.AddRange(
            [
                MenuEntry.Radio("view.fullMode", "Full Mode", host.FullMode, () => host.Command(KeyCmd.FullMode)) with
                {
                    Shortcut = KeyCmd.FullMode
                },
                MenuEntry.Radio("view.skinMode", "Skin Mode", !host.FullMode, () => host.Command(KeyCmd.SkinMode)) with
                {
                    Shortcut = KeyCmd.SkinMode
                },
                Sub("menu.looks", "Full Mode Look", Choices("view.look", host.Looks)),
                Sub("menu.skins", "Skins", skins),
                WindowStyleMenu(host),
                SizeMenu(host),
                Sep
            ]);
        }

        rows.Add(AlwaysOnTop(host));
        if (host.HasDesktopWidget)
            rows.Add(Key(host, "view.widget", "Desktop Widget", KeyCmd.MiniWidget) with { DesktopOnly = true });
        rows.AddRange([Enhancements(host), Sep, Act(host, "view.nowPlaying", "Now Playing", AppAction.NowPlaying)]);

        return rows;
    }

    private static MenuEntry WindowStyleMenu(IAppMenuHost host)
    {
        return Sub("menu.windowStyle", "Window Style", Choices("view.windowStyle", host.WindowStyles)) with
        {
            DesktopOnly = true
        };
    }

    private static MenuEntry SizeMenu(IAppMenuHost host)
    {
        return Sub("menu.size", $"Size ({host.Zoom * 100:0}%)",
            [
                Key(host, "size.larger", "Larger", KeyCmd.ZoomIn),
                Key(host, "size.smaller", "Smaller", KeyCmd.ZoomOut),
                Key(host, "size.actual", "Actual Size", KeyCmd.ZoomReset),
                Sep,
                .. AppSettings.SkinZooms.Select(zoom =>
                    MenuEntry.Radio($"size.zoom:{zoom * 100:0}", $"{zoom * 100:0}%", Math.Abs(host.Zoom - zoom) < 1e-6,
                        () => host.SetZoom(zoom)))
            ]) with
            {
                DesktopOnly = true
            };
    }

    private static MenuEntry AlwaysOnTop(IAppMenuHost host)
    {
        return Check("view.alwaysOnTop", "Always on Top", host.AlwaysOnTop, () => host.Command(KeyCmd.AlwaysOnTop),
                KeyCmd.AlwaysOnTop) with
            {
                DesktopOnly = true
            };
    }

    private static MenuEntry Enhancements(IAppMenuHost host)
    {
        MenuEntry Pane(string text, string view)
        {
            return Item("enhancement.pane:" + view, text, () => host.ShowEnhancement(view));
        }

        return Sub("menu.enhancements", "Enhancements",
            [
                Check("enhancement.show", "Show Enhancements", host.EnhancementsAvailable && host.EnhancementsShown,
                    () => host.Do(AppAction.ToggleEnhancements)),
                Sep,
                Pane("Color Chooser", "AppColorView"),
                Pane("Crossfading and Auto Volume Leveling", "CrossFadeView"),
                Pane("Graphic Equalizer", "EQView"),
                Pane("Quiet Mode", "AdvancedAudioView"),
                Pane("SRS WOW Effects", "SRSView"),
                Pane("Video Settings", "VideoSettingsView")
            ]) with
            {
                Enabled = host.EnhancementsAvailable
            };
    }

    private static MenuEntry KeyboardShortcuts(IAppMenuHost host)
    {
        return Act(host, "help.keyboard", "Keyboard Shortcuts...", AppAction.KeyboardShortcuts) with
        {
            DesktopOnly = true
        };
    }

    private static List<MenuEntry> HelpRows(IAppMenuHost host)
    {
        return
        [
            KeyboardShortcuts(host),
            Item("help.about", "About Pardeh", () => host.Do(AppAction.About), KeyCmd.About)
        ];
    }

    // ---- Now Playing options ------------------------------------------------------------------------

    /// <summary>The original full mode's "Select Now Playing options" button.</summary>
    public static IReadOnlyList<MenuEntry> NowPlayingOptions(IAppMenuHost host)
    {
        MenuEntry Toggle(string text, string name)
        {
            return Check("nowPlaying." + name, text, host.NowPlayingOption(name),
                () => host.ToggleNowPlayingOption(name));
        }

        return Done(host,
        [
            Toggle("Show Enhancements", "showSettings"),
            Toggle("Show Title", "showTitles"),
            Toggle("Show Media Information", "showMetadata"),
            Toggle("Show Playlist", "showPlaylist"),
            Sep,
            Enhancements(host),
            Sep,
            Sub("menu.playback", "Playback", PlaybackRows(host)),
            Sub("menu.audio", "Audio", AudioRows(host)),
            Video(host) with { Enabled = host.Player.HasVideo },
            Toggle("Maximize the Video and Visualization Pane", "quickHide"),
            FullScreen(host)
        ]);
    }

    private static IEnumerable<MenuEntry> Choices(string id, IReadOnlyList<MenuChoice> choices, bool radio = true)
    {
        return choices.Select((c, i) =>
            (radio ? MenuEntry.Radio($"{id}:{i}", c.Name, c.Chosen, c.Run) : MenuEntry.Item($"{id}:{i}", c.Name, c.Run))
                with
                {
                    Enabled = c.Enabled, Shortcut = c.Shortcut
                });
    }

}