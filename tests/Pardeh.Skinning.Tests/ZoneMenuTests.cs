// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: ZoneMenuTests.cs
// 
// ====================================================

using System.Text;
using Pardeh.Core.LyricsKit;
using Pardeh.Core.Playback;
using Pardeh.Skinning.Model;
using Pardeh.Skinning.Runtime;
using Pardeh.Skinning.Runtime.Elements;
using Pardeh.Skinning.Runtime.Menus;
using Pardeh.Skinning.Wmp;
using Pardeh.UI.FullMode;

namespace Pardeh.Skinning.Tests;

/// <summary>Which part of a skin is under a right-click.</summary>
public sealed class ZoneMenuTests
{
    private const string Skin = """
        <THEME><VIEW width="400" height="300">
          <SUBVIEW width="400" height="300">
            <WMPEFFECTS id="vis" left="0" top="0" width="200" height="100"/>
            <TEXT id="title" left="210" top="10" width="150" height="20" value="wmpprop:player.currentMedia ? player.currentMedia.name : 'Nothing'"/>
            <TEXT id="status" left="210" top="40" width="150" height="20" value="wmpprop:player.status"/>
            <SUBVIEW id="cover" left="210" top="70" width="60" height="60" backgroundImage="WMPImage_AlbumArtLarge"/>
            <SEEKSLIDER id="seek" left="0" top="200" width="300" height="20"/>
            <VOLUMESLIDER id="volume" left="0" top="240" width="100" height="20"/>
          </SUBVIEW>
        </VIEW></THEME>
        """;

    private static (SkinSession Session, MediaPlayer Player, FakeEngine Engine) Start()
    {
        var package = WmzLoader.FromFiles(new() { ["t.wms"] = Encoding.UTF8.GetBytes(Skin) }, "memory://zones");
        var (session, player, engine, _) = TestSkins.Start(package);
        return (session, player, engine);
    }

    private static MenuZone? Zone(SkinSession session, double x, double y) => MenuZones.Find(session.CurrentView!, x, y)?.Zone;

    [Fact]
    public void Sliders_pictures_and_the_playing_songs_title_and_cover_are_zones()
    {
        var (session, player, engine) = Start();
        // With nothing open there is no song and no seeking.
        Assert.Null(Zone(session, 250, 20));
        Assert.Equal(MenuZone.Volume, Zone(session, 50, 250));
        Assert.Equal(MenuZone.Visualization, Zone(session, 100, 50));

        player.CurrentPlaylist.Add(new MediaItem("/m/a.mp3"));
        player.PlayItem(0);
        session.Tick(TimeSpan.FromSeconds(1));
        Assert.Equal(MenuZone.NowPlaying, Zone(session, 250, 20));
        Assert.Equal(MenuZone.NowPlaying, Zone(session, 230, 100));
        Assert.Null(Zone(session, 250, 50)); // another text, bound to something else
        Assert.Null(Zone(session, 390, 290)); // the background
        Assert.Equal(MenuZone.Seek, Zone(session, 100, 210));

        engine.VideoSize = (320, 240);
        Assert.Equal(MenuZone.Video, Zone(session, 100, 50));
    }

    [Fact]
    public void A_zone_gives_the_point_in_its_own_coordinates_and_the_seek_bar_the_time_there()
    {
        var (session, player, _) = Start();
        player.CurrentPlaylist.Add(new MediaItem("/m/a.mp3"));
        player.PlayItem(0);
        session.Tick(TimeSpan.FromSeconds(1));
        var zone = MenuZones.Find(session.CurrentView!, 150, 210)!;
        Assert.Equal((150.0, 10.0), (zone.X, zone.Y));
        var seek = Assert.IsType<SliderElement>(zone.Element);
        Assert.InRange(seek.ValueAt(zone.X, zone.Y), player.Duration * 0.45, player.Duration * 0.55);
    }

    public static TheoryData<string> Looks => ["ember", "aero10", "luna", "horizon"];

    /// <summary>Pardeh's own looks must be found as written: their sliders, title and cover.</summary>
    [Theory]
    [MemberData(nameof(Looks))]
    public void The_built_in_looks_have_a_seek_bar_a_volume_and_a_song_to_right_click(string look) => TestPlatform.OnUiThread(() =>
    {
        var package = look switch
        {
            "ember" => EmberSkin.Build(),
            "aero10" => TenSkin.Build(),
            "horizon" => HorizonSkin.Build(),
            _ => FullModeDesigner.Build(FullModeDesign.All.First(d => d.Key == look)),
        };
        var (session, player, _, _) = TestSkins.Start(package);
        player.CurrentPlaylist.Add(new MediaItem("/m/a.mp3"));
        player.PlayItem(0);
        session.Tick(TimeSpan.FromSeconds(1));
        var view = session.CurrentView!;

        var found = new HashSet<MenuZone>();
        for (var y = 2.0; y < view.Root.Height; y += 5)
        {
            for (var x = 2.0; x < view.Root.Width; x += 8)
            {
                if (MenuZones.Find(view, x, y) is { } zone)
                    found.Add(zone.Zone);
            }
        }

        foreach (var wanted in new[] { MenuZone.Seek, MenuZone.Volume, MenuZone.NowPlaying })
            Assert.True(found.Contains(wanted), $"{look}: no {wanted} zone; found {string.Join(", ", found)}");
    });

    [Fact]
    public void The_lyrics_menu_can_copy_and_offers_its_own_window_only_where_there_is_one()
    {
        const string wms = """<THEME><VIEW width="300" height="400"><LYRICS id="lyr" width="300" height="400"/></VIEW></THEME>""";
        var package = WmzLoader.FromFiles(new() { ["t.wms"] = Encoding.UTF8.GetBytes(wms) }, "memory://lyrics-menu");
        var (session, _, _, host) = TestSkins.Start(package);
        var lyrics = (LyricsElement)session.CurrentView!.FindById("lyr")!;

        var rows = lyrics.Menu();
        Assert.False(rows.Single(r => r.Id == "lyrics.copy").Enabled); // no lyrics: nothing to copy
        Assert.DoesNotContain(rows, r => r.Id == "lyrics.ownWindow");
        Assert.Equal("zone.playerMenu", rows[^1].Id);

        session.CanShowLyricsWindow = () => true;
        var window = lyrics.Menu().Single(r => r.Id == "lyrics.ownWindow");
        Assert.True(window.DesktopOnly);
        window.Run!();
        Assert.Contains("lyricsWindow", host.Commands);
    }
}
