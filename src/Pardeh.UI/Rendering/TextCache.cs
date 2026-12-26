// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: TextCache.cs
// 
// ====================================================

using System.Buffers;
using System.Collections.Concurrent;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;

namespace Pardeh.UI.Rendering;

/// <summary>A text laid out once, to be measured and drawn any number of times.</summary>
/// <remarks>
///     A <see cref="FormattedText" /> keeps only what was asked for: it breaks the text into lines and shapes them again
///     every
///     time it is drawn, which for one line of a list cost about thirty times the time and fifty times the memory of
///     drawing
///     lines already made. A <see cref="TextLayout" /> keeps its lines. The two draw the same pixels at the same size for
///     most
///     of what a player writes; where they do not (text with line breaks, several lines cut short, nothing at all) the
///     <see cref="FormattedText" /> is kept, so that nothing looks different.
/// </remarks>
internal sealed class CachedText
{

    private readonly FormattedText? _formatted;

    private readonly TextLayout? _layout;

    private readonly DrawingGroup? _recorded;

    internal CachedText(TextLayout layout, FlowDirection flow = FlowDirection.LeftToRight)
    {
        FlowDirection = flow;
        _layout = layout;
        Width = layout.Width;
        Height = layout.Height;
    }

    /// <param name="record">Keep what the formatted text draws, made once, and play that back.</param>
    internal CachedText(FormattedText formatted, bool record = false)
    {
        FlowDirection = formatted.FlowDirection;

        if (record)
        {
            _recorded = new DrawingGroup();
            using var recording = _recorded.Open();
            recording.DrawText(formatted, default);
        }
        else
        {
            _formatted = formatted;
        }

        Width = formatted.Width;
        Height = formatted.Height;
    }

    public FlowDirection FlowDirection { get; }

    public double Width { get; }

    public double Height { get; }

    /// <summary>Whether the lines are kept (for tests).</summary>
    internal bool KeepsItsLines => _formatted is null;

    public void Draw(DrawingContext context, Point origin)
    {
        if (_layout is not null)
            _layout.Draw(context, origin);
        else if (_recorded is not null)
            using (context.PushTransform(Matrix.CreateTranslation(origin.X, origin.Y)))
            {
                _recorded.Draw(context);
            }
        else
            context.DrawText(_formatted!, origin);
    }

}

internal static class CachedTextDrawing
{

    public static void DrawText(this DrawingContext context, CachedText text, Point origin)
    {
        text.Draw(context, origin);
    }

}

/// <summary>
///     Laid-out texts, brushes, pens and fonts kept between frames. Laying out a text shapes it into glyphs, and doing
///     that
///     again for every label and every row of a list on every frame was most of what drawing a frame cost.
/// </summary>
/// <remarks>
///     What is handed out here is drawn and measured, and never changed afterwards: everything that changes how it looks
///     is
///     part of what it is asked for by.
/// </remarks>
internal static class TextCache
{

    /// <summary>
    ///     Layouts are kept in two generations: when the newer one is full it becomes the older, and what is still being drawn
    ///     moves back. So what is on screen stays, and what has scrolled away or changed goes, without keeping a list of use.
    ///     A generation holds more than the busiest view writes in one frame (a full library page is about 250 different
    ///     texts).
    /// </summary>
    private const int Generation = 600;

    // One set per thread: drawing is on the UI thread, and a layout must not be shared with another.
    [ThreadStatic] private static Layouts? _layouts;

    private static readonly SearchValues<char> LineBreaks =
        SearchValues.Create((char)0x0A, (char)0x0B, (char)0x0C, (char)0x0D, (char)0x85, (char)0x2028, (char)0x2029);

    private static readonly ConcurrentDictionary<uint, ImmutableSolidColorBrush> Brushes = new();

    private static readonly
        ConcurrentDictionary<(IImmutableSolidColorBrush Brush, double Thickness, PenLineCap Cap, PenLineJoin Join),
            ImmutablePen> Pens = new();

    private static readonly ConcurrentDictionary<(string Family, FontStyle Style, FontWeight Weight), Typeface>
        Typefaces = new();

    /// <summary>A brush of one colour. It belongs to no thread, so it can be kept and shared.</summary>
    public static ImmutableSolidColorBrush Paint(Color color)
    {
        if (Brushes.Count > 2000)
            Brushes.Clear(); // a colour that fades goes through many values

        return Brushes.GetOrAdd(color.ToUInt32(),
            static value => new ImmutableSolidColorBrush(Color.FromUInt32(value)));
    }

    /// <summary>A pen of one colour, kept and shared like the brushes.</summary>
    public static ImmutablePen Pen(Color color, double thickness = 1, PenLineCap cap = PenLineCap.Flat,
        PenLineJoin join = PenLineJoin.Miter)
    {
        return Pen(Paint(color), thickness, cap, join);
    }

    /// <summary>A pen of a kept brush. The brush is part of what the pen is kept by, so it must be one that is kept too.</summary>
    public static ImmutablePen Pen(IImmutableSolidColorBrush brush, double thickness = 1,
        PenLineCap cap = PenLineCap.Flat, PenLineJoin join = PenLineJoin.Miter)
    {
        if (Pens.Count > 1000)
            Pens.Clear();

        return Pens.GetOrAdd((brush, thickness, cap, join),
            static key => new ImmutablePen(key.Brush, key.Thickness, null, key.Cap, key.Join));
    }

