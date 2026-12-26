// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning
// 
// > FileName: MenuZones.cs
// 
// ====================================================

using Pardeh.Skinning.Runtime.Elements;

namespace Pardeh.Skinning.Runtime.Menus;

/// <summary>A part of the player with a menu of its own.</summary>
public enum MenuZone
{

    Video,

    Visualization,

    Seek,

    Volume,

    NowPlaying

}

/// <summary>
///     The zone under a right-click, and the element that makes it one, with the point in that element's own
///     coordinates.
/// </summary>
public sealed record ZoneHit(MenuZone Zone, SkinElement Element, double X, double Y);

/// <summary>
///     Finds the zone under a point, in any skin: the video or visualization, a seek or volume slider, and the playing
///     song's title or cover. Elements with a menu of their own (lists, lyrics) are asked first and are not zones.
/// </summary>
public static class MenuZones
{

    /// <param name="x">The point in the view's coordinates.</param>
    public static ZoneHit? Find(SkinView view, double x, double y)
    {
        var player = view.Session.Player;
        var playing = player.CurrentMedia is not null;

        // Plain text takes no clicks, so the song's title and cover count as hit here: whatever is drawn on top wins.
        if (view.HitTest(x, y, e => playing && ShowsPlayingSong(e)) is not { } hit)
            return null;

        // The element hit, or one it sits in.
        for (var e = hit; e is not null; e = e.Parent)
        {
            var zone = e switch
            {
                SliderElement { Kind: SliderKind.Seek } when player.CurrentMedia is not null && player.Duration > 0 =>
                    MenuZone.Seek,
                SliderElement { Kind: SliderKind.Volume } => MenuZone.Volume,
                VideoElement or EffectsElement when player.HasVideo => MenuZone.Video,
                EffectsElement => MenuZone.Visualization,
                _ => (MenuZone?)null
            };

            if (zone is { } found)
            {
                var (left, top) = e.AbsolutePosition;

                return new ZoneHit(found, e, x - left, y - top);
            }
        }

        for (var e = hit; playing && e is not null; e = e.Parent)
            if (ShowsPlayingSong(e))
                return new ZoneHit(MenuZone.NowPlaying, e, x - e.AbsolutePosition.X, y - e.AbsolutePosition.Y);

        return null;
    }

    // As the skin wrote it: a title bound to the playing song's name, or a picture that is its cover.
    private static bool ShowsPlayingSong(SkinElement element)
    {
        return (element is TextElement && element.Node.GetAttribute("value")
                   ?.Contains("currentMedia.name", StringComparison.OrdinalIgnoreCase) == true)
               || element.Node.GetAttribute("backgroundImage")
                   ?.StartsWith("WMPImage_AlbumArt", StringComparison.OrdinalIgnoreCase) == true
               || element.Node.GetAttribute("image")
                   ?.StartsWith("WMPImage_AlbumArt", StringComparison.OrdinalIgnoreCase) == true;
    }

}