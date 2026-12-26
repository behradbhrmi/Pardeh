// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: TileShape.cs
// 
// ====================================================

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Pardeh.Skinning.Imaging;

namespace Pardeh.UI.Rendering;

/// <summary>
///     Whether all columns (<paramref name="Across" />) or all rows (<paramref name="Down" />) of a bitmap are the
///     same.
/// </summary>
internal sealed record TileShape(bool Across, bool Down)
{

    private static readonly ConditionalWeakTable<SkinBitmap, TileShape> Known = new();

    /// <summary>Looked at once for each bitmap.</summary>
    public static TileShape Of(SkinBitmap bitmap)
    {
        return Known.GetValue(bitmap, Look);
    }

    private static TileShape Look(SkinBitmap bitmap)
    {
        var pixels = MemoryMarshal.Cast<byte, uint>(bitmap.Pixels.AsSpan());
        var width = bitmap.Width;
        var across = true;
        var down = true;

        for (var y = 0; y < bitmap.Height && (across || down); y++)
        {
            var row = pixels.Slice(y * width, width);
            if (across && row.ContainsAnyExcept(row[0]))
                across = false;
            if (down && y > 0 && !row.SequenceEqual(pixels[..width]))
                down = false;
        }

        return new TileShape(across, down);
    }

}