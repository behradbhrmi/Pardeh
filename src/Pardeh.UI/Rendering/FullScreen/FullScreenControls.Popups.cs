// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: FullScreenControls.Popups.cs
// 
// ====================================================

using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Pardeh.Core.Input;
using Pardeh.Core.Playback;

namespace Pardeh.UI.Rendering;

/// <summary>The menus of the controls: speed, audio and subtitles, picture shape, More and its pages.</summary>
internal sealed partial class FullScreenControls
{

    private const string PopupPrefix = "popup:";

    // ---- Drawing ------------------------------------------------------------------------------------------------------

    private const double PopupPad = 8, ColumnGap = 10;

    private static readonly (FullScreenLayout Layout, string Name)[] LayoutNames =
    [
        (FullScreenLayout.Cinema, "Cinema"), (FullScreenLayout.Panel, "Floating panel"), (FullScreenLayout.Bar, "Bar")
    ];

    private IReadOnlyList<MediaDetail>? _details;

    private MediaItem? _detailsMedia;

    private Rect _popupArea;

    private (Point Start, double Scroll, bool Moved)? _popupPress;

    private double _popupRight;

    private double _popupScroll, _popupMaxScroll;

    private IReadOnlyList<FullScreenChoice> _subtitleChoices = [];

    private MediaItem? _subtitleChoicesMedia;

    internal PopupKind OpenMenu { get; private set; }

    /// <summary>Closes the open menu (Esc). False when none was open.</summary>
    public bool ClosePopup()
    {
        if (OpenMenu == PopupKind.None)
            return false;
        OpenMenu = PopupKind.None;
        _popupPress = null;
        _popupArea = default;
        Activity();

        return true;
    }

    /// <summary>Opens a menu with its right edge at <paramref name="right" />.</summary>
    private void OpenPopup(PopupKind kind, double right)
    {
        OpenMenu = kind;
        _popupRight = right;
        _popupScroll = _popupMaxScroll = 0;
        _subtitleChoicesMedia = null;
    }

    /// <summary>
    ///     Looked up once per opened menu and video (it reads the folder): the next video may start while the menu is
    ///     open.
    /// </summary>
    private void ReadSubtitleChoices(MediaPlayer player)
    {
        if (ReferenceEquals(_subtitleChoicesMedia, player.CurrentMedia))
            return;
        _subtitleChoicesMedia = player.CurrentMedia;
        _subtitleChoices = Host?.SubtitleChoices() ?? [];
    }

    /// <summary>A page of the More menu takes its place.</summary>
    private void Turn(PopupKind page)
    {
        OpenPopup(page, _popupRight);
    }

    private static bool OpensPopup(string id, PopupKind kind)
    {
        return id switch
        {
            "speed" => kind == PopupKind.Speed,
            "subtitles" or "audio" => kind == PopupKind.Tracks,
            "picture" => kind == PopupKind.Picture,
            "more" => kind is PopupKind.More or PopupKind.Markers or PopupKind.Sleep or PopupKind.Info
                or PopupKind.Layout,
            _ => false
        };
    }

    private List<(double Width, List<Row> Rows)> Columns(MediaPlayer player)
    {
        return OpenMenu switch
        {
            PopupKind.Speed => [(252, SpeedRows(player))],
            PopupKind.Tracks => TrackColumns(player),
            PopupKind.Picture => [(210, PictureRows(player))],
            PopupKind.More => [(264, MoreRows(player))],
            PopupKind.Markers => [(300, MarkerRows(player))],
            PopupKind.Sleep => [(220, SleepRows(player))],
            PopupKind.Info => [(430, InfoRows(player))],
            PopupKind.Layout => [(260, LayoutRows())],
            _ => []
        };
    }

    private static List<Row> SpeedRows(MediaPlayer player)
    {
        return
        [
            new Heading("Playback speed"),
            new Grid(MediaPlayer.RatePresets.Select(rate => (
                string.Create(CultureInfo.InvariantCulture, $"{rate:0.##}×"),
                Math.Abs(player.Rate - rate) < 1e-6, (Action)(() => player.Rate = rate))).ToList()),
            new Stepper("Fine steps", string.Create(CultureInfo.InvariantCulture, $"{player.Rate:0.00}×"),
                () => player.Rate -= 0.05, () => player.Rate += 0.05)
        ];
    }

