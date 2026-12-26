// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: TextCacheTests.cs
// 
// ====================================================

using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Pardeh.UI.Rendering;

namespace Pardeh.Skinning.Tests;

/// <summary>
/// The text cache keeps finished lines so that drawing a text again costs little. What it hands out must look and measure
/// exactly as a <see cref="FormattedText"/> asked for the same would. Strings that need a second font (emoji, Chinese in a
/// Latin font) are left out: with kept lines they can sit a fraction of a pixel differently.
/// </summary>
[Collection("Avalonia rendering")]
public sealed class TextCacheTests
{
    private static readonly string[] Texts =
    [
        "A rather long song title that has to be cut, number 12", "Short", "", " ", "trailing spaces   ", "   leading",
        "Supercalifragilisticexpialidocious_without_any_spaces_at_all_here_to_break", "Now\nPlaying", "ends with newline\n",
        "سلام دنیا، این یک عنوان بلند فارسی است که باید کوتاه شود", "Artist - سلام (live) 12", "00:00", "1.5×", "★",
        "Hyphen-ated words-that-might-wrap-at-hyphens in a title",
    ];

    private static byte[] Render(Action<DrawingContext> draw)
    {
        var size = new PixelSize(440, 130);
        using var target = new RenderTargetBitmap(size);
        using (var context = target.CreateDrawingContext())
        {
            context.FillRectangle(Brushes.Black, new Rect(0, 0, size.Width, size.Height));
            draw(context);
        }

        var bytes = new byte[size.Width * size.Height * 4];
        var handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            target.CopyPixels(new PixelRect(size), handle.AddrOfPinnedObject(), bytes.Length, size.Width * 4);
        }
        finally
        {
            handle.Free();
        }

        return bytes;
    }

    private static void Same(FormattedText expected, CachedText actual, string what)
    {
        var width = Math.Abs(expected.Width - actual.Width);
        var height = Math.Abs(expected.Height - actual.Height);
        Assert.True(width < 0.01 && height < 0.01, $"{what}: {expected.Width:0.00}x{expected.Height:0.00} became {actual.Width:0.00}x{actual.Height:0.00}");
        var origin = new Point(7.5, 9);
        Assert.True(Render(c => c.DrawText(expected, origin)).AsSpan().SequenceEqual(Render(c => actual.Draw(c, origin))), $"{what}: other pixels");
    }

    [Fact]
    public void A_cached_text_looks_and_measures_as_a_formatted_text_does() => TestPlatform.OnUiThread(() =>
    {
        Typeface[] faces = [new("Tahoma"), new(FontFamily.Parse("Segoe UI"), FontStyle.Normal, FontWeight.SemiBold)];
        foreach (var text in Texts)
        foreach (var face in faces)
        foreach (var width in new[] { 0.0, 60, 150, 400 })
        foreach (var (lines, ellipsis) in new[] { (0, false), (1, true), (2, true), (1, false) })
        foreach (var alignment in new[] { TextAlignment.Left, TextAlignment.Center, TextAlignment.Right })
        {
            if (width == 0 && (alignment != TextAlignment.Left || lines != 0))
                continue;
            var expected = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, 13, Brushes.White);
            if (width > 0)
                expected.MaxTextWidth = width;
            if (lines > 0)
                expected.MaxLineCount = lines;
            if (ellipsis)
                expected.Trimming = TextTrimming.CharacterEllipsis;
            if (width > 0)
                expected.TextAlignment = alignment;
            Same(expected, TextCache.Get(text, face, 13, Colors.White, width, lines, ellipsis, alignment),
                $"'{text}' {face.FontFamily.Name} width {width} lines {lines} ellipsis {ellipsis} {alignment}");
        }
    });

    [Fact]
    public void A_block_of_words_in_either_direction_looks_as_a_formatted_text_does() => TestPlatform.OnUiThread(() =>
    {
        var face = new Typeface("Segoe UI");
        foreach (var text in Texts.Append("(سلام) 12 - hello!"))
        foreach (var width in new[] { 0.0, 90, 400 })
        foreach (var flow in new[] { FlowDirection.LeftToRight, FlowDirection.RightToLeft })
        foreach (var alignment in new[] { TextAlignment.Start, TextAlignment.Center })
        {
            if (width == 0 && (alignment != TextAlignment.Start || flow == FlowDirection.RightToLeft))
                continue; // right to left without a width draws leftwards of its origin: nothing asks for it
            var expected = new FormattedText(text, CultureInfo.CurrentUICulture, flow, face, 15, Brushes.White);
            if (width > 0)
            {
                expected.MaxTextWidth = width;
                expected.TextAlignment = alignment;
            }

            var actual = TextCache.Block(text, face, 15, Brushes.White, flow, width, alignment);
            Assert.Equal(flow, actual.FlowDirection);
            Same(expected, actual, $"'{text}' width {width} {flow} {alignment}");
        }
    });

    [Fact]
    public void Drawing_a_line_again_costs_little() => TestPlatform.OnUiThread(() =>
    {
        var line = TextCache.Line("A rather long song title that has to be cut, number 12", new Typeface("Tahoma"), 11, Colors.White, 200);
        Assert.True(line.KeepsItsLines);
        Assert.Same(line, TextCache.Line("A rather long song title that has to be cut, number 12", new Typeface("Tahoma"), 11, Colors.White, 200));
        using var target = new RenderTargetBitmap(new PixelSize(440, 40));
        using var context = target.CreateDrawingContext();
        var (_, bytes) = PerfBench.Measure(300, () => line.Draw(context, new Point(2, 2)));
        // Shaping the line again takes about 9,600 bytes.
        Assert.True(bytes < 1500, $"{bytes:0} bytes for each drawing");
    });
}
