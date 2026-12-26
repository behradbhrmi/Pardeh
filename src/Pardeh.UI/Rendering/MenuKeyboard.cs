// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: MenuKeyboard.cs
// 
// ====================================================

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Pardeh.UI.Rendering;

/// <summary>
///     Gives an open menu the keyboard. A context menu opened by code takes no focus of its own: Escape and letters would
///     go past it to the player, where they are shortcuts.
/// </summary>
internal static class MenuKeyboard
{

    public static ContextMenu Attach(ContextMenu menu)
    {
        // The menu itself is focused, so no row is highlighted until an arrow is pressed.
        menu.Focusable = true;
        // Posted: while the event runs, the popup cannot take the focus yet.
        menu.Opened += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (menu.IsOpen && !menu.IsKeyboardFocusWithin)
                menu.Focus();
        }, DispatcherPriority.Input);
        menu.AddHandler(InputElement.KeyDownEvent, (_, e) => OnKey(menu, e));

        return menu;
    }

    private static void OnKey(ContextMenu menu, KeyEventArgs e)
    {
        if (e.Handled || e.Key is < Key.A or > Key.Z ||
            (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0)
            return;
        // Every letter ends here, matched or not: behind an open menu none is a player shortcut.
        e.Handled = true;
        var letter = (char)('A' + (e.Key - Key.A));

        // The rows of the deepest submenu that is open.
        var rows = menu.Items.OfType<MenuItem>().ToList();
        while (rows.FirstOrDefault(r => r.IsSubMenuOpen) is { } open)
            rows = open.Items.OfType<MenuItem>().ToList();

        if (rows.FirstOrDefault(r => r.IsEnabled && AccessKeyOf(r.Header as string) == letter) is not { } row)
            return;

        if (row.ItemCount > 0)
        {
            row.IsSubMenuOpen = true;
            // Once the submenu is drawn, its first row takes the arrows.
            Dispatcher.UIThread.Post(() => row.Items.OfType<MenuItem>().FirstOrDefault(r => r.IsEnabled)?.Focus(),
                DispatcherPriority.Background);

            return;
        }

        menu.Close();
        row.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    }

    /// <summary>The letter after the one underscore that is not doubled, in capitals; null without one.</summary>
    internal static char? AccessKeyOf(string? header)
    {
        for (var i = 0; header is not null && i + 1 < header.Length; i++)
        {
            if (header[i] != '_')
                continue;

            if (header[i + 1] != '_')
                return char.ToUpperInvariant(header[i + 1]);
            i++; // a doubled underscore is one in the text
        }

        return null;
    }

}