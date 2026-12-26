// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: RelatedView.cs
// 
// ====================================================

using Avalonia.Controls;
using Pardeh.Core.Duplicates;
using Pardeh.UI.CleanupViews;

namespace Pardeh.UI.DuplicateViews;

/// <summary>What the "Copies and similar" screen of one song works with.</summary>
internal sealed record RelatedContext(DuplicateScanner Scanner, string Source)
{

    public Func<DuplicateReport?> Report { get; init; } = () => null;

    public SongActions Actions { get; init; } = new();

    /// <summary>Opens the song's group of copies.</summary>
    public Func<DuplicateGroup, Task> Manage { get; init; } = _ => Task.CompletedTask;

}

/// <summary>
///     The copies of a song, other versions of it, and songs with close names, each saying why it is there. It reads only
///     what
///     the duplicate check has read before, so it opens at once; when the check is unfinished it says so.
/// </summary>
internal sealed class RelatedView : UserControl
{

    private readonly Button _check;

    private readonly Action _close;

    private readonly StackPanel _content = new() { Spacing = 8 };

    private readonly RelatedContext _context;

    private readonly CleanupInk _ink;

    private string? _filled;

    public RelatedView(CleanupInk ink, RelatedContext context, Action close)
    {
        _ink = ink;
        _context = context;
        _close = close;
        _check = ink.Button("Check the library", () => _ = context.Scanner.Start());
        var closeButton = ink.Cancels(ink.Button("Close", close));
        var buttons = DuplicateText.Buttons(_check, closeButton);
        var page = new Grid
        {
            RowDefinitions = new RowDefinitions("*,Auto"), RowSpacing = 8,
            Children = { ink.Scroller(_content), buttons }
        };
        Grid.SetRow(buttons, 1);
        Content = page;
        Fill();
    }

    public void Fill()
    {
        var progress = _context.Scanner.Progress;
        var report = _context.Report();
        var song = report?.CopyOf(_context.Source);
        var related = song is null || report is null
            ? []
            : DuplicateFinder.Related(song, report.Copies, report.Groups, _context.Scanner.Store);
        var state = progress.State switch
        {
            DuplicateScanState.Running =>
                $"Checking: {progress.Stage.ToLowerInvariant()}, {progress.Done:N0} of {progress.Total:N0}. This list may grow.",
            DuplicateScanState.Paused =>
                $"Paused: {progress.Stage.ToLowerInvariant()}, {progress.Done:N0} of {progress.Total:N0}. Resume to continue.",
            _ => report is null
                ? "Looking at what is known..."
                : report.NotRead > 0
                    ? $"The check is unfinished: {DuplicateText.Count(report.NotRead, "song has", "songs have")} not been read, so this list may be missing some."
                    : string.Empty
        };
        _check.IsVisible = progress.State == DuplicateScanState.Paused
            || (!progress.IsActive && (report is null || report.NotRead > 0));
        _check.Content = progress.State == DuplicateScanState.Paused ? "Resume check" : "Check the library";

        // Include progress in the signature: the status card should advance without rebuilding the whole page.
        var signature = state + "|" + progress.Done + "|" + progress.Total + "|" + song?.Source + "|"
                        + string.Join(';', related.Select(r => r.Copy.Source + r.List + r.Reason));

        if (signature == _filled)
            return;
        _filled = signature;
        _content.Children.Clear();

        if (progress.IsActive)
        {
            var status = new StackPanel { Spacing = 6 };
            status.Children.Add(_ink.Label("LIBRARY CHECK", 11, true, _ink.Sub));
            status.Children.Add(_ink.Label(state, 13, true));
            status.Children.Add(new ProgressBar
            {
                Minimum = 0, Maximum = Math.Max(1, progress.Total),
                Value = Math.Clamp(progress.Done, 0, Math.Max(1, progress.Total)),
                IsIndeterminate = progress.Total <= 0, Height = 7
            });
            status.Children.Add(_ink.Label(progress.Total > 0
                ? $"{progress.Done:N0} of {progress.Total:N0} tracks analysed"
                : "Preparing the library scan...", 11, colour: _ink.Sub));
            _content.Children.Add(_ink.Boxed(status));
        }
        else if (state.Length > 0)
        {
            _content.Children.Add(_ink.Boxed(new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    _ink.Label("LIBRARY STATUS", 11, true, _ink.Sub),
                    _ink.Label(state, 13)
                }
            }));
        }

        if (song is null)
        {
            var waiting = new StackPanel
            {
                Spacing = 6,
                Children =
                {
                    _ink.Label("CURRENT TRACK", 11, true, _ink.Sub),
                    _ink.Label(System.IO.Path.GetFileName(_context.Source), 15, true),
                    _ink.Label("This track has not been analysed yet. Its copies and similar recordings will appear here after the check reaches it.",
                        12, colour: _ink.Sub)
                }
            };
            _content.Children.Add(_ink.Boxed(waiting));

            return;
        }

        _content.Children.Add(_ink.Boxed(new StackPanel
        {
            Spacing = 4,
            Children =
            {
                _ink.Label("CURRENT TRACK", 11, true, _ink.Sub),
                _ink.Label(DuplicateText.Song(song), 15, true),
                _ink.Label(song.Facts.FileName + DuplicateText.Dot + DuplicateText.Facts(song), 12, colour: _ink.Sub)
            }
        }));
        if (related.Count == 0)
        {
            _content.Children.Add(_ink.Boxed(new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    _ink.Label("NO RELATED TRACKS FOUND", 12, true),
                    _ink.Label(progress.IsActive
                        ? "No matches have been found for this track yet. Results may still appear as the check continues."
                        : "No copies, other versions or similar songs were found.", 12, colour: _ink.Sub)
                }
            }));

            return;
        }

        Section(RelatedList.Copies, "Copies", related);
        if (report!.Groups.FirstOrDefault(g => g.Copies.Any(c => c.Source == song.Source)) is { } group)
            _content.Children.Add(_ink.Button("Manage these duplicates...", () =>
            {
                _close();
                _ = _context.Manage(group);
            }));

        Section(RelatedList.OtherVersions, "Other versions", related);
        Section(RelatedList.Similar, "Similar", related);
    }

    private void Section(RelatedList list, string heading, IReadOnlyList<RelatedSong> related)
    {
        var rows = related.Where(r => r.List == list).ToList();

        if (rows.Count == 0)
            return;
        _content.Children.Add(_ink.Label($"{heading} ({rows.Count})", 14, true));

        foreach (var row in rows.Take(100))
        {
            var details = DuplicateText.Details(_ink, row.Copy, tags: false);
            details.Children.Insert(1, _ink.Label(row.Reason, 12));
            var buttons = _context.Actions.For(_ink, row.Copy, _close).ToList();
            if (list != RelatedList.Copies)
                buttons.Add(_ink.Button("Not related", () =>
                {
                    if (_context.Report()?.CopyOf(_context.Source) is { } self)
                        _context.Scanner.Store.Unrelate(self, row.Copy);
                    Fill();
                }));

            _content.Children.Add(_ink.Boxed(new StackPanel
                { Spacing = 4, Children = { details, DuplicateText.Buttons([.. buttons]) } }));
        }

        if (rows.Count > 100)
            _content.Children.Add(_ink.Label($"and {rows.Count - 100} more.", 12, colour: _ink.Sub));
    }

}