    private List<(double, List<Row>)> TrackColumns(MediaPlayer player)
    {
        var video = player.HasVideo;
        if (video)
            ReadSubtitleChoices(player);
        var audio = new List<Row> { new Heading("Audio") };
        var tracks = player.AudioTracks;

        for (var i = 0; i < tracks.Count; i++)
        {
            var index = i;
            audio.Add(new Choice(tracks[i].Label, () => player.SelectAudioTrack(index), i == player.CurrentAudioTrack,
                Stays: true));
        }

        if (tracks.Count == 0)
            audio.Add(new Choice("This file's own sound", null, true));

        if (video)
        {
            audio.Add(new Choice("Add a dub file…", () => Host?.LoadAudioFile(), Dim: true));
            audio.Add(new Stepper("Delay", MediaPlayer.DescribeAudioDelay(player.AudioDelay),
                () => player.NudgeAudioDelay(-1), () => player.NudgeAudioDelay(1)));
        }

        if (!video)
            return [(270, audio)];

        var subtitles = new List<Row>
        {
            new Heading("Subtitles"),
            new Choice("Off", () => player.ShowSubtitles = false, !player.ShowSubtitles || player.Subtitles is null,
                Stays: true)
        };
        subtitles.AddRange(_subtitleChoices.Select(c => new Choice(c.Label, c.Choose, c.IsChosen(), Stays: true)));
        // A file loaded by hand from elsewhere is not among the choices.
        if (player is { ShowSubtitles: true, Subtitles: { } shown } && !_subtitleChoices.Any(c => c.IsChosen()))
            subtitles.Add(new Choice(Path.GetFileName(shown.Path), null, true));
        subtitles.Add(new Choice("Load a file…", () => Host?.LoadSubtitleFile(), Dim: true));
        subtitles.Add(new Stepper("Delay", MediaPlayer.DescribeDelay(player.SubtitleDelay),
            () => player.NudgeSubtitleDelay(-1), () => player.NudgeSubtitleDelay(1),
            player.Subtitles is not null));

        return [(270, audio), (270, subtitles)];
    }

    private List<Row> PictureRows(MediaPlayer player)
    {
        var rows = new List<Row> { new Heading("Picture shape") };
        rows.AddRange(VideoSettings.Aspects.Select(a =>
            new Choice(a.Name, () => Host?.SetAspect(a.Key), player.Video.Aspect == a.Key, Stays: true)));

        return rows;
    }

    private List<Row> MoreRows(MediaPlayer player)
    {
        var queue = player.CurrentPlaylist.Count > 1;
        // What a narrow screen leaves off the row is found here.
        var onRow = _hits.Select(h => h.Id).ToHashSet();
        var rows = new List<Row>
        {
            new Choice("Stop", player.Stop, Right: Key(KeyCmd.Stop))
        };

        if (!onRow.Contains("previous"))
        {
            rows.Add(new Choice("Previous", player.Previous));
            rows.Add(new Choice("Next", player.Next));
        }

        if (!onRow.Contains("back10"))
        {
            rows.Add(new Choice("Back 10 seconds", () => player.SeekBy(-10), Stays: true));
            rows.Add(new Choice("Forward 10 seconds", () => player.SeekBy(10), Stays: true));
        }

        if (!onRow.Contains("mute"))
            rows.Add(new Choice("Mute", () => player.Mute = !player.Mute, player.Mute, Stays: true));

        if (queue && !onRow.Contains("shuffle"))
        {
            rows.Add(new Choice("Shuffle", () => player.Shuffle = !player.Shuffle, player.Shuffle, Stays: true));
            rows.Add(new Choice("Repeat", () => player.Loop = !player.Loop, player.Loop, Stays: true));
        }

        if (!onRow.Contains("audio") && !onRow.Contains("subtitles"))
            rows.Add(new Choice("Audio…", () => Turn(PopupKind.Tracks), Stays: true));

        if (player.HasVideo)
        {
            if (!onRow.Contains("picture"))
                rows.Add(new Choice("Picture shape…", () => Turn(PopupKind.Picture), Stays: true));
            rows.Add(new Choice("Save a picture", () => Host?.RunCommand(KeyCmd.Snapshot),
                Right: Key(KeyCmd.Snapshot)));
            rows.Add(new Choice("Next frame", () => Host?.RunCommand(KeyCmd.FrameStep), Right: Key(KeyCmd.FrameStep),
                Stays: true));
        }

        rows.Add(new Choice("Jump to time…", () => Host?.RunCommand(KeyCmd.JumpToTime), Right: Key(KeyCmd.JumpToTime)));
        rows.Add(new Choice(
            player.SectionLoopActive ? "A-B repeat: clear" :
            player.LoopStart is not null ? "A-B repeat: set B here" : "A-B repeat: set A here",
            player.CycleSectionLoop, player.SectionLoopActive, Key(KeyCmd.AbRepeat), Stays: true));
        rows.Add(new Choice("Markers", () => Turn(PopupKind.Markers), Right: "›", Stays: true));
        var sleep = player.SleepAtEndOfTrack
            ? "End of item  ›"
            : player.SleepRemaining is { } left
                ? string.Create(CultureInfo.InvariantCulture, $"{Math.Ceiling(left.TotalMinutes):0} min  ›")
                : "›";
        rows.Add(new Choice("Sleep timer", () => Turn(PopupKind.Sleep), Right: sleep, Stays: true));
        rows.Add(new Choice("Media information", () => Turn(PopupKind.Info), Right: "›", Stays: true));
        rows.Add(new Choice("Controls", () => Turn(PopupKind.Layout), Right: "›", Stays: true));

        return rows;
    }

