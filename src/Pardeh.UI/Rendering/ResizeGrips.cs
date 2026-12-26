// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: ResizeGrips.cs
// 
// ====================================================

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Rendering;

namespace Pardeh.UI.Rendering;

/// <summary>
///     The borders of a window that has none of its own: lies over the whole window and takes only a thin strip along its
///     edges, where a drag resizes the window. Everywhere else the pointer goes to what is underneath.
/// </summary>
internal sealed class ResizeGrips : Control, ICustomHitTest
{

    /// <summary>How far in from an edge the strip reaches, and how far along it from a corner a drag takes both edges.</summary>
    internal const double Thickness = 5, Corner = 16;

    private WindowEdge? _edge;

    public bool HitTest(Point point)
    {
        return EdgeAt(point, Bounds.Size) is not null;
    }

    /// <summary>A left press on a border.</summary>
    public event Action<WindowEdge, PointerPressedEventArgs>? Grabbed;

    /// <summary>The border at a point of a window of this size, or null for the inside.</summary>
    internal static WindowEdge? EdgeAt(Point p, Size size)
    {
        if (p.X < 0 || p.Y < 0 || p.X >= size.Width || p.Y >= size.Height)
            return null;
        bool left = p.X < Thickness, right = p.X >= size.Width - Thickness;
        bool top = p.Y < Thickness, bottom = p.Y >= size.Height - Thickness;

        if (!(left || right || top || bottom))
            return null;

        // On a strip, the stretch next to a corner belongs to the corner.
        if (left || right)
            (top, bottom) = (p.Y < Corner, p.Y >= size.Height - Corner);
        if (p.Y < Thickness || p.Y >= size.Height - Thickness)
            (left, right) = (p.X < Corner, p.X >= size.Width - Corner);

        return (top, bottom, left, right) switch
        {
            (true, _, true, _) => WindowEdge.NorthWest,
            (true, _, _, true) => WindowEdge.NorthEast,
            (_, true, true, _) => WindowEdge.SouthWest,
            (_, true, _, true) => WindowEdge.SouthEast,
            (true, _, _, _) => WindowEdge.North,
            (_, true, _, _) => WindowEdge.South,
            (_, _, true, _) => WindowEdge.West,
            _ => WindowEdge.East
        };
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        Point(e);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Point(e);
    }

    private void Point(PointerEventArgs e)
    {
        var edge = EdgeAt(e.GetPosition(this), Bounds.Size);

        if (edge is null || edge == _edge)
            return;
        _edge = edge;
        Cursor = new Cursor(edge switch
        {
            WindowEdge.North => StandardCursorType.TopSide,
            WindowEdge.South => StandardCursorType.BottomSide,
            WindowEdge.West => StandardCursorType.LeftSide,
            WindowEdge.East => StandardCursorType.RightSide,
            WindowEdge.NorthWest => StandardCursorType.TopLeftCorner,
            WindowEdge.NorthEast => StandardCursorType.TopRightCorner,
            WindowEdge.SouthWest => StandardCursorType.BottomLeftCorner,
            _ => StandardCursorType.BottomRightCorner
        });
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed &&
            EdgeAt(e.GetPosition(this), Bounds.Size) is { } edge)
        {
            e.Handled = true;
            Grabbed?.Invoke(edge, e);
        }
    }

}