    /// <summary>The typeface for a family list such as "Tahoma, Arial", parsed once.</summary>
    public static Typeface Face(string family, FontStyle style, FontWeight weight)
    {
        return Typefaces.GetOrAdd((family, style, weight),
            static key => new Typeface(FontFamily.Parse(key.Family), key.Style, key.Weight));
    }

    /// <summary>The layout of <paramref name="text" />, left to right.</summary>
    /// <param name="maxWidth">The width to wrap or cut at; 0 for no limit.</param>
    /// <param name="maxLines">The most lines; 0 for no limit.</param>
    /// <param name="ellipsis">Cut with an ellipsis what does not fit.</param>
    public static CachedText Get(string text, Typeface typeface, double size, Color color, double maxWidth = 0,
        int maxLines = 0,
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
            found = Make(key, layouts.Culture);

        if (layouts.Newer.Count >= Generation)
        {
            (layouts.Older, layouts.Newer) = (layouts.Newer, layouts.Older);
            layouts.Newer.Clear();
        }

        layouts.Newer[key] = found;

        return found;
    }

    private static CachedText Make(Key key, CultureInfo culture)
    {
        var brush = Paint(Color.FromUInt32(key.Color));
        // The cases where the kept lines come out as the formatted text would (see CachedText and TextCacheTests).
        var one = key.MaxLines == 1;

        if (KeepsLines(key.Text) && (one || (key.MaxLines == 0 && !key.Ellipsis)))
        {
            var wide = key.MaxWidth > 0;

            return new CachedText(new TextLayout(key.Text, key.Typeface, key.Size, brush,
                wide ? key.Alignment : TextAlignment.Left,
                wide && !one ? TextWrapping.Wrap : TextWrapping.NoWrap,
                // A formatted text cuts at a word unless it is told otherwise.
                key.Ellipsis ? TextTrimming.CharacterEllipsis : one ? TextTrimming.WordEllipsis : TextTrimming.None,
                key.Underline ? TextDecorations.Underline : null,
                maxWidth: wide ? key.MaxWidth : double.PositiveInfinity,
                maxLines: key.MaxLines));
        }

        var formatted = new FormattedText(key.Text, culture, FlowDirection.LeftToRight, key.Typeface, key.Size, brush);
        if (key.MaxWidth > 0)
            formatted.MaxTextWidth = key.MaxWidth;
        if (key.MaxLines > 0)
            formatted.MaxLineCount = key.MaxLines;
        if (key.Ellipsis)
            formatted.Trimming = TextTrimming.CharacterEllipsis;
        if (key.MaxWidth > 0)
            formatted.TextAlignment = key.Alignment;
        if (key.Underline)
            formatted.SetTextDecorations(TextDecorations.Underline);

        return new CachedText(formatted);
    }

    /// <summary>
    ///     A paragraph wrapped at <paramref name="maxWidth" /> (0: not wrapped), in either direction, that the caller keeps
    ///     itself: the lines of a song's words.
    /// </summary>
    public static CachedText Block(string text, Typeface typeface, double size, IBrush brush, FlowDirection flow,
        double maxWidth = 0, TextAlignment alignment = TextAlignment.Left, CultureInfo? culture = null)
    {
        var wide = maxWidth > 0;

        // Right to left, kept lines place mixed text differently, so there the formatted text's own drawing is recorded.
        if (KeepsLines(text) && flow == FlowDirection.LeftToRight)
            return new CachedText(new TextLayout(text, typeface, size, brush,
                wide ? alignment : TextAlignment.Left,
                wide ? TextWrapping.Wrap : TextWrapping.NoWrap,
                flowDirection: flow,
                maxWidth: wide ? maxWidth : double.PositiveInfinity), flow);

        var formatted = new FormattedText(text, culture ?? CultureInfo.CurrentUICulture, flow, typeface, size, brush);

        if (wide)
        {
            formatted.MaxTextWidth = maxWidth;
            formatted.TextAlignment = alignment;
        }

        return new CachedText(formatted, flow == FlowDirection.RightToLeft && text.Length > 0);
    }

    private static bool KeepsLines(string text)
    {
        return text.Length > 0 && text.AsSpan().IndexOfAny(LineBreaks) < 0;
    }

    /// <summary>One line, cut with an ellipsis at <paramref name="maxWidth" />: a list row.</summary>
    public static CachedText Line(string text, Typeface typeface, double size, Color color, double maxWidth)
    {
        return Get(text, typeface, size, color, Math.Max(1, maxWidth), 1, true);
    }

    private readonly record struct Key(
        string Text,
        Typeface Typeface,
        double Size,
        uint Color,
        double MaxWidth,
        int MaxLines,
        bool Ellipsis,
        TextAlignment Alignment,
        bool Underline);

    private sealed class Layouts
    {

        public CultureInfo Culture = CultureInfo.CurrentUICulture;

        public Dictionary<Key, CachedText> Newer = [];

        public Dictionary<Key, CachedText> Older = [];

    }

}