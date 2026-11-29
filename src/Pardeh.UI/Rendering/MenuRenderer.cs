using Avalonia.Controls;
using Avalonia.Media;
using Pardeh.Skinning.Runtime.Menus;

namespace Pardeh.UI.Rendering;

/// <summary>Draws <see cref="MenuEntry"/> rows as menu controls; <see cref="MenuTheme"/> gives them their look.</summary>
internal static class MenuRenderer
{
    /// <summary>
    /// The controls of a menu. <paramref name="openPage"/> (phones): a submenu then opens its rows as a menu of their own,
    /// because a flyout beside a menu does not fit a narrow screen.
    /// </summary>
    public static object[] Build(IReadOnlyList<MenuEntry> entries, Action<IReadOnlyList<MenuEntry>>? openPage = null) =>
        entries.Select(entry => entry.Kind == MenuEntryKind.Separator ? new Separator() : (object)Row(entry, openPage)).ToArray();

    private static MenuItem Row(MenuEntry entry, Action<IReadOnlyList<MenuEntry>>? openPage)
    {
        var item = new MenuItem
        {
            Header = entry.Text.Replace("_", "__"), // an underscore in a name is not an access key
            IsEnabled = entry.Enabled,
            InputGesture = OperatingSystem.IsAndroid() ? null : Keymaps.Hint(entry.Shortcut),
        };
        if (entry.IsDefault)
            item.FontWeight = FontWeight.Bold;
        if (entry.Kind is MenuEntryKind.Check or MenuEntryKind.Radio)
        {
            // The type and state are for assistive technology; the theme draws the mark in the icon column.
            item.ToggleType = entry.Kind == MenuEntryKind.Check ? MenuItemToggleType.CheckBox : MenuItemToggleType.Radio;
            item.GroupName = entry.Kind == MenuEntryKind.Radio ? entry.Id.Split(':')[0] : null;
            item.IsChecked = entry.Checked;
            if (entry.Checked)
                item.Icon = new TextBlock { Text = entry.Kind == MenuEntryKind.Check ? "✓" : "●", FontSize = entry.Kind == MenuEntryKind.Check ? 11 : 8 };
        }

        if (entry.Kind != MenuEntryKind.Submenu)
            item.Click += (_, _) => entry.Run?.Invoke();
        else if (openPage is null)
            item.ItemsSource = Build(entry.Children);
        else
        {
            item.Header = item.Header + "  ›";
            item.Click += (_, _) => openPage(entry.Children);
        }

        return item;
    }
}
