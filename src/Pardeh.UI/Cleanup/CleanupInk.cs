// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: CleanupInk.cs
// 
// ====================================================

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Pardeh.Core.Cleanup;

namespace Pardeh.UI.CleanupViews;

/// <summary>The colours and shape of the cleanup screens: a light desktop dialog, or a dark full screen on a phone.</summary>
internal sealed record CleanupInk(IBrush Text, IBrush Sub, IBrush Line, IBrush Bad, IBrush Card, bool Narrow)
{

    private static ComboBox? _openList;

    private static long? _listClosedAt;

    public static CleanupInk Desktop { get; } = new(Brushes.Black, Brush("#4A4F5C"), Brush("#C9CEDA"), Brush("#8B0000"),
        Brush("#FFFFFF"), false);

    public static CleanupInk Phone { get; } = new(Brushes.White, Brush("#B8BFD0"), Brush("#3D4455"), Brush("#FF9C9C"),
        Brush("#262B38"), true);

    private static IBrush Brush(string hex)
    {
        return new SolidColorBrush(Color.Parse(hex));
    }

    public TextBlock Label(string text, double size = 13, bool bold = false, IBrush? colour = null, bool wrap = true)
    {
        return new TextBlock
        {
            Text = text, FontSize = size, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal,
            Foreground = colour ?? Text,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    /// <summary>Lets Escape press a desktop dialog's Cancel button.</summary>
    /// <remarks>
    ///     Not on a phone: Android's Back arrives as the Escape key and then as Back, so it would press this and close the
    ///     screen
    ///     under it too.
    /// </remarks>
    public Button Cancels(Button button)
    {
        button.IsCancel = !Narrow;

        return button;
    }

    public Button Button(string text, Action click, bool primary = false)
    {
        var button = new Button
        {
            Content = text, MinWidth = Narrow ? 0 : 84, MinHeight = Narrow ? (primary ? 48 : 42) : 26, IsDefault = primary && !Narrow,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(Narrow ? 12 : 8, Narrow ? 8 : 4)
        };
        if (primary)
        {
            // A clear, accessible accent for the action that commits the selected changes.
            button.Background = Brush("#0F766E");
            button.Foreground = Brushes.White;
            button.BorderBrush = Brush("#0F766E");
            button.BorderThickness = new Thickness(1);
        }
        button.Click += (_, _) => click();

        return button;
    }

    /// <summary>A drop-down list that the phone's Back key closes by itself.</summary>
    public ComboBox Combo()
    {
        var box = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, MinHeight = Narrow ? 42 : 24 };

        if (Narrow)
        {
            // Long entries wrap; touch needs no scroll bar.
            ScrollViewer.SetVerticalScrollBarVisibility(box, ScrollBarVisibility.Hidden);
            ScrollViewer.SetHorizontalScrollBarVisibility(box, ScrollBarVisibility.Disabled);
            box.ItemTemplate = new FuncDataTemplate<string>((text, _) =>
                new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
        }

        box.DropDownOpened += (_, _) => _openList = box;
        box.DropDownClosed += (_, _) =>
        {
            _openList = null;
            _listClosedAt = Environment.TickCount64;
        };

        return box;
    }

    /// <summary>
    ///     For the Back key: closes an open list, or says that this very press just did (Android sends Escape, which closes
    ///     it,
    ///     before Back).
    /// </summary>
    public static bool BackClosedList()
    {
        var open = _openList is { IsDropDownOpen: true };
        if (open)
            _openList!.IsDropDownOpen = false;
        var just = OperatingSystem.IsAndroid() && _listClosedAt is { } at && Environment.TickCount64 - at < 400;
        _openList = null;
        _listClosedAt = null;

        return open || just;
    }

    public CheckBox Tick(string text, bool on)
    {
        var box = new CheckBox
            { IsChecked = on, VerticalAlignment = VerticalAlignment.Center, MinHeight = Narrow ? 40 : 0 };
        if (text.Length > 0)
            box.Content = Label(text);

        return box;
    }

    public Border Boxed(Control child)
    {
        return new Border
        {
            Background = Card, BorderBrush = Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Narrow ? 10 : 3),
            Padding = new Thickness(Narrow ? 8 : 8), Child = child
        };
    }

    public ScrollViewer Scroller(Control content)
    {
        return new ScrollViewer
        {
            Content = content,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Narrow
                ? ScrollBarVisibility.Hidden
                : ScrollBarVisibility.Auto
        };
    }

    public static string FieldName(CleanupSuggestion suggestion)
    {
        return suggestion.Field switch
        {
            CleanupField.Title => "Title",
            CleanupField.Artists => "Artist",
            CleanupField.AlbumArtists => "Album artist",
            CleanupField.Album => "Album",
            CleanupField.Genres => "Genre",
            CleanupField.Composers => "Composer",
            CleanupField.Comment => "Comment",
            CleanupField.Copyright => "Copyright",
            CleanupField.Cover => "Cover",
            CleanupField.Year => "Year",
            CleanupField.Track => "Track number",
            _ => TextName(suggestion.TextId ?? string.Empty)
        };
    }

    /// <summary>A readable name for an extra text field ("id3v2:TPUB" is "Publisher").</summary>
    public static string TextName(string id)
    {
        var parts = id.Split(':');
        var field = parts.Length > 1 ? parts[1] : id;

        return field switch
        {
            "TPUB" or "WM/Publisher" or "©pub" or "ORGANIZATION" or "PUBLISHER" => "Publisher",
            "TENC" or "WM/EncodedBy" or "©enc" or "ENCODEDBY" or "ENCODED-BY" => "Encoded by",
            "TSSE" or "WM/ToolName" or "©too" or "ENCODER" => "Encoder",
            "TOPE" => "Original artist",
            "TEXT" => "Lyricist",
            "WOAR" or "WM/AuthorURL" => "Artist web page",
            "WOAF" => "Track web page",
            "WPUB" => "Publisher web page",
            "WCOM" => "Shop address",
            "WXXX" => "Web address",
            "COMM" => "Another comment",
            "TXXX" => parts.Length > 2 && parts[2].Length > 0 ? parts[2] : "Custom text",
            "desc" or "ldes" => "Description",
            _ => field
        };
    }

    public static string Why(CleanupReason reason)
    {
        return reason switch
        {
            CleanupReason.Junk => "Website text",
            CleanupReason.FromFileName => "From the file name",
            CleanupReason.BrokenText => "Repaired text: check it reads right",
            CleanupReason.Repeated => "The same words are on songs of unrelated artists",
            CleanupReason.Online => "From MusicBrainz",
            _ => "The same picture is on songs of unrelated artists"
        };
    }

    public static string Shown(string value)
    {
        return value.Length == 0 ? "(empty)" : value.Replace('\u001f', ' ');
    }

}