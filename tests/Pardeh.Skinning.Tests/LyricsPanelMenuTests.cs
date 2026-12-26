// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: LyricsPanelMenuTests.cs
// 
// ====================================================

using Pardeh.Core.Playback;
using Pardeh.Skinning.Runtime.Elements;
using Pardeh.UI.Rendering;
using MediaPlayer = Pardeh.Core.Playback.MediaPlayer;

namespace Pardeh.Skinning.Tests;

/// <summary>The desktop lyrics view is a small skin of its own, with a host that passes some things on to the player's.</summary>
public sealed class LyricsPanelMenuTests
{
    [Theory]
    [InlineData(false)] // over the video
    [InlineData(true)] // in its own window
    public void The_panel_menu_offers_what_applies_there_and_its_rows_reach_the_player(bool inWindow) => TestPlatform.OnUiThread(() =>
    {
        var player = new MediaPlayer(new FakeEngine(), new FakeInfoReader());
        var main = new FakeHost();
        var theme = new LyricsPanelTheme("#101010", "#202020", "#FFFFFF", "#80FF00", false, "Tahoma");
        using var panel = new LyricsPanel(player, main, new FakeFeed(), theme, inWindow, 300, 300, _ => { });
        var lyrics = (LyricsElement)panel.View!.FindById("lyr")!;

        var ids = lyrics.Menu().Select(r => r.Id).ToList();
        Assert.Equal(!inWindow, ids.Contains("lyrics.ownWindow"));

        // What the panel's skin asks for must arrive at the player.
        var host = panel.View.Session.Host;
        foreach (var command in new[] { "copyText", "lyrics", "lyricsWindow", "appMenu" })
            host.RunCommand(command, ["x"]);
        Assert.Equal(["copyText", "lyrics", "lyricsWindow", "appMenu"], main.Commands);
    });
}