    private string? Key(string command)
    {
        return OperatingSystem.IsAndroid() ? null : Host?.KeyText(command);
    }

    private Choice BackToMore()
    {
        return new Choice("‹  Back", () => Turn(PopupKind.More), Dim: true, Stays: true);
    }

    private List<Row> MarkerRows(MediaPlayer player)
    {
        var rows = new List<Row>
        {
            BackToMore(),
            new Heading("Markers"),
            new Choice("Add a marker here", () => player.AddMarker(), Right: Key(KeyCmd.MarkerAdd), Stays: true),
            new Choice("Add a named marker…", () => Host?.NameMarker())
        };
        var markers = player.CurrentMarkers;

        for (var i = 0; i < markers.Count; i++)
        {
            var index = i;
            rows.Add(new Choice(
                $"{MediaPlayer.FormatTime(markers[i].Seconds)}   {MediaPlayer.MarkerLabel(markers[i], i)}",
                () => player.JumpToMarker(index), Stays: true));
        }

        return rows;
    }

    private List<Row> SleepRows(MediaPlayer player)
    {
        var rows = new List<Row> { BackToMore(), new Heading("Sleep timer") };
        rows.AddRange(MediaPlayer.SleepPresetMinutes.Select(minutes => new Choice(
            string.Create(CultureInfo.InvariantCulture, $"{minutes} minutes"),
            () => player.StartSleepTimer(TimeSpan.FromMinutes(minutes)))));
        rows.Add(new Choice("End of this item", player.StartSleepAtEndOfTrack, player.SleepAtEndOfTrack));
        rows.Add(new Choice("Off", player.CancelSleepTimer, !player.SleepTimerActive));

        return rows;
    }

    private List<Row> InfoRows(MediaPlayer player)
    {
        var rows = new List<Row> { BackToMore(), new Heading("Media information") };

        if (player.CurrentMedia is not { } media)
            return rows;

        if (!ReferenceEquals(media, _detailsMedia))
        {
            _detailsMedia = media;
            _details = null;
            _ = LoadDetails(player, media);
        }

        var isFile = !media.Source.Contains("://", StringComparison.Ordinal);
        rows.Add(new Fact(isFile ? "File" : "Address", isFile ? Path.GetFileName(media.Source) : media.Source));
        if (_details is null)
            rows.Add(new Fact(string.Empty, "Reading the file…"));
        else
            rows.AddRange(_details.Select(d => new Fact(d.Label, d.Value)));

        return rows;
    }

    private async Task LoadDetails(MediaPlayer player, MediaItem media)
    {
        IReadOnlyList<MediaDetail> read;

        try
        {
            read = await Task.Run(() =>
            {
                var details = player.ReadDetails(media).ToList();
                if (File.Exists(media.Source))
                    details.Add(new MediaDetail("File size", SizeText(new FileInfo(media.Source).Length)));

                return details;
            });
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            read = [new MediaDetail(string.Empty, "The file's details could not be read.")];
        }

        if (ReferenceEquals(media, _detailsMedia))
            _details = read;
    }

    private static string SizeText(long bytes)
    {
        return bytes >= 1L << 30
            ? string.Create(CultureInfo.InvariantCulture, $"{bytes / (double)(1L << 30):0.00} GB")
            : string.Create(CultureInfo.InvariantCulture, $"{bytes / (double)(1L << 20):0.0} MB");
    }

