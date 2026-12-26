// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning
// 
// > FileName: MenuEntry.cs
// 
// ====================================================

namespace Pardeh.Skinning.Runtime.Menus;

public enum MenuEntryKind
{

    Action,

    Check,

    Radio,

    Submenu,

    Separator

}

/// <summary>
///     One row of a context menu, with no UI toolkit types: the app draws it, tests read it. <see cref="Id" /> names the
///     action
///     ("song.playNext") wherever it appears; the text may change with the state or the place, the id does not.
/// </summary>
public sealed record MenuEntry
{

    public MenuEntryKind Kind { get; private init; }

    public string Id { get; private init; } = string.Empty;

    public string Text { get; private init; } = string.Empty;

    public Action? Run { get; private init; }

    public bool Enabled { get; init; } = true;

    /// <summary>A ticked <see cref="MenuEntryKind.Check" /> or the chosen <see cref="MenuEntryKind.Radio" />.</summary>
    public bool Checked { get; private init; }

    /// <summary>What a double-click on the target does: drawn bold.</summary>
    public bool IsDefault { get; init; }

    /// <summary>A keymap command id (<see cref="Pardeh.Core.Input.KeyCmd" />) whose key is shown beside the row.</summary>
    public string? Shortcut { get; init; }

    /// <summary>About a window, a key or the file manager: left out on a phone (<see cref="MenuEntries.ForPhone" />).</summary>
    public bool DesktopOnly { get; init; }

    public IReadOnlyList<MenuEntry> Children { get; private init; } = [];

    public static MenuEntry Separator { get; } = new() { Kind = MenuEntryKind.Separator };

    internal MenuEntry WithChildren(IReadOnlyList<MenuEntry> children)
    {
        return this with { Children = children };
    }

    public static MenuEntry Item(string id, string text, Action run)
    {
        return new MenuEntry { Kind = MenuEntryKind.Action, Id = id, Text = text, Run = run };
    }

    public static MenuEntry Check(string id, string text, bool on, Action run)
    {
        return new MenuEntry { Kind = MenuEntryKind.Check, Id = id, Text = text, Checked = on, Run = run };
    }

    public static MenuEntry Radio(string id, string text, bool chosen, Action run)
    {
        return new MenuEntry { Kind = MenuEntryKind.Radio, Id = id, Text = text, Checked = chosen, Run = run };
    }

    public static MenuEntry Submenu(string id, string text, IEnumerable<MenuEntry> children)
    {
        return new MenuEntry
            { Kind = MenuEntryKind.Submenu, Id = id, Text = text, Children = MenuEntries.Tidy(children) };
    }

}

public static class MenuEntries
{

    /// <summary>The rows without the <see cref="MenuEntry.DesktopOnly" /> ones, at every level, tidied.</summary>
    public static IReadOnlyList<MenuEntry> ForPhone(IEnumerable<MenuEntry> entries)
    {
        return Tidy(entries
            .Where(e => !e.DesktopOnly)
            .Select(e => e.Kind == MenuEntryKind.Submenu ? e.WithChildren(ForPhone(e.Children)) : e));
    }

    /// <summary>
    ///     Drops separators that would be first, last or doubled, and submenus with nothing in them, so a builder can leave
    ///     rows out without looking at what is around them.
    /// </summary>
    public static IReadOnlyList<MenuEntry> Tidy(IEnumerable<MenuEntry> entries)
    {
        var kept = new List<MenuEntry>();

        foreach (var entry in entries)
        {
            if (entry.Kind == MenuEntryKind.Submenu && entry.Children.Count == 0)
                continue;
            if (entry.Kind == MenuEntryKind.Separator && (kept.Count == 0 || kept[^1].Kind == MenuEntryKind.Separator))
                continue;
            kept.Add(entry);
        }

        if (kept.Count > 0 && kept[^1].Kind == MenuEntryKind.Separator)
            kept.RemoveAt(kept.Count - 1);

        return kept;
    }

}