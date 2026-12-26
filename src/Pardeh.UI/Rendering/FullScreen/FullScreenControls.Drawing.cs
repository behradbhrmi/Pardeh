// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: FullScreenControls.Drawing.cs
// 
// ====================================================

using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Pardeh.UI.Rendering;

/// <summary>The two styles, the icons and the small drawing steps the layouts and menus share.</summary>
internal sealed partial class FullScreenControls
{

    private static readonly IBrush Rail = new ImmutableSolidColorBrush(Color.FromArgb(80, 255, 255, 255));

    private static readonly IBrush Hovered = new ImmutableSolidColorBrush(Color.FromArgb(30, 255, 255, 255));

    private static readonly IBrush Lit = new ImmutableSolidColorBrush(Color.FromArgb(44, 255, 255, 255));

    private static readonly IBrush ChipBack = new ImmutableSolidColorBrush(Color.FromArgb(110, 0, 0, 0));

    private static readonly IBrush MarkerInk = new ImmutableSolidColorBrush(Color.FromRgb(255, 209, 102));

    private static readonly IBrush RangeInk = new ImmutableSolidColorBrush(Color.FromArgb(110, 255, 209, 102));

    private static readonly IBrush Gap = new ImmutableSolidColorBrush(Color.FromArgb(220, 0, 0, 0));

    // ---- Text ---------------------------------------------------------------------------------------------------------

    private static readonly Typeface Regular = new("Segoe UI");

    private static readonly Typeface Strong = new("Segoe UI", FontStyle.Normal, FontWeight.SemiBold);

    private static readonly Dictionary<string, IconShape> Shapes = new()
    {
        ["back"] = new IconShape("M4,12 A8,8 0 1 0 6.5,6.2 M6,2.8 L6,6.6 L9.8,6.6"),
        ["forward"] = new IconShape("M20,12 A8,8 0 1 1 17.5,6.2 M18,2.8 L18,6.6 L14.2,6.6"),
        ["previous"] = new IconShape("M6,5 L6,19", "M19,5.5 L19,18.5 L9,12 Z"),
        ["next"] = new IconShape("M18,5 L18,19", "M5,5.5 L5,18.5 L15,12 Z"),
        ["play"] = new IconShape(null, "M7.5,4.5 L19.5,12 L7.5,19.5 Z"),
        ["pause"] = new IconShape(null, "M7,5 L10.5,5 L10.5,19 L7,19 Z M13.5,5 L17,5 L17,19 L13.5,19 Z"),
        ["volume"] =
            new IconShape(
                "M4,9.5 L7.5,9.5 L12,5.5 L12,18.5 L7.5,14.5 L4,14.5 Z M15.5,9 A4.5,4.5 0 0 1 15.5,15 M18,6.5 A8,8 0 0 1 18,17.5"),
        ["muted"] = new IconShape(
            "M4,9.5 L7.5,9.5 L12,5.5 L12,18.5 L7.5,14.5 L4,14.5 Z M15.5,9.5 L20.5,14.5 M20.5,9.5 L15.5,14.5"),
        ["subtitles"] =
            new IconShape(
                "M5,5.5 L19,5.5 A2,2 0 0 1 21,7.5 L21,16.5 A2,2 0 0 1 19,18.5 L5,18.5 A2,2 0 0 1 3,16.5 L3,7.5 A2,2 0 0 1 5,5.5 Z M7,14.5 L12,14.5 M15,14.5 L17,14.5 M7,11 L9,11 M12,11 L17,11"),
        ["audio"] = new IconShape("M4,10 L4,14 M8,6 L8,18 M12,3.5 L12,20.5 M16,7 L16,17 M20,10 L20,14"),
        ["picture"] = new IconShape("M3,5 L21,5 L21,19 L3,19 Z M7,12 L7,9 L10,9 M17,12 L17,15 L14,15"),
        ["more"] = new IconShape(null,
            "M3.6,12 A1.5,1.5 0 1 0 6.6,12 A1.5,1.5 0 1 0 3.6,12 Z M10.5,12 A1.5,1.5 0 1 0 13.5,12 A1.5,1.5 0 1 0 10.5,12 Z M17.4,12 A1.5,1.5 0 1 0 20.4,12 A1.5,1.5 0 1 0 17.4,12 Z"),
        ["exit"] = new IconShape("M20,4 L14,10 M14,5 L14,10 L19,10 M4,20 L10,14 M5,14 L10,14 L10,19"),
        ["stop"] = new IconShape("M6,6 L18,6 L18,18 L6,18 Z"),
        ["shuffle"] =
            new IconShape(
                "M3,7 L6,7 C11,7 13,17 18,17 L21,17 M3,17 L6,17 C8,17 9.5,15.5 10.5,13.5 M13.5,10 C14.5,8.3 16,7 18,7 L21,7 M18.5,4.5 L21,7 L18.5,9.5 M18.5,14.5 L21,17 L18.5,19.5"),
        ["repeat"] =
            new IconShape(
                "M17,3.5 L20,6.5 L17,9.5 M20,6.5 L8,6.5 A4,4 0 0 0 4,10.5 L4,12 M7,20.5 L4,17.5 L7,14.5 M4,17.5 L16,17.5 A4,4 0 0 0 20,13.5 L20,12")
    };

    private static readonly Dictionary<string, (Geometry? Lines, Geometry? Solid)> Geometries = [];