    private List<Row> LayoutRows()
    {
        var rows = new List<Row> { BackToMore(), new Heading("Layout") };

        if (Host is not { } host)
            return rows;
        var settings = host.Settings;

        void Set(Action change)
        {
            change();
            host.SaveSettings();
        }

        rows.AddRange(LayoutNames.Select(l => new Choice(l.Name,
            () => Set(() => settings.FullScreenLayout = l.Layout.ToString()),
            LayoutOf(settings.FullScreenLayout) == l.Layout, Stays: true)));
        rows.Add(new Heading("Options"));
        rows.Add(new Choice("Windows 11 style",
            () => Set(() => settings.ModernFullScreenBar = !settings.ModernFullScreenBar), settings.ModernFullScreenBar,
            Stays: true));
        rows.Add(new Choice("Pictures over the seek bar",
            () => Set(() => settings.FullScreenSeekPreview = !settings.FullScreenSeekPreview),
            settings.FullScreenSeekPreview, Stays: true));
        rows.Add(new Choice("Thin progress line when hidden",
            () => Set(() => settings.FullScreenProgressLine = !settings.FullScreenProgressLine),
            settings.FullScreenProgressLine, Stays: true));
        rows.Add(new Choice("Tidy video titles",
            () => Set(() => settings.FullScreenCleanTitle = !settings.FullScreenCleanTitle),
            settings.FullScreenCleanTitle, Stays: true));

        return rows;
    }

    private void DrawPopup(DrawingContext context, Theme theme, Size area, MediaPlayer player)
    {
        var columns = Columns(player);

        if (columns.Count == 0)
            return;
        // Two columns stand one above the other on a screen too narrow for both.
        if (columns.Count == 2 && columns.Sum(c => c.Width) + ColumnGap + 2 * PopupPad > area.Width - 12)
            columns = [(columns[0].Width, columns[0].Rows.Concat(columns[1].Rows).ToList())];

        var width = Math.Min(columns.Sum(c => c.Width) + ColumnGap * (columns.Count - 1) + 2 * PopupPad,
            area.Width - 12);
        var content = columns.Max(c => c.Rows.Sum(r => r.Height)) + 2 * PopupPad;
        // Above the controls; on a low screen it may cover them.
        var floor = area.Height - _bottomInset - 6;
        if (floor - 12 < Math.Min(content, 240))
            floor = area.Height - 8;
        var height = Math.Min(content, floor - 8);
        _popupMaxScroll = Math.Max(0, content - height);
        _popupScroll = Math.Clamp(_popupScroll, 0, _popupMaxScroll);
        var x = Math.Clamp(_popupRight - width, 6, Math.Max(6, area.Width - width - 6));
        _popupArea = new Rect(x, floor - height, width, height);
        Box(context, theme, _popupArea, 9);

        var clip = _popupArea.Deflate(1);
        using var clipped = context.PushClip(clip);
        var left = _popupArea.X + PopupPad;
        var number = 0;
        var scale = (width - 2 * PopupPad - ColumnGap * (columns.Count - 1)) / columns.Sum(c => c.Width);

        foreach (var (columnWidth, rows) in columns)
        {
            var wide = columnWidth * scale;
            var y = _popupArea.Y + PopupPad - _popupScroll;

            foreach (var row in rows)
            {
                if (y + row.Height > clip.Y && y < clip.Bottom)
                    DrawPopupRow(context, theme, row, new Rect(left, y, wide, row.Height), clip, ref number);
                y += row.Height;
            }

            left += wide + ColumnGap;
        }

        if (_popupMaxScroll > 0)
        {
            var track = height - 12;
            var thumb = Math.Max(24, track * height / content);
            context.DrawRectangle(Rail, null,
                new Rect(_popupArea.Right - 6, _popupArea.Y + 6 + (track - thumb) * _popupScroll / _popupMaxScroll, 3,
                    thumb), 1.5, 1.5);
        }
    }

