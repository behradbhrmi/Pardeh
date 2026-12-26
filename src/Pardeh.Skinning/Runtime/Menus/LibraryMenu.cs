// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning
// 
// > FileName: LibraryMenu.cs
// 
// ====================================================

using Pardeh.Skinning.Runtime.Elements;

namespace Pardeh.Skinning.Runtime.Menus;

/// <summary>The menu of the library's empty space, below the listed songs.</summary>
public static class LibraryMenu
{

    // Column numbers of the library list; -1 is its own order.
    private static readonly (int Column, string Name)[] Orders =
    [
        (-1, "Artist, Album and Track"), (0, "Title"), (1, "Artist"), (2, "Album"), (3, "Rating"), (4, "Genre"),
        (5, "Length")
    ];

    public static IReadOnlyList<MenuEntry> Build(SkinSession session, LibraryElement library)
    {
        var sort = Orders.Select(order =>
        {
            var active = library.SortColumn == order.Column;
            var reversible = order.Column >= 0;
            var label = order.Name;
            if (active && reversible)
                label += library.SortDescending ? " (Descending)" : " (Ascending)";

            // Choosing the active column again turns it round, as its heading does.
            return MenuEntry.Radio("library.sort:" + order.Column, label, active,
                () => library.SortBy(order.Column, active && reversible && !library.SortDescending));
        });

        return MenuEntries.Tidy(
        [
            MenuEntry.Item("library.addFolder", "Add Folder...", () => session.Host.RunCommand("libraryAddFolder", [])),
            MenuEntry.Item("library.addFiles", "Add Files...", () => session.Host.RunCommand("libraryAddFiles", [])),
            MenuEntry.Item("library.rescan", "Search Library Again", () => _ = session.Library?.ScanAsync()),
            MenuEntry.Separator,
            MenuEntry.Submenu("library.sort", "Sort By", sort),
            MenuEntry.Separator,
            MenuEntry.Item("library.playerMenu", "Player Menu...", () => session.Host.RunCommand("appMenu", []))
        ]);
    }

}