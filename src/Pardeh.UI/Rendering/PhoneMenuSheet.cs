// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: PhoneMenuSheet.cs
// 
// ====================================================

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Pardeh.Skinning.Runtime.Menus;

namespace Pardeh.UI.Rendering;

/// <summary>
///     A menu on a phone: a sheet from the bottom with rows big enough to tap. A submenu is a second page of the same
///     sheet, with a way back; a flyout beside a menu does not fit a narrow screen. A tap outside closes it.
/// </summary>
internal sealed class PhoneMenuSheet : UserControl
{

    private readonly Border _back;

    private readonly Action _closed;

    private readonly List<(string Title, IReadOnlyList<MenuEntry> Rows)> _pages = [];

    private readonly Border _panel;

    private readonly StackPanel _rows = new();

    private readonly ScrollViewer _scroll;

    private readonly MobileTheme _t;

    private readonly TextBlock _title = new()
    {
        FontSize = 15, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center
    };

    public PhoneMenuSheet(MobileTheme theme, string title, IReadOnlyList<MenuEntry> rows, Action closed)
    {
        _t = theme;
        _closed = closed;
        var ink = new SolidColorBrush(theme.Dark ? Colors.White : Color.Parse("#16181D"));
        _title.Foreground = ink;
        _back = Tappable(
            new TextBlock
            {
                Text = "‹", FontSize = 26, Foreground = ink, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }, () => GoBack());
        _back.Width = 48;

        var head = new DockPanel { Height = 48 };
        DockPanel.SetDock(_back, Dock.Left);
        head.Children.AddRange([_back, new Border { Padding = new Thickness(16, 0), Child = _title }]);
        DockPanel.SetDock(head, Dock.Top);
        // No scrollbar: the rows are dragged, and a bar would lie over their chevrons.
        _scroll = new ScrollViewer
        {
            Content = _rows,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden
        };
        _panel = new Border
        {
            Background = new SolidColorBrush(theme.Card),
            CornerRadius = new CornerRadius(14, 14, 0, 0),
            VerticalAlignment = VerticalAlignment.Bottom,
            Child = new DockPanel { Children = { head, _scroll } }
        };
        _panel.PointerPressed += (_, e) => e.Handled = true; // a press on the sheet is not a press outside it
        var shade = new Grid { Background = new SolidColorBrush(Color.FromArgb(0x80, 0, 0, 0)), Children = { _panel } };
        shade.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            Close();
        };
        Content = shade;

        _pages.Add((title, rows));
        Render();
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // Leaves a strip above to tap, and to show what the menu is over.
        _panel.MaxHeight = Math.Max(120, finalSize.Height - 56);

        return base.ArrangeOverride(finalSize);
    }

    /// <summary>Back: the page before, or closed.</summary>
    public void GoBack()
    {
        if (_pages.Count <= 1)
        {
            Close();

            return;
        }

        _pages.RemoveAt(_pages.Count - 1);
        Render();
    }

    private void Close()
    {
        _closed();
    }

    private void Render()
    {
        var (title, rows) = _pages[^1];
        _title.Text = title;
        _back.IsVisible = _pages.Count > 1;
        _rows.Children.Clear();
        foreach (var row in rows)
            _rows.Children.Add(row.Kind == MenuEntryKind.Separator ? Line() : Row(row));
        _scroll.Offset = default;
    }

    private Control Line()
    {
        return new Border
        {
            Height = 1, Margin = new Thickness(16, 4),
            Background = new SolidColorBrush(Color.FromArgb(0x33, 128, 128, 128))
        };
    }

    private Border Row(MenuEntry entry)
    {
        var ink = new SolidColorBrush(_t.Dark ? Colors.White : Color.Parse("#16181D"))
            { Opacity = entry.Enabled ? 1 : 0.4 };
        var mark = new TextBlock
        {
            Text = !entry.Checked ? string.Empty : entry.Kind == MenuEntryKind.Radio ? "●" : "✓",
            Foreground = new SolidColorBrush(_t.Accent),
            FontSize = entry.Kind == MenuEntryKind.Radio ? 11 : 15,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var text = new TextBlock
        {
            Text = entry.Text, Foreground = ink, FontSize = 15, TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6)
        };
        if (entry.IsDefault)
            text.FontWeight = FontWeight.Bold;
        var chevron = new TextBlock
        {
            Text = entry.Kind == MenuEntryKind.Submenu ? "›" : string.Empty, Foreground = ink, FontSize = 20,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        var grid = new Grid
            { ColumnDefinitions = new ColumnDefinitions("44,*,40"), Children = { mark, text, chevron } };
        Grid.SetColumn(text, 1);
        Grid.SetColumn(chevron, 2);

        return Tappable(grid, () => Choose(entry));
    }

    private void Choose(MenuEntry entry)
    {
        if (!entry.Enabled)
            return;

        if (entry.Kind == MenuEntryKind.Submenu)
        {
            _pages.Add((entry.Text, entry.Children));
            Render();

            return;
        }

        // Closed first: the action may open a sheet of its own.
        Close();
        entry.Run?.Invoke();
    }

    private static Border Tappable(Control content, Action tap)
    {
        var border = new Border { MinHeight = 48, Background = Brushes.Transparent, Child = content };
        // Tapped, not pressed: a drag over the rows scrolls them.
        border.Tapped += (_, e) =>
        {
            e.Handled = true;
            tap();
        };

        return border;
    }

}