// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: FullScreenControls.Layouts.cs
// 
// ====================================================

using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Pardeh.Core.Input;
using Pardeh.Core.Playback;

namespace Pardeh.UI.Rendering;

/// <summary>The three layouts: Cinema, Floating panel and Bar.</summary>
internal sealed partial class FullScreenControls
{

    private const double ButtonSize = 36, ButtonGap = 4, PlaySize = 46, Edge = 20;

    private (string Name, string Title) _tidied = (string.Empty, string.Empty);

    private Facts ReadFacts(MediaPlayer player, AppSettings settings)
    {
        var media = player.CurrentMedia;
        var video = player.HasVideo;
        var position = player.CurrentPosition;
        var duration = player.Duration;
        var title = media?.Name ?? string.Empty;
        // Only a name made from the file's name is tidied: a title tag is what its author wrote.
        if (video && settings.FullScreenCleanTitle && media is not null && IsFileName(media))
            title = Tidied(title);

        var chips = new List<Chip>();

        if (video)
        {
            var frame = player.CurrentVideoFrame;
            var size = media is { VideoWidth: > 0 }
                ? (media.VideoWidth, media.VideoHeight)
                : (frame?.Width ?? 0, frame?.Height ?? 0);
            if (PlaybackText.ResolutionLabel(size.Item1, size.Item2) is { } resolution)
                chips.Add(new Chip(resolution, false));
        }
        else if (media is not null)
        {
            foreach (var attribute in new[] { "Author", "Album" })
                if (media.GetAttribute(attribute) is { Length: > 0 } value)
                    chips.Add(new Chip(Shorten(value, 40), false));
        }

        var tracks = player.AudioTracks;
        if (tracks.Count > 1 && player.CurrentAudioTrack is var current && current >= 0 && current < tracks.Count)
            chips.Add(new Chip("Audio: " + Shorten(tracks[current].Label, 28), false));
        if (video && player.ShowSubtitles && player.Subtitles is { } subtitles)
            chips.Add(new Chip(
                "Subtitles: " + Shorten(player.EmbeddedSubtitle?.Label ?? SubtitleFileLabel(subtitles.Path, media), 28),
                false));
        var queue = player.CurrentPlaylist;
        if (queue.Count > 1 && queue.CurrentIndex >= 0)
            chips.Add(new Chip(
                string.Create(CultureInfo.InvariantCulture, $"{queue.CurrentIndex + 1} of {queue.Count}"), false));

        if (player.SleepAtEndOfTrack)
            chips.Add(new Chip("Sleep at the end of this item", true));
        else if (player.SleepRemaining is { } sleep)
            chips.Add(new Chip("Sleep in " + MediaPlayer.FormatTime(sleep.TotalSeconds), true));
        if (player.SectionLoopActive)
            chips.Add(new Chip(
                $"Repeating {MediaPlayer.FormatTime(player.LoopStart!.Value)} – {MediaPlayer.FormatTime(player.LoopEnd!.Value)}",
                true));
        else if (player.LoopStart is { } a)
            chips.Add(new Chip("A at " + MediaPlayer.FormatTime(a), true));
        if (video && player.AudioDelay != TimeSpan.Zero)
            chips.Add(new Chip("Audio delay " + MediaPlayer.DescribeAudioDelay(player.AudioDelay), true));
        if (video && player.SubtitleDelay != TimeSpan.Zero)
            chips.Add(new Chip("Subtitle delay " + MediaPlayer.DescribeDelay(player.SubtitleDelay), true));

        var chapters = player.Chapters;
        var chapter = PlaybackText.ChapterIndex(chapters, position);
        var chapterText = chapter < 0
            ? null
            : string.IsNullOrWhiteSpace(chapters[chapter].Title)
                ? string.Create(CultureInfo.InvariantCulture, $"Chapter {chapter + 1} of {chapters.Count}")
                : string.Create(CultureInfo.InvariantCulture,
                    $"Chapter {chapter + 1} of {chapters.Count} · {chapters[chapter].Title}");

        var total = duration > 0
            ? string.Create(CultureInfo.InvariantCulture,
                $"{MediaPlayer.FormatTime(duration)} total · {Math.Clamp(position / duration, 0, 1) * 100:0}%")
            : null;
        var right = duration <= 0 ? "Live"
            : settings.FullScreenShowRemaining ? "−" + MediaPlayer.FormatTime(Math.Ceiling(duration - position))
            : MediaPlayer.FormatTime(duration);

        return new Facts(title, chips, PlaybackText.EndsAt(Now(), position, duration, player.Rate), chapterText, total,
            right, MediaPlayer.FormatTime(position));
    }