    private void DrawPopupRow(DrawingContext context, Theme theme, Row row, Rect area, Rect clip, ref int number)
    {
        switch (row)
        {
            case Heading heading:
                TextAt(context, Format(heading.Text.ToUpperInvariant(), 10.5, theme.Dim, true, area.Width - 16),
                    area.X + 8, area.Center.Y + 2);

                break;
            case Choice choice:
            {
                var id = $"{PopupPrefix}{number++}:{choice.Text}"; // two columns may both say "English"
                var box = area.Deflate(new Thickness(0, 1));

                if (choice.Chosen)
                {
                    context.DrawRectangle(Lit, null, box, 4, 4);
                    context.DrawRectangle(theme.AccentBrush, null, new Rect(box.X + 2, box.Y + 6, 3, box.Height - 12),
                        1.5, 1.5);
                }
                else if (_hoverId == id && choice.Run is not null)
                {
                    context.DrawRectangle(Hovered, null, box, 4, 4);
                }

                var right = choice.Right is null ? null : Format(choice.Right, 11.5, theme.Dim);
                TextAt(context,
                    Format(choice.Text, 13, choice.Dim ? theme.Dim : theme.Ink,
                        maxWidth: area.Width - 22 - (right?.Width + 8 ?? 0)), area.X + 11, area.Center.Y);
                if (right is not null)
                    TextAt(context, right, area.Right - 9 - right.Width, area.Center.Y);
                if (choice.Run is { } run)
                    AddPopupHit(id, box, clip, () =>
                    {
                        run();
                        if (!choice.Stays)
                            ClosePopup();
                    });

                break;
            }

            case Stepper stepper:
            {
                var plus = new Rect(area.Right - 30, area.Center.Y - 13, 28, 26);
                var value = Format(stepper.Value, 12.5, stepper.Enabled ? theme.Ink : theme.Dim);
                var minus = new Rect(plus.X - 28 - 70, plus.Y, 28, 26);
                TextAt(context,
                    Format(stepper.Text, 13, stepper.Enabled ? theme.Ink : theme.Dim, maxWidth: minus.X - area.X - 14),
                    area.X + 11, area.Center.Y);
                TextAt(context, value, (minus.Right + plus.X - value.Width) / 2, area.Center.Y);

                foreach (var (sign, button, run) in new[] { ("−", minus, stepper.Less), ("+", plus, stepper.More) })
                {
                    var id = $"{PopupPrefix}{stepper.Text}{number++}:{sign}";
                    context.DrawRectangle(_hoverId == id && stepper.Enabled ? Lit : Hovered, null, button, 4, 4);
                    var glyph = Format(sign, 15, stepper.Enabled ? theme.Ink : theme.Dim);
                    TextAt(context, glyph, button.Center.X - glyph.Width / 2, button.Center.Y - 0.5);
                    if (stepper.Enabled)
                        AddPopupHit(id, button, clip, run);
                }

                break;
            }

            case Grid grid:
            {
                var cell = (area.Width - 3 * 4) / 4;

                for (var i = 0; i < grid.Cells.Count; i++)
                {
                    var (text, chosen, run) = grid.Cells[i];
                    var box = new Rect(area.X + i % 4 * (cell + 4), area.Y + i / 4 * 36, cell, 31);
                    var id = $"{PopupPrefix}{number++}:{text}";
                    context.DrawRectangle(chosen ? theme.AccentBrush : _hoverId == id ? Lit : null,
                        chosen ? null : Stroke(theme.Edge), box, 4, 4);
                    var label = Format(text, 12.5, chosen ? Brushes.Black : theme.Ink, chosen);
                    TextAt(context, label, box.Center.X - label.Width / 2, box.Center.Y);
                    AddPopupHit(id, box, clip, run);
                }

                break;
            }

            case Fact fact:
                TextAt(context, Format(fact.Label, 12, theme.Dim, maxWidth: 112), area.X + 8, area.Center.Y);
                TextAt(context, Format(fact.Value, 12.5, theme.Ink, maxWidth: area.Width - 134), area.X + 126,
                    area.Center.Y);

                break;
        }
    }

    private void AddPopupHit(string id, Rect area, Rect clip, Action run)
    {
        var shown = area.Intersect(clip);
        if (shown.Height >= 6)
            _hits.Add(new Hit(id, shown, run, null));
    }

    internal enum PopupKind
    {

        None,

        Speed,

        Tracks,

        Picture,

        More,

        Markers,

        Sleep,

        Info,

        Layout

    }

    // ---- Rows -------------------------------------------------------------------------------------------------------

    private abstract record Row(double Height);

    private sealed record Heading(string Text) : Row(28);

    /// <summary>A choice. <paramref name="Stays" />: the menu stays open after it.</summary>
    private sealed record Choice(
        string Text,
        Action? Run,
        bool Chosen = false,
        string? Right = null,
        bool Dim = false,
        bool Stays = false) : Row(29);

    private sealed record Stepper(string Text, string Value, Action Less, Action More, bool Enabled = true) : Row(31);

    /// <summary>Choices side by side, four to a line.</summary>
    private sealed record Grid(IReadOnlyList<(string Text, bool Chosen, Action Run)> Cells)
        : Row((Cells.Count + 3) / 4 * 36 + 2);

    private sealed record Fact(string Label, string Value) : Row(25);

}