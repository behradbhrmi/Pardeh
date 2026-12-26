// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: TileShapeTests.cs
// 
// ====================================================

using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Pardeh.Skinning.Imaging;
using Pardeh.UI.Rendering;

namespace Pardeh.Skinning.Tests;

/// <summary>
/// A tiled strip whose columns (or rows) are all the same is drawn as one stretched copy. That must give the picture the
/// repeated copies give.
/// </summary>
[Collection("Avalonia rendering")]
public sealed class TileShapeTests
{
    /// <summary>An opaque bitmap whose colour at (x, y) follows <paramref name="colour"/>.</summary>
    private static SkinBitmap Make(int width, int height, Func<int, int, int> colour, int scale = 1)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var i = (y * width + x) * 4;
            var c = colour(x, y);
            pixels[i] = (byte)c;
            pixels[i + 1] = (byte)(c >> 8);
            pixels[i + 2] = (byte)(c >> 16);
            pixels[i + 3] = 255;
        }

        return new SkinBitmap(width, height, pixels, scale);
    }

    [Theory]
    [InlineData(1, 1, true, true)]
    [InlineData(8, 1, false, true)]
    [InlineData(1, 8, true, false)]
    public void A_line_of_different_pixels_repeats_only_one_way(int width, int height, bool across, bool down)
    {
        var shape = TileShape.Of(Make(width, height, (x, y) => (x + y) * 25));
        Assert.Equal((across, down), (shape.Across, shape.Down));
    }

    [Fact]
    public void The_shape_follows_every_pixel()
    {
        Assert.Equal(new TileShape(true, true), TileShape.Of(Make(5, 4, (_, _) => 0x336699)));
        Assert.Equal(new TileShape(true, false), TileShape.Of(Make(5, 4, (_, y) => y * 40)));
        Assert.Equal(new TileShape(false, true), TileShape.Of(Make(5, 4, (x, _) => x * 40)));
        Assert.Equal(new TileShape(false, false), TileShape.Of(Make(5, 4, (x, y) => x * 40 + y)));
        // One odd pixel, the last one looked at.
        Assert.Equal(new TileShape(false, false), TileShape.Of(Make(5, 4, (x, y) => x == 4 && y == 3 ? 1 : 0)));
    }

    [Theory]
    [InlineData(1, 12, 1)]
    [InlineData(12, 1, 1)]
    [InlineData(6, 10, 1)]
    [InlineData(1, 1, 1)]
    [InlineData(2, 24, 2)]
    [InlineData(24, 2, 2)]
    public void A_stretched_strip_draws_as_the_repeated_one(int width, int height, int scale) => TestPlatform.OnUiThread(() =>
    {
        // The long way of a strip varies, the short way does not; a 6 wide strip has all its columns the same.
        Func<int, int, int> colour = width > height ? (x, _) => x * 9 : (_, y) => y * 9 + 3;
        var bitmap = Make(width, height, colour, scale);
        var shape = TileShape.Of(bitmap);
        Assert.True(shape.Across || shape.Down);

        // A size that is not a whole number of tiles, away from the origin.
        var area = new Rect(7, 5, 101, 53);
        var stretched = Render(area, c => SkinRenderer.Tile(c, bitmap, area));
        var repeated = Render(area, c =>
        {
            var image = BitmapBridge.ToAvalonia(bitmap);
            using var options = c.PushRenderOptions(new RenderOptions
            {
                BitmapInterpolationMode = scale > 1 ? BitmapInterpolationMode.HighQuality : BitmapInterpolationMode.None,
            });
            for (var y = area.Y; y < area.Bottom; y += bitmap.LogicalHeight)
            for (var x = area.X; x < area.Right; x += bitmap.LogicalWidth)
                c.DrawImage(image, new Rect(x, y, bitmap.LogicalWidth, bitmap.LogicalHeight));
        });

        var worst = stretched.Zip(repeated, (a, b) => Math.Abs(a - b)).Max();
        // High-resolution art is drawn with smoothing, which rounds a little differently over one long copy.
        Assert.True(worst <= (scale > 1 ? 9 : 0), $"{width}x{height} at {scale}: {worst} levels apart");
    });

    private static byte[] Render(Rect clip, Action<DrawingContext> draw)
    {
        var size = new PixelSize(120, 70);
        using var target = new RenderTargetBitmap(size);
        using (var context = target.CreateDrawingContext())
        {
            context.FillRectangle(Brushes.Black, new Rect(0, 0, size.Width, size.Height));
            using (context.PushClip(clip))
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
}
