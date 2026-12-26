// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: MenuRenderer.cs
// 
// ====================================================

using Avalonia.Controls;
using Avalonia.Media;
using Pardeh.Skinning.Runtime.Menus;

namespace Pardeh.UI.Rendering;

/// <summary>Draws <see cref="MenuEntry" /> rows as menu controls; <see cref="MenuTheme" /> gives them their look.</summary>
internal static class MenuRenderer
{

    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    // Segoe Fluent Icons, by row id. Rows with a tick or a dot show that instead.
    private static readonly Dictionary<string, string> Glyphs = new()
    {
        ["transport.playPause"] = "\uE768", ["transport.previous"] = "\uE892", ["transport.next"] = "\uE893",
        ["transport.stop"] = "\uE71A",
        ["menu.open"] = "\uE8E5", ["menu.playback"] = "\uEC4A", ["menu.lyrics"] = "\uE8BD", ["menu.audio"] = "\uE767",
        ["menu.video"] = "\uE714", ["menu.song"] = "\uE8D6", ["menu.library"] = "\uE8F1",
        ["view.fullScreen"] = "\uE740", ["menu.view"] = "\uE890", ["app.options"] = "\uE713", ["menu.help"] = "\uE897",
        ["app.exit"] = "\uE8BB",
        ["song.play"] = "\uE768", ["song.addToQueue"] = "\uE710", ["song.editInfo"] = "\uE70F",
        ["song.showInFolder"] = "\uE838",
        ["song.copy"] = "\uE8C8", ["song.properties"] = "\uE946", ["song.remove"] = "\uE74D",
        ["song.rating"] = "\uE734",
        ["group.play"] = "\uE768", ["group.shufflePlay"] = "\uE8B1", ["group.addToQueue"] = "\uE710",
        ["playlist.rename"] = "\uE8AC", ["playlist.showInFolder"] = "\uE838", ["playlist.delete"] = "\uE74D",
        ["queue.addFiles"] = "\uE710", ["queue.openFolder"] = "\uE838", ["queue.sort"] = "\uE8CB",
        ["queue.clear"] = "\uE74D",
        ["library.addFolder"] = "\uE8F4", ["library.addFiles"] = "\uE710", ["library.rescan"] = "\uE72C",
        ["library.sort"] = "\uE8CB",
        ["window.minimize"] = "\uE921", ["window.maximize"] = "\uE922", ["window.close"] = "\uE8BB"
    };

    /// <param name="icons">The Windows 11 look: a glyph on the main actions. The XP look has none.</param>
    /// <param name="accessKeys">A letter of each row chooses it while the menu is open.</param>
    public static object[] Build(IReadOnlyList<MenuEntry> entries, bool icons = false, bool accessKeys = false)
    {
        var headers = accessKeys ? WithAccessKeys(entries) : entries.Select(e => Escape(e.Text)).ToList();

        return entries.Select((entry, i) => entry.Kind == MenuEntryKind.Separator
            ? new Separator()
            : (object)Row(entry, headers[i], icons, accessKeys)).ToArray();
    }

    private static MenuItem Row(MenuEntry entry, string header, bool icons, bool accessKeys)
    {
        var item = new MenuItem
        {
            Header = header,
            IsEnabled = entry.Enabled,
            InputGesture = OperatingSystem.IsAndroid() ? null : Keymaps.Hint(entry.Shortcut)
        };
        if (entry.IsDefault)
            item.FontWeight = FontWeight.Bold;

        if (entry.Kind is MenuEntryKind.Check or MenuEntryKind.Radio)
        {
            // The type and state are for assistive technology; the theme draws the mark in the icon column.
            item.ToggleType = entry.Kind == MenuEntryKind.Check
                ? MenuItemToggleType.CheckBox
                : MenuItemToggleType.Radio;
            item.GroupName = entry.Kind == MenuEntryKind.Radio ? entry.Id.Split(':')[0] : null;
            item.IsChecked = entry.Checked;
            if (entry.Checked)
                item.Icon = new TextBlock
                {
                    Text = entry.Kind == MenuEntryKind.Check ? "✓" : "●",
                    FontSize = entry.Kind == MenuEntryKind.Check ? 11 : 8
                };
        }
        else if (icons && Glyphs.TryGetValue(entry.Id, out var glyph))
        {
            item.Icon = new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 14 };
        }

        if (entry.Kind != MenuEntryKind.Submenu)
            item.Click += (_, _) => entry.Run?.Invoke();
        else
            item.ItemsSource = Build(entry.Children, icons, accessKeys);

        return item;
    }

    // An underscore in a name is not an access key.
    private static string Escape(string text)
    {
        return text.Replace("_", "__");
    }

    /// <summary>
    ///     The rows' texts, each with an underscore before its access key. First each row, from the top, takes the first
    ///     letter
    ///     of one of its words; then the rows left take any free letter, so that a word's first letter is never lost to a
    ///     letter from the middle of a row above. Only Latin letters; a row with none free has no key.
    /// </summary>
    internal static List<string> WithAccessKeys(IReadOnlyList<MenuEntry> entries)
    {
        var taken = new HashSet<char>();
        var keys = new int?[entries.Count];

        foreach (var wordStartsOnly in new[] { true, false })
            for (var row = 0; row < entries.Count; row++)
            {
                var text = entries[row].Text;
                for (var i = 0; keys[row] is null && i < text.Length; i++)
                    if (char.IsAsciiLetter(text[i]) &&
                        (!wordStartsOnly || i == 0 || text[i - 1] is ' ' or '-' or '"') &&
                        taken.Add(char.ToUpperInvariant(text[i])))
                        keys[row] = i;
            }

        return entries.Select((entry, row) => keys[row] is { } key
            ? Escape(entry.Text[..key]) + "_" + Escape(entry.Text[key..])
            : Escape(entry.Text)).ToList();
    }

}