    // One line, laid out once and kept: the controls write the same words frame after frame. Their brushes are one colour.
    private static CachedText Format(string text, double size, IBrush brush, bool strong = false,
        double maxWidth = 4096)
    {
        return TextCache.Line(text, strong ? Strong : Regular, size, ((ISolidColorBrush)brush).Color, maxWidth);
    }

    private static void TextAt(DrawingContext context, CachedText text, double x, double centreY)
    {
        context.DrawText(text, new Point(x, centreY - text.Height / 2));
    }

    private static void Icon(DrawingContext context, string name, Point centre, double size, IBrush brush)
    {
        if (!Geometries.TryGetValue(name, out var geometry))
        {
            var shape = Shapes[name];
            Geometries[name] = geometry = (shape.Lines is null ? null : StreamGeometry.Parse(shape.Lines),
                shape.Solid is null ? null : StreamGeometry.Parse(shape.Solid));
        }

        var scale = size / 24;
        using var placed = context.PushTransform(Matrix.CreateScale(scale, scale) *
                                                 Matrix.CreateTranslation(centre.X - size / 2, centre.Y - size / 2));
        if (geometry.Solid is not null)
            context.DrawGeometry(brush, null, geometry.Solid);
        if (geometry.Lines is not null)
            context.DrawGeometry(null, Stroke(brush, 1.7, PenLineCap.Round, PenLineJoin.Round), geometry.Lines);
    }

    // ---- Shading and boxes --------------------------------------------------------------------------------------------

    /// <summary>Shading from clear to dark, towards the top or the bottom edge of the screen.</summary>
    private static void Shading(DrawingContext context, Theme theme, Rect area, bool darkAtTop)
    {
        context.FillRectangle(darkAtTop ? theme.ShadeUp : theme.ShadeDown, area);
    }

    private static IBrush ShadeBrush(Color shade, bool darkAtTop)
    {
        Color At(byte alpha)
        {
            return Color.FromArgb(alpha, shade.R, shade.G, shade.B);
        }

        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, darkAtTop ? 1 : 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, darkAtTop ? 0 : 1, RelativeUnit.Relative),
            GradientStops =
                { new GradientStop(At(0), 0), new GradientStop(At(185), 0.42), new GradientStop(At(240), 1) }
        }.ToImmutable();
    }

    /// <summary>A kept pen; every brush the controls draw lines with is a fixed colour.</summary>
    private static IPen Stroke(IBrush brush, double thickness = 1, PenLineCap cap = PenLineCap.Flat,
        PenLineJoin join = PenLineJoin.Miter)
    {
        return TextCache.Pen((IImmutableSolidColorBrush)brush, thickness, cap, join);
    }

    private static void Box(DrawingContext context, Theme theme, Rect area, double radius = 8)
    {
        context.DrawRectangle(theme.Surface, Stroke(theme.Edge), area, radius, radius);
    }

    /// <summary>The colours of one style: the classic blue one, or the flat dark Windows 11 one.</summary>
    private sealed class Theme
    {

        public static readonly Theme Modern = new()
        {
            Accent = Color.FromRgb(76, 194, 255),
            AccentBrush = Solid(255, 76, 194, 255),
            Surface = Solid(240, 30, 32, 37),
            Edge = Solid(40, 255, 255, 255),
            Ink = Solid(255, 255, 255, 255),
            Dim = Solid(255, 190, 196, 206),
            PlayFace = Solid(255, 255, 255, 255),
            PlayInk = Solid(255, 24, 26, 30),
            Shade = Color.FromRgb(0, 0, 0)
        };

        public static readonly Theme Classic = new()
        {
            Accent = Color.FromRgb(126, 200, 90),
            AccentBrush = Solid(255, 126, 200, 90),
            Surface = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(238, 36, 54, 128), 0),
                    new GradientStop(Color.FromArgb(248, 12, 20, 60), 1)
                }
            }.ToImmutable(),
            Edge = Solid(140, 140, 170, 255),
            Ink = Solid(255, 255, 255, 255),
            Dim = Solid(255, 210, 222, 255),
            PlayFace = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromRgb(250, 252, 255), 0), new GradientStop(Color.FromRgb(180, 196, 232), 1)
                }
            }.ToImmutable(),
            PlayInk = Solid(255, 30, 50, 110),
            Shade = Color.FromRgb(12, 20, 60)
        };

        private IBrush? _shadeUp, _shadeDown;

        public required Color Accent { get; init; }

        public required IBrush AccentBrush { get; init; }

        public required IBrush Surface { get; init; }

        public required IBrush Edge { get; init; }

        public required IBrush Ink { get; init; }

        public required IBrush Dim { get; init; }

        public required IBrush PlayFace { get; init; }

        public required IBrush PlayInk { get; init; }

        /// <summary>The shading behind the controls: its colour at the screen's edge.</summary>
        public required Color Shade { get; init; }

        /// <summary>The shading that is darkest at the top of the screen, and the one darkest at the bottom.</summary>
        public IBrush ShadeUp => _shadeUp ??= ShadeBrush(Shade, true);

        public IBrush ShadeDown => _shadeDown ??= ShadeBrush(Shade, false);

        private static ImmutableSolidColorBrush Solid(byte a, byte r, byte g, byte b)
        {
            return new ImmutableSolidColorBrush(Color.FromArgb(a, r, g, b));
        }

    }

    // ---- Icons: drawn on a 24 x 24 grid, as lines, with the solid parts filled ---------------------------------------

    private sealed record IconShape(string? Lines, string? Solid = null);

}