// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: MenuKeyboardTests.cs
// 
// ====================================================

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Pardeh.Skinning.Runtime.Menus;
using Pardeh.UI.Rendering;

namespace Pardeh.Skinning.Tests;

/// <summary>An open menu has the keyboard.</summary>
public sealed class MenuKeyboardTests
{
    [Theory]
    [InlineData("_Play", 'P')]
    [InlineData("P_revious", 'R')]
    [InlineData("_my__mix", 'M')]
    [InlineData("my__mix", null)]
    [InlineData("1×", null)]
    public void The_access_key_is_the_letter_after_a_single_underscore(string header, char? key) =>
        Assert.Equal(key, MenuKeyboard.AccessKeyOf(header));

    private static void Press(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public void Arrows_enter_letters_and_escape_work_the_menu_and_nothing_gets_past_it() => TestPlatform.OnUiThread(() =>
    {
        var ran = new List<string>();
        var past = new List<Key>();
        var target = new Border { Background = Brushes.Gray };
        var window = new Window { Width = 400, Height = 400, Content = target };
        // The theme gives the headless window a layer for the popup; the menu's own look is Pardeh's.
        window.Styles.Add(new Avalonia.Themes.Fluent.FluentTheme());
        window.Resources.MergedDictionaries.Add(MenuTheme.Create(false, new FontFamily("Tahoma"), 11));
        window.KeyDown += (_, e) => past.Add(e.Key); // where the player's shortcuts listen; handled keys do not arrive
        window.Show();
        try
        {
            ContextMenu Open()
            {
                var opened = MenuKeyboard.Attach(new ContextMenu
                {
                    ItemsSource = MenuRenderer.Build(
                    [
                        MenuEntry.Item("a", "Pause", () => ran.Add("pause")),
                        MenuEntry.Submenu("s", "Open", [MenuEntry.Item("f", "File", () => ran.Add("file"))]),
                        MenuEntry.Item("n", "Next", () => ran.Add("next")),
                    ], accessKeys: true),
                });
                opened.Open(target);
                Dispatcher.UIThread.RunJobs();
                return opened;
            }

            var menu = Open();
            Assert.Equal(-1, menu.SelectedIndex);
            Press(window, PhysicalKey.ArrowDown);
            Press(window, PhysicalKey.Enter);
            Assert.Equal(["pause"], ran);
            Assert.False(menu.IsOpen);

            menu = Open();
            Press(window, PhysicalKey.N);
            Assert.Equal(["pause", "next"], ran);
            Assert.False(menu.IsOpen);

            menu = Open();
            Press(window, PhysicalKey.S); // no row has it: the menu stays, and the player's S (stop) must not run
            Assert.True(menu.IsOpen);
            Press(window, PhysicalKey.O);
            Press(window, PhysicalKey.F);
            Assert.Equal(["pause", "next", "file"], ran);
            Assert.False(menu.IsOpen);

            menu = Open();
            Press(window, PhysicalKey.Escape);
            Assert.False(menu.IsOpen);
            Assert.Empty(past);

            // With the menu gone, keys reach the player again, however it was closed.
            Press(window, PhysicalKey.S);
            Assert.Equal([Key.S], past);
            menu = Open();
            Press(window, PhysicalKey.N);
            Press(window, PhysicalKey.S);
            Assert.Equal([Key.S, Key.S], past);
        }
        finally
        {
            window.Close();
        }
    });
}
