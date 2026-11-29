using System.Collections.Concurrent;
using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Pardeh.UI.Rendering;

/// <summary>
/// Laid-out texts, brushes and fonts kept between frames. Laying out a text shapes it into glyphs, and doing that again
/// for every label and every row of a list on every frame was most of what drawing a frame allocated.
/// </summary>
/// <remarks>
/// A layout handed out here is drawn and measured, and never changed afterwards: everything that changes how it looks is
/// part of what it is asked for by.
/// </remarks>
internal static class TextCache
{
    /// <summary>
    /// Layouts are kept in two generations: when the newer one is full it becomes the older, and what is still being drawn
    /// moves back. So what is on screen stays, and what has scrolled away or changed goes, without keeping a list of use.
    /// </summary>
    private const int Generation = 400;

    private readonly record struct Key(
        string Text, Typeface Typeface, double Size, uint Color, double MaxWidth, int MaxLines, bool Ellipsis, TextAlignment Alignment, bool Underline);

    private sealed class Layouts
    {
        public Dictionary<Key, FormattedText> Newer = [];
        public Dictionary<Key, FormattedText> Older = [];
        public CultureInfo Culture = CultureInfo.CurrentUICulture;
    }

    // One set per thread: drawing is on the UI thread, and a layout must not be shared with another.
    [ThreadStatic]
    private static Layouts? _layouts;

    private static readonly ConcurrentDictionary<uint, ImmutableSolidColorBrush> Brushes = new();

    private static readonly ConcurrentDictionary<(string Family, FontStyle Style, FontWeight Weight), Typeface> Typefaces = new();

    /// <summary>A brush of one colour. It belongs to no thread, so it can be kept and shared.</summary>
    public static ImmutableSolidColorBrush Paint(Color color)
    {
        if (Brushes.Count > 2000)
            Brushes.Clear(); // a colour that fades goes through many values
        return Brushes.GetOrAdd(color.ToUInt32(), static value => new ImmutableSolidColorBrush(Avalonia.Media.Color.FromUInt32(value)));
    }

    /// <summary>The typeface for a family list such as "Tahoma, Arial", parsed once.</summary>
    public static Typeface Face(string family, FontStyle style, FontWeight weight) =>
        Typefaces.GetOrAdd((family, style, weight), static key => new Typeface(FontFamily.Parse(key.Family), key.Style, key.Weight));

    /// <summary>The layout of <paramref name="text"/>, left to right.</summary>
    /// <param name="maxWidth">The width to wrap or cut at; 0 for no limit.</param>
    /// <param name="maxLines">The most lines; 0 for no limit.</param>
    /// <param name="ellipsis">Cut with an ellipsis what does not fit.</param>
    public static FormattedText Get(string text, Typeface typeface, double size, Color color, double maxWidth = 0, int maxLines = 0,
        bool ellipsis = false, TextAlignment alignment = TextAlignment.Left, bool underline = false)
    {
        var layouts = _layouts ??= new Layouts();
        if (!ReferenceEquals(layouts.Culture, CultureInfo.CurrentUICulture))
        {
            layouts.Culture = CultureInfo.CurrentUICulture;
            layouts.Newer.Clear();
            layouts.Older.Clear();
        }

        var key = new Key(text, typeface, size, color.ToUInt32(), maxWidth, maxLines, ellipsis, alignment, underline);
        if (layouts.Newer.TryGetValue(key, out var found))
            return found;
        if (!layouts.Older.TryGetValue(key, out found))
        {
            found = new FormattedText(text, layouts.Culture, FlowDirection.LeftToRight, typeface, size, Paint(color));
            if (maxWidth > 0)
                found.MaxTextWidth = maxWidth;
            if (maxLines > 0)
                found.MaxLineCount = maxLines;
            if (ellipsis)
                found.Trimming = TextTrimming.CharacterEllipsis;
            if (maxWidth > 0)
                found.TextAlignment = alignment;
            if (underline)
                found.SetTextDecorations(TextDecorations.Underline);
        }

        if (layouts.Newer.Count >= Generation)
        {
            (layouts.Older, layouts.Newer) = (layouts.Newer, layouts.Older);
            layouts.Newer.Clear();
        }

        layouts.Newer[key] = found;
        return found;
    }

    /// <summary>One line, cut with an ellipsis at <paramref name="maxWidth"/>: a list row.</summary>
    public static FormattedText Line(string text, Typeface typeface, double size, Color color, double maxWidth) =>
        Get(text, typeface, size, color, Math.Max(1, maxWidth), maxLines: 1, ellipsis: true);
}
