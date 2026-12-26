// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: AppMenus.Zones.cs
// 
// ====================================================

using Pardeh.Core.Input;
using Pardeh.Core.Playback;
using Pardeh.Skinning.Runtime.Menus;

namespace Pardeh.UI.Menus;

/// <summary>The visualization right-clicked.</summary>
/// <param name="Styles">Every style it can show; the chosen one is marked.</param>
/// <param name="Automatic">When it changes on its own, or empty where it never does.</param>
internal sealed record VisualizationTarget(
    IReadOnlyList<MenuChoice> Styles,
    Action Next,
    Action Previous,
    IReadOnlyList<MenuChoice> Automatic);

/// <summary>
///     The menus of parts of the player. Each ends with "Player Menu...", which opens the app menu in its place: as a
///     submenu it would put that menu's own submenus a level too deep.
/// </summary>
internal static partial class AppMenus
{

    private static IReadOnlyList<MenuEntry> Zone(IAppMenuHost host, IEnumerable<MenuEntry> rows)
    {
        return Done(host, rows.Concat([Sep, Act(host, "zone.playerMenu", "Player Menu...", AppAction.PlayerMenu)]));
    }

    public static IReadOnlyList<MenuEntry> VideoZone(IAppMenuHost host)
    {
        return Zone(host,
        [
            Transport(host)[0],
            FullScreen(host),
            Sep,
            Aspect(host),
            Crop(host),
            Adjustments(host),
            SavePicture(host),
            Sep,
            AudioTracks(host),
            Subtitles(host),
            Sep,
            Speed(host)
        ]);
    }

    public static IReadOnlyList<MenuEntry> VisualizationZone(IAppMenuHost host, VisualizationTarget target)
    {
        var rows = new List<MenuEntry>
        {
            FullScreen(host),
            Sep,
            Sub("menu.vizStyle", "Style", Choices("viz.style", target.Styles)),
            Item("viz.next", "Next", target.Next),
            Item("viz.previous", "Previous", target.Previous),
            Sub("menu.vizAuto", "Change Automatically", Choices("viz.auto", target.Automatic))
        };

        return Zone(host, rows);
    }

    /// <param name="at">The time the pointer is on, in seconds.</param>
    public static IReadOnlyList<MenuEntry> SeekZone(IAppMenuHost host, double at)
    {
        var player = host.Player;
        var time = MediaPlayer.FormatTime(at);

        return Zone(host,
        [
            Item("seek.jumpHere", $"Jump to {time}", () => player.JumpTo(at)),
            Item("seek.markerHere", $"Add Marker at {time}", () => player.AddMarker(at: at)),
            Item("seek.setA", $"Set A at {time}", () => player.SetSectionStart(at)),
            Item("seek.setB", $"Set B at {time}", () => player.SetSectionEnd(at),
                enabled: player.LoopStart is { } a && at >= a + 0.5),
            Sep,
            Key(host, "playback.jump", "Jump to Time...", KeyCmd.JumpToTime, player.CurrentMedia is not null),
            Sub("menu.markers", "Markers", Markers(host)),
            Item("seek.clearSection", "Clear A-B", player.ClearSectionLoop, enabled: player.LoopStart is not null)
        ]);
    }

    public static IReadOnlyList<MenuEntry> VolumeZone(IAppMenuHost host)
    {
        var player = host.Player;
        var sound = player.Equalizer;

        // "Auto Volume Leveling" is a row of its own here, so the submenu holds the three modes alone.
        return Zone(host,
        [
            Check("audio.mute", "Mute", player.Mute, () => player.Mute = !player.Mute, KeyCmd.Mute),
            Sep,
            Sub("menu.levelling", "Volume Levelling", LevellingRows(host).Where(r => r.Id != "levelling.auto")),
            Check("levelling.auto", "Auto Volume Leveling", sound.AutoVolume,
                () => sound.AutoVolume = !sound.AutoVolume),
            Item("audio.equalizer", "Equalizer...", () => host.Do(AppAction.Equalizer), KeyCmd.Effects)
        ]);
    }

    /// <summary>The playing song, on its title or cover.</summary>
    public static IReadOnlyList<MenuEntry> NowPlayingZone(IAppMenuHost host)
    {
        var song = host.PlayingSong();

        return song.Count == 0 ? App(host) : Zone(host, song);
    }

    /// <summary>The window's title bar (desktop).</summary>
    public static IReadOnlyList<MenuEntry> TitleBarZone(IAppMenuHost host, bool maximized)
    {
        return Zone(host,
        [
            Act(host, "window.minimize", "Minimize", AppAction.Minimize),
            Act(host, "window.maximize", maximized ? "Restore" : "Maximize", AppAction.Maximize),
            Sep,
            AlwaysOnTop(host),
            WindowStyleMenu(host),
            SizeMenu(host),
            Sep,
            Act(host, "window.close", "Close", AppAction.CloseWindow)
        ]);
    }

}