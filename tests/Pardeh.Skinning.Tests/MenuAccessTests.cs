// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: MenuAccessTests.cs
// 
// ====================================================

using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Pardeh.Core.Playback;
using Pardeh.Skinning.Runtime.Elements;
using Pardeh.Skinning.Runtime.Menus;
using Pardeh.Skinning.Wmp;
using Pardeh.UI.Rendering;

namespace Pardeh.Skinning.Tests;

/// <summary>Reaching menus and their rows: letters, icons, the Menu key's target and the phone sheet.</summary>
public sealed class MenuAccessTests
{
    private static MenuEntry Item(string id, string text, Action? run = null) => MenuEntry.Item(id, text, run ?? (() => { }));

    [Fact]
    public void Each_row_of_a_menu_has_its_own_letter_and_underscores_stay_text()
    {
        var headers = MenuRenderer.WithAccessKeys(
            [Item("a", "Play"), Item("b", "Previous"), Item("c", "Play Next"), Item("d", "my_mix"), Item("e", "1×"), Item("f", "تهران")]);
        Assert.Equal(["_Play", "P_revious", "Play _Next", "_my__mix", "1×", "تهران"], headers);
    }

    [Fact]
    public void A_words_first_letter_is_not_lost_to_a_letter_inside_a_row_above() =>
        Assert.Equal(["_Pause", "Pl_ayback", "_Lyrics"], MenuRenderer.WithAccessKeys([Item("a", "Pause"), Item("b", "Playback"), Item("c", "Lyrics")]));

    [Fact]
    public void A_row_whose_letters_are_all_taken_has_none()
    {
        var headers = MenuRenderer.WithAccessKeys([Item("a", "A"), Item("b", "B"), Item("c", "Ab")]);
        Assert.Equal("Ab", headers[2]);
    }

    [Fact]
    public void Icons_come_only_when_asked_and_never_over_a_tick() => TestPlatform.OnUiThread(() =>
    {
        IReadOnlyList<MenuEntry> rows =
        [
            Item("transport.playPause", "Play"), MenuEntry.Check("song.remove", "Ticked", true, () => { }), Item("no.glyph", "Plain"),
            MenuEntry.Submenu("menu.view", "View", [Item("app.exit", "Exit")]),
        ];
        Assert.All(MenuRenderer.Build(rows).Cast<MenuItem>().Where(i => !i.IsChecked), i => Assert.Null(i.Icon));

        var drawn = MenuRenderer.Build(rows, icons: true).Cast<MenuItem>().ToArray();
        Assert.Equal("\uE768", Assert.IsType<TextBlock>(drawn[0].Icon).Text);
        Assert.Equal("✓", Assert.IsType<TextBlock>(drawn[1].Icon).Text);
        Assert.Null(drawn[2].Icon);
        var inner = Assert.IsType<MenuItem>(((object[])drawn[3].ItemsSource!)[0]);
        Assert.NotNull(inner.Icon);
    });

    [Fact]
    public void The_menu_key_gets_the_selected_rows_menu_from_a_list()
    {
        const string wms = """<THEME><VIEW width="700" height="400"><LIBRARY id="lib" width="700" height="250"/><PLAYLIST id="pl" top="260" width="300" height="120"/></VIEW></THEME>""";
        var package = WmzLoader.FromFiles(new() { ["t.wms"] = Encoding.UTF8.GetBytes(wms) }, "memory://menukey");
        var (session, player, _, host) = TestSkins.Start(package);
        var library = (LibraryElement)session.CurrentView!.FindById("lib")!;
        var queue = (PlaylistElement)session.CurrentView!.FindById("pl")!;
        Assert.False(library.ShowSelectionMenu()); // nothing selected: the app menu is shown instead
        Assert.False(queue.ShowSelectionMenu());

        player.CurrentPlaylist.Add(new MediaItem("/m/a.mp3"));
        player.CurrentPlaylist.Add(new MediaItem("/m/b.mp3"));
        library.Select("nowplaying");
        Assert.Equal(2, library.Tracks.Count); // reading the rows fills the list, as drawing does
        Assert.True(library.OnContextMenu(library.ListLeft + 150, Enumerable.Range(0, 250).First(y => library.OnContextMenu(library.ListLeft + 150, y)) + 1));
        Assert.True(library.ShowSelectionMenu());
        Assert.Contains(host.LastMenu!, r => r.Id == "song.play");

        Assert.True(queue.OnContextMenu(20, queue.HeaderHeight + PlaylistElement.RowHeight * 1.5));
        Assert.True(queue.ShowSelectionMenu());
        Assert.Equal("Remove from Queue", host.LastMenu![^1].Text);
    }

    private static IEnumerable<string> Texts(Control root) => root.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? string.Empty);

    private static void Tap(Control root, string text)
    {
        var label = root.GetLogicalDescendants().OfType<TextBlock>().First(t => t.Text == text);
        var row = label.GetLogicalAncestors().OfType<Border>().First(b => b.MinHeight >= 48);
        using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Touch, true);
        var released = new PointerEventArgs(InputElement.PointerReleasedEvent, row, pointer, row, default, 0,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None);
        row.RaiseEvent(new TappedEventArgs(InputElement.TappedEvent, released));
    }

    [Fact]
    public void The_phone_sheet_opens_a_submenu_as_a_page_goes_back_and_closes_before_it_acts() => TestPlatform.OnUiThread(() =>
    {
        var events = new List<string>();
        IReadOnlyList<MenuEntry> rows =
        [
            Item("a", "First", () => events.Add("first")),
            MenuEntry.Separator,
            MenuEntry.Item("b", "Greyed", () => events.Add("greyed")) with { Enabled = false },
            MenuEntry.Submenu("s", "More", [MenuEntry.Check("c", "Inside", true, () => events.Add("inside"))]),
        ];
        var sheet = new PhoneMenuSheet(new MobileTheme(true, Colors.Black, Colors.Black, Colors.Orange), "Song", rows, () => events.Add("closed"));
        Assert.Contains("First", Texts(sheet));

        Tap(sheet, "Greyed");
        Assert.Empty(events);
        Tap(sheet, "More");
        Assert.Contains("Inside", Texts(sheet));
        Assert.DoesNotContain("First", Texts(sheet));
        sheet.GoBack();
        Assert.Contains("First", Texts(sheet));
        Assert.Empty(events);

        Tap(sheet, "First");
        Assert.Equal(["closed", "first"], events);
        sheet.GoBack(); // at the first page, Back closes
        Assert.Equal("closed", events[^1]);
    });
}