    /// <summary>
    ///     The name tidied into a title, worked out once for each name: it takes several searches, and this is asked
    ///     every frame.
    /// </summary>
    private string Tidied(string name)
    {
        if (!string.Equals(_tidied.Name, name, StringComparison.Ordinal))
            _tidied = (name, PlaybackText.CleanVideoTitle(name));

        return _tidied.Title;
    }

    private static bool IsFileName(MediaItem media)
    {
        return string.Equals(media.Name, Path.GetFileNameWithoutExtension(media.Source), StringComparison.Ordinal);
    }

    /// <summary>A subtitle file named after its video ("film.fa.srt") shows only what it adds ("fa").</summary>
    private static string SubtitleFileLabel(string path, MediaItem? media)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        if (media is not null && Path.GetFileNameWithoutExtension(media.Source) is { Length: > 0 } video
                              && name.StartsWith(video, StringComparison.OrdinalIgnoreCase))
            name = name[video.Length..].Trim('.', ' ', '_', '-');

        return name.Length > 0 ? name : "On";
    }

    private static string Shorten(string text, int length)
    {
        return text.Length <= length ? text : text[..(length - 1)].TrimEnd() + "…";
    }

    private Item Button(string id, string icon, string tip, Action click, int rank = 0, bool lit = false,
        bool open = false, string? command = null, string? over = null)
    {
        return new Item(id, ButtonSize, rank, (context, theme, area) =>
        {
            if (open)
                context.DrawRectangle(Lit, null, area, 5, 5);
            else if (_hoverId == id)
                context.DrawRectangle(Hovered, null, area, 5, 5);
            var ink = lit ? theme.AccentBrush : theme.Ink;
            Icon(context, icon, area.Center, 20, ink);

            if (over is not null)
            {
                var label = Format(over, 8, ink, true);
                TextAt(context, label, area.Center.X - label.Width / 2, area.Center.Y + 1);
            }

            _hits.Add(new Hit(id, area, click, WithKey(tip, command)));
        });
    }

    private string WithKey(string tip, string? command)
    {
        return command is not null && !OperatingSystem.IsAndroid() && Host?.KeyText(command) is { } key
            ? $"{tip} ({key})"
            : tip;
    }

    private Item PlayButton(MediaPlayer player, double size)
    {
        var playing = player.PlayState == PlayState.Playing;

        return new Item("playpause", size, 0, (context, theme, area) =>
        {
            context.DrawEllipse(theme.PlayFace, null, area.Center, size / 2, size / 2);
            Icon(context, playing ? "pause" : "play", new Point(area.Center.X + (playing ? 0 : 1), area.Center.Y),
                size * 0.42, theme.PlayInk);
            _hits.Add(new Hit("playpause", area, () =>
            {
                if (player.PlayState == PlayState.Playing)
                    player.Pause();
                else
                    player.Play();
            }, WithKey(playing ? "Pause" : "Play", KeyCmd.PlayPause)));
        });
    }

    private Item PreviousButton(MediaPlayer player, int rank)
    {
        return Button("previous", "previous", "Previous", player.Previous, rank, command: KeyCmd.Previous);
    }

    private Item NextButton(MediaPlayer player, int rank)
    {
        var queue = player.CurrentPlaylist;
        var tip = !queue.Shuffle && queue.CurrentIndex >= 0 && queue.CurrentIndex + 1 < queue.Count
            ? "Next: " + Shorten(queue.Items[queue.CurrentIndex + 1].Name, 60)
            : "Next";

        return Button("next", "next", tip, player.Next, rank, command: KeyCmd.Next);
    }

    private List<Item> Transport(MediaPlayer player, bool stop)
    {
        var items = new List<Item>();

        if (stop)
        {
            items.Add(PlayButton(player, 40));
            items.Add(Button("stop", "stop", "Stop", player.Stop, 5, command: KeyCmd.Stop));
        }

        items.Add(PreviousButton(player, 3));
        items.Add(Button("back10", "back", "Back 10 seconds", () => player.SeekBy(-10), 1, command: KeyCmd.BackShort,
            over: "10"));
        if (!stop)
            items.Add(PlayButton(player, PlaySize));
        items.Add(Button("forward10", "forward", "Forward 10 seconds", () => player.SeekBy(10), 1,
            command: KeyCmd.ForwardShort, over: "10"));
        items.Add(NextButton(player, 3));

        return items;
    }

    private List<Item> Sound(MediaPlayer player, double sliderWidth)
    {
        var muted = player.Mute || player.Volume <= 0;

        return
        [
            Button("mute", muted ? "muted" : "volume", player.Mute ? "Unmute" : "Mute",
                () => player.Mute = !player.Mute, 2, command: KeyCmd.Mute),
            new Item("volume", sliderWidth, 4, (context, theme, area) =>
            {
                _volume = new Rect(area.X + 6, area.Center.Y - 6, area.Width - 12, 12);
                var level = player.Mute ? 0 : player.Volume / 100;
                var rail = new Rect(_volume.X, area.Center.Y - 2, _volume.Width, 4);
                context.DrawRectangle(Rail, null, rail, 2, 2);
                context.DrawRectangle(theme.AccentBrush, null,
                    new Rect(rail.X, rail.Y, rail.Width * level, rail.Height), 2, 2);
                context.DrawEllipse(theme.AccentBrush, Stroke(theme.Ink, 2),
                    new Point(rail.X + rail.Width * level, area.Center.Y), 5.5, 5.5);
            }),
            new Item("percent", 42, 9, (context, theme, area) =>
                TextAt(context,
                    Format(string.Create(CultureInfo.InvariantCulture, $"{(player.Mute ? 0 : player.Volume):0}%"), 12.5,
                        theme.Dim), area.X + 2, area.Center.Y))
        ];
    }

    private List<Item> Modes(MediaPlayer player)
    {
        return player.CurrentPlaylist.Count < 2
            ? []
            :
            [
                Button("shuffle", "shuffle", player.Shuffle ? "Shuffle is on" : "Shuffle",
                    () => player.Shuffle = !player.Shuffle, 8, player.Shuffle, command: KeyCmd.Shuffle),
                Button("repeat", "repeat", player.Loop ? "Repeat is on" : "Repeat", () => player.Loop = !player.Loop,
                    8, player.Loop, command: KeyCmd.Repeat)
            ];
    }

    private List<Item> Tools(MediaPlayer player)
    {
        var video = player.HasVideo;
        var rate = player.Rate;
        var items = new List<Item>
        {
            new("speed", 52, 0, (context, theme, area) =>
            {
                if (OpenMenu == PopupKind.Speed)
                    context.DrawRectangle(Lit, null, area, 5, 5);
                else if (_hoverId == "speed")
                    context.DrawRectangle(Hovered, null, area, 5, 5);
                var changed = Math.Abs(rate - 1) > 1e-6;
                var text = Format(string.Create(CultureInfo.InvariantCulture, $"{rate:0.##}×"), 13.5,
                    changed ? theme.AccentBrush : theme.Ink, true);
                TextAt(context, text, area.Center.X - text.Width / 2, area.Center.Y);
                _hits.Add(new Hit("speed", area, () => OpenPopup(PopupKind.Speed, area.Right), "Playback speed"));
            })
        };

        if (video)
        {
            var shown = player.ShowSubtitles && player.Subtitles is not null;
            items.Add(PopupButton("subtitles", "subtitles", "Audio and subtitles", PopupKind.Tracks, 0, shown));
        }

        items.Add(PopupButton("audio", "audio", video ? "Audio track" : "Audio", PopupKind.Tracks, video ? 7 : 0));
        if (video)
            items.Add(PopupButton("picture", "picture", "Picture shape", PopupKind.Picture, 6,
                command: KeyCmd.AspectRatio));
        items.Add(PopupButton("more", "more", "More", PopupKind.More, 0));
        items.Add(Button("exit", "exit", "Leave full screen", () => Host?.ExitFullScreen(),
            command: KeyCmd.FullScreen));

        return items;
    }

    private Item PopupButton(string id, string icon, string tip, PopupKind kind, int rank, bool lit = false,
        string? command = null)
    {
        return new Item(id, ButtonSize, rank,
            (context, theme, area) =>
            {
                Button(id, icon, tip, () => OpenPopup(kind, area.Right), lit: lit, open: OpenMenu == kind,
                    command: command).Draw(context, theme, area);
            });
    }

    private static double WidthOf(List<Item> items)
    {
        return items.Count == 0 ? 0 : items.Sum(i => i.Width) + ButtonGap * (items.Count - 1);
    }

    /// <summary>Leaves out the least needed parts of the groups until they fit in <paramref name="room" /> side by side.</summary>
    private static void Fit(double room, double groupGap, params List<Item>[] groups)
    {
        double Needed()
        {
            return groups.Sum(WidthOf) + groupGap * Math.Max(0, groups.Count(g => g.Count > 0) - 1);
        }

        while (Needed() > room)
        {
            var rank = groups.SelectMany(g => g).Select(i => i.Rank).DefaultIfEmpty(0).Max();

            if (rank == 0)
                return;
            foreach (var group in groups)
                group.RemoveAll(i => i.Rank == rank);
        }
    }

    private static void DrawRow(DrawingContext context, Theme theme, List<Item> items, double x, double centreY)
    {
        foreach (var item in items)
        {
            var height = Math.Max(ButtonSize, item.Id == "playpause" ? item.Width : ButtonSize);
            item.Draw(context, theme, new Rect(x, centreY - height / 2, item.Width, height));
            x += item.Width + ButtonGap;
        }
    }

    /// <summary>Sound on the left, transport in the middle (or as near to it as the sides leave), tools on the right.</summary>
    private void DrawControlRow(DrawingContext context, Theme theme, MediaPlayer player, double left, double right,
        double centreY, double sliderWidth)
    {
        var sound = Sound(player, sliderWidth);
        var start = sound.Concat(Modes(player)).ToList();
        var middle = Transport(player, false);
        var end = Tools(player);
        const double groupGap = 14;
        Fit(right - left, groupGap, start, middle, end);

        DrawRow(context, theme, start, left, centreY);
        DrawRow(context, theme, end, right - WidthOf(end), centreY);
        var width = WidthOf(middle);
        var lowest = left + (start.Count > 0 ? WidthOf(start) + groupGap : 0);
        var highest = right - WidthOf(end) - groupGap - width;
        var play = middle.FindIndex(i => i.Id == "playpause");
        // The play button itself sits in the middle of the screen when there is room.
        var wanted = (left + right) / 2 - (middle.Take(play).Sum(i => i.Width + ButtonGap) + PlaySize / 2);
        DrawRow(context, theme, middle, Math.Max(lowest, Math.Min(wanted, highest)), centreY);
    }

    // ---- The seek bar --------------------------------------------------------------------------------------------------

    /// <summary>
    ///     Elapsed time, the bar and the time left (or the total) in one row centred on <paramref name="centreY" />, the
    ///     details under it.
    /// </summary>
    private void DrawSeekRow(DrawingContext context, Theme theme, MediaPlayer player, Facts facts, double left,
        double right, double centreY, bool under)
    {
        // The widest the times can be, so the bar does not move as the digits change.
        var sample = player.Duration >= 3600 ? "−0:00:00" : "−00:00";
        var timeWidth = Format(sample, 15.5, theme.Ink, true).Width + 2;
        var elapsed = Format(facts.Elapsed, 15.5, theme.Ink, true);
        TextAt(context, elapsed, left, centreY);
        var remaining = Format(facts.TimeLeft, 15.5, theme.Ink, true);
        var remainingArea = new Rect(right - timeWidth, centreY - 14, timeWidth, 28);
        if (_hoverId == "time")
            context.DrawRectangle(Hovered, null, remainingArea.Inflate(new Thickness(4, 0)), 5, 5);
        TextAt(context, remaining, right - remaining.Width, centreY);
        if (player.Duration > 0 && Host is { } host)
            _hits.Add(new Hit("time", remainingArea, () =>
                {
                    host.Settings.FullScreenShowRemaining = !host.Settings.FullScreenShowRemaining;
                    host.SaveSettings();
                },
                host.Settings.FullScreenShowRemaining
                    ? "Time left. Click for the total"
                    : "Total time. Click for the time left"));

        var rail = new Rect(left + timeWidth + 10, centreY - 2.5, Math.Max(20, right - left - 2 * (timeWidth + 10)), 5);
        _seek = new Rect(rail.X, centreY - 9, rail.Width, 18);
        DrawRail(context, theme, player, rail);

        if (!under)
            return;
        var below = centreY + 18;
        var total = facts.Total is null ? null : Format(facts.Total, 12, theme.Dim);
        if (total is not null)
            TextAt(context, total, right - total.Width, below);
        if (facts.Chapter is not null)
            TextAt(context, Format(facts.Chapter, 12, theme.Dim, maxWidth: right - left - (total?.Width ?? 0) - 24),
                left, below);
    }

    private void DrawRail(DrawingContext context, Theme theme, MediaPlayer player, Rect rail)
    {
        context.DrawRectangle(Rail, null, rail, 2.5, 2.5);
        var duration = player.Duration;

        if (duration <= 0)
            return;

        double At(double seconds)
        {
            return rail.X + rail.Width * Math.Clamp(seconds / duration, 0, 1);
        }

        var knob = At(player.CurrentPosition);
        context.DrawRectangle(theme.AccentBrush, null, new Rect(rail.X, rail.Y, knob - rail.X, rail.Height), 2.5, 2.5);

        // The A-B section: filled once both ends are set, a single post while only A is.
        if (player.LoopStart is { } a)
        {
            var b = player.LoopEnd;
            if (b is { } end)
                context.FillRectangle(RangeInk, new Rect(At(a), rail.Y - 2, At(end) - At(a), rail.Height + 4));
            context.FillRectangle(MarkerInk, new Rect(At(a) - 1, rail.Y - 3, 2, rail.Height + 6));
            if (b is { } close)
                context.FillRectangle(MarkerInk, new Rect(At(close) - 1, rail.Y - 3, 2, rail.Height + 6));
        }

        // Chapters cut the bar; a bar crowded with them (an audiobook) would be all cuts.
        var chapters = player.Chapters;
        if (chapters.Count > 1 && rail.Width / chapters.Count >= 6)
            foreach (var chapter in chapters)
                if (chapter.Start.TotalSeconds > 0.5 && chapter.Start.TotalSeconds < duration - 0.5)
                    context.FillRectangle(Gap,
                        new Rect(At(chapter.Start.TotalSeconds) - 1.25, rail.Y - 0.5, 2.5, rail.Height + 1));

        foreach (var marker in player.CurrentMarkers)
            context.FillRectangle(MarkerInk, new Rect(At(marker.Seconds) - 1.5, rail.Y - 7, 3, 6));

        var held = _dragging == "seek" || (_pointer is { } p && _seek.Inflate(new Thickness(2, 4)).Contains(p));
        context.DrawEllipse(theme.AccentBrush, Stroke(theme.Ink, 3), new Point(knob, rail.Center.Y), held ? 8 : 6.5,
            held ? 8 : 6.5);
    }

    private void DrawThinLine(DrawingContext context, Size area, MediaPlayer player)
    {
        var theme = Host?.Settings.ModernFullScreenBar == false ? Theme.Classic : Theme.Modern;
        context.FillRectangle(Rail, new Rect(0, area.Height - 3, area.Width, 3));
        context.FillRectangle(theme.AccentBrush,
            new Rect(0, area.Height - 3, area.Width * Math.Clamp(player.CurrentPosition / player.Duration, 0, 1), 3));
    }

    // ---- The title and the clock ---------------------------------------------------------------------------------------

    /// <summary>The title and its labels on the left, the clock and the ending time on the right.</summary>
    private void DrawTitleStrip(DrawingContext context, Theme theme, Size area, Facts facts)
    {
        const double height = 108;
        var strip = new Rect(0, 0, area.Width, height);
        Shading(context, theme, strip, true);
        _regions.Add(new Rect(0, 0, area.Width, 76));
        _topInset = 76;

        var clock = Format(Now().ToString("HH:mm", CultureInfo.InvariantCulture), 19, theme.Ink, true);
        var ends = facts.Ends is null ? null : Format(facts.Ends, 12.5, theme.Dim);
        var clockWidth = Math.Max(clock.Width, ends?.Width ?? 0);
        TextAt(context, clock, area.Width - Edge - clock.Width, 28);
        if (ends is not null)
            TextAt(context, ends, area.Width - Edge - ends.Width, 53);

        var room = area.Width - 2 * Edge - clockWidth - 24;
        TextAt(context, Format(facts.Title, 21, theme.Ink, true, room), Edge, 28);
        DrawChips(context, theme, facts.Chips, Edge, 55, room);
    }

    /// <summary>The labels in a row; the state labels come first in line for the room, so what is switched on always shows.</summary>
    private static void DrawChips(DrawingContext context, Theme theme, IReadOnlyList<Chip> chips, double x,
        double centreY, double room)
    {
        var texts = chips.Select(c => (Chip: c, Text: Format(c.Text, 11.5, c.State ? theme.AccentBrush : theme.Ink)))
            .ToList();
        var left = room;
        var fits = new HashSet<Chip>(ReferenceEqualityComparer.Instance);

        foreach (var (chip, text) in texts.OrderByDescending(t => t.Chip.State))
        {
            var width = text.Width + 14 + 6;

            if (width - 6 > left)
                continue;
            fits.Add(chip);
            left -= width;
        }

        foreach (var (chip, text) in texts)
        {
            if (!fits.Contains(chip))
                continue;
            var box = new Rect(x, centreY - 10, text.Width + 14, 20);
            context.DrawRectangle(ChipBack, Stroke(chip.State ? theme.AccentBrush : theme.Edge), box, 3, 3);
            TextAt(context, text, x + 7, centreY);
            x += box.Width + 6;
        }
    }

    // ---- The layouts ----------------------------------------------------------------------------------------------------

    private void DrawCinema(DrawingContext context, Theme theme, Size area, MediaPlayer player, Facts facts)
    {
        DrawTitleStrip(context, theme, area, facts);
        const double covered = 124;
        Shading(context, theme, new Rect(0, area.Height - 176, area.Width, 176), false);
        _regions.Add(new Rect(0, area.Height - covered, area.Width, covered));
        _bottomInset = covered;

        DrawSeekRow(context, theme, player, facts, Edge, area.Width - Edge, area.Height - 96, true);
        DrawControlRow(context, theme, player, Edge - 6, area.Width - Edge + 6, area.Height - 38, 112);
    }

    private void DrawPanel(DrawingContext context, Theme theme, Size area, MediaPlayer player, Facts facts)
    {
        DrawTitleStrip(context, theme, area, facts);
        const double height = 124, bottom = 22;
        var width = Math.Min(860, area.Width - 24);
        var panel = new Rect((area.Width - width) / 2, area.Height - height - bottom, width, height);
        Box(context, theme, panel, 11);
        _regions.Add(panel);
        _bottomInset = height + bottom;

        DrawControlRow(context, theme, player, panel.X + 12, panel.Right - 12, panel.Y + 35, 84);
        DrawSeekRow(context, theme, player, facts, panel.X + 18, panel.Right - 18, panel.Y + 82, true);
    }

    private void DrawBar(DrawingContext context, Theme theme, Size area, MediaPlayer player, Facts facts)
    {
        const double height = 94;
        var bar = new Rect(0, area.Height - height, area.Width, height);
        context.FillRectangle(theme.Surface, bar);
        context.DrawLine(Stroke(theme.Edge), bar.TopLeft, bar.TopRight);
        _regions.Add(bar);
        _topInset = 0;
        _bottomInset = height;

        DrawSeekRow(context, theme, player, facts, 16, area.Width - 16, bar.Y + 22, false);

        var centre = bar.Y + 63;
        var start = Transport(player, true).Concat(Sound(player, 100)).Concat(Modes(player)).ToList();
        var end = Tools(player);
        // The title keeps some room: buttons go before it does.
        var infoRoom = area.Width >= 900 ? 230.0 : 0;
        Fit(area.Width - 20 - infoRoom, 14, start, end);
        DrawRow(context, theme, start, 10, centre);
        DrawRow(context, theme, end, area.Width - 10 - WidthOf(end), centre);

        var x = 10 + WidthOf(start) + 16;
        var room = area.Width - 10 - WidthOf(end) - 16 - x;

        if (room < 90)
            return;
        TextAt(context, Format(facts.Title, 14, theme.Ink, true, room), x, centre - 10);
        var details = facts.Chips.Where(c => c.State).Concat(facts.Chips.Where(c => !c.State)).Select(c => c.Text)
            .Prepend(facts.Ends).Prepend(facts.Chapter).OfType<string>();
        TextAt(context, Format(string.Join(" · ", details), 12, theme.Dim, maxWidth: room), x, centre + 10);
    }

    // ---- Tooltips --------------------------------------------------------------------------------------------------------

    private void DrawToolTip(DrawingContext context, Theme theme, Size area, DateTime now)
    {
        if (_hoverId is null || OpenMenu != PopupKind.None || _dragging is not null || now - _hoverSince < TipAfter)
            return;
        var hit = _hits.LastOrDefault(h => h.Id == _hoverId);

        if (hit.Tip is not { Length: > 0 } tip)
            return;
        var text = Format(tip, 12.5, theme.Ink, maxWidth: Math.Min(460, area.Width - 24));
        var width = text.Width + 18;
        var x = Math.Clamp(hit.Area.Center.X - width / 2, 6, Math.Max(6, area.Width - width - 6));
        var y = hit.Area.Y - 34;
        if (y < 6)
            y = hit.Area.Bottom + 8;
        var box = new Rect(x, y, width, 26);
        Box(context, theme, box, 5);
        TextAt(context, text, x + 9, box.Center.Y);
    }

    // ---- What there is to say ----------------------------------------------------------------------------------------

    private sealed record Chip(string Text, bool State);

    /// <summary>The words of one frame.</summary>
    private sealed record Facts(
        string Title,
        IReadOnlyList<Chip> Chips,
        string? Ends,
        string? Chapter,
        string? Total,
        string TimeLeft,
        string Elapsed);

    // ---- Buttons ------------------------------------------------------------------------------------------------------

    /// <summary>
    ///     A part of the control row. <see cref="Rank" /> says how soon it is left out when the row is too narrow (the highest
    ///     goes first; 0 always stays).
    /// </summary>
    private sealed record Item(string Id, double Width, int Rank, Action<DrawingContext, Theme, Rect> Draw);

}