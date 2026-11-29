using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Pardeh.Skinning.Runtime;
using Pardeh.Skinning.Runtime.Elements;
using Pardeh.Skinning.Runtime.Menus;
using Pardeh.UI.Rendering;

namespace Pardeh.UI;

/// <summary>Context menus built from <see cref="MenuEntry"/> rows.</summary>
internal sealed partial class PlayerView
{
    public void ShowMenu(SkinView view, IReadOnlyList<MenuEntry> entries) => OpenEntries(entries);

    private void OpenEntries(IReadOnlyList<MenuEntry> entries) => OpenEntries(entries, _canvas);

    private void OpenEntries(IReadOnlyList<MenuEntry> entries, Control target) => OpenTracked(BuildMenu(entries), target);

    // ---- Zones of the player --------------------------------------------------------------------------

    /// <summary>A right-click that no element or zone took: the app menu, and over a full screen video the video's.</summary>
    private void ShowSurfaceMenu()
    {
        if (_fullScreen && _player.HasVideo)
            OpenEntries(Menus.AppMenus.VideoZone(this));
        else
            ShowAppMenu();
    }

    private bool ShowZoneMenu(ZoneHit zone)
    {
        IReadOnlyList<MenuEntry> entries;
        switch (zone.Zone)
        {
            case MenuZone.Video:
                entries = Menus.AppMenus.VideoZone(this);
                break;
            case MenuZone.Visualization when zone.Element is EffectsElement effects:
                entries = Menus.AppMenus.VisualizationZone(this, Visualization(effects));
                break;
            case MenuZone.Seek when zone.Element is SliderElement seek:
                entries = Menus.AppMenus.SeekZone(this, seek.ValueAt(zone.X, zone.Y));
                break;
            case MenuZone.Volume:
                entries = Menus.AppMenus.VolumeZone(this);
                break;
            case MenuZone.NowPlaying:
                entries = Menus.AppMenus.NowPlayingZone(this);
                break;
            default:
                return false;
        }

        OpenEntries(entries);
        return true;
    }

    private Menus.VisualizationTarget Visualization(EffectsElement effects)
    {
        // The phone looks take the style from VizDirector (saved, with automatic changes); the others from the element.
        if (effects.HasPicker)
        {
            var glass = string.Equals(effects.GetString("palette"), "glass", StringComparison.OrdinalIgnoreCase);
            var names = glass ? VizStyles.Glass.Select(s => s.Name) : VisualizationCatalog.All.Select(v => v.Title);
            var current = glass ? VizDirector.GlassCurrent : VizDirector.ClassicCurrent;
            void Changed() => _vizPicker?.Refresh();
            return new Menus.VisualizationTarget(
                names.Select((name, i) => new Menus.MenuChoice(name, i == current, () =>
                {
                    VizDirector.Pick(glass, i);
                    Changed();
                })).ToList(),
                () => { VizDirector.Step(glass, 1); Changed(); },
                () => { VizDirector.Step(glass, -1); Changed(); },
                new[] { ("off", "Never"), ("track", "With Every Track"), ("cycle", $"Every {VizDirector.CycleSeconds:0} Seconds") }
                    .Select(mode => new Menus.MenuChoice(mode.Item2, AppSettings.Current.VizAuto == mode.Item1, () =>
                    {
                        AppSettings.Current.VizAuto = mode.Item1;
                        AppSettings.Current.Save();
                    })).ToList());
        }

        return new Menus.VisualizationTarget(
            VisualizationCatalog.All.Select((v, i) => new Menus.MenuChoice(v.Title, effects.EffectIndex == i, () => effects.SelectEffect(i))).ToList(),
            () => effects.InvokeMember("next", []),
            () => effects.InvokeMember("previous", []),
            []);
    }

    private ContextMenu BuildMenu(IReadOnlyList<MenuEntry> entries)
    {
        Action<IReadOnlyList<MenuEntry>>? openPage = null;
        if (OperatingSystem.IsAndroid())
        {
            entries = MenuEntries.ForPhone(entries);
            // The next page is posted: the menu that was tapped has to close first.
            openPage = children => Dispatcher.UIThread.Post(() => OpenEntries(children));
        }

        return new ContextMenu { ItemsSource = MenuRenderer.Build(entries, openPage) };
    }

    // ---- Menus of Ember's panels ----------------------------------------------------------------------

    void IEmberHost.ShowSongMenu(Pardeh.Core.Playback.MediaItem item, SongPlace place, Action play, Action remove, Action? moveUp, Action? moveDown)
    {
        if (_session is { CurrentView: { } view } session)
            ShowMenu(view, SongMenu.Build(session, view, new SongTarget(item, place, play, remove) { MoveUp = moveUp, MoveDown = moveDown }));
    }

    void IEmberHost.ShowGroupMenu(IReadOnlyList<Pardeh.Core.Playback.MediaItem> items, string? playlist, Action<string?>? playlistChanged)
    {
        if (_session is { CurrentView: { } view } session)
            ShowMenu(view, GroupMenu.Build(session, view, new GroupTarget(items) { Playlist = playlist, PlaylistChanged = playlistChanged }));
    }

    void IEmberHost.ShowQueueMenu()
    {
        if (_session is { CurrentView: { } view } session)
            ShowMenu(view, QueueMenu.Build(session, view));
    }

    /// <summary>Go to Artist / Go to Album ("artist" or "album"): the library, open at that group.</summary>
    private void GoToGroup(string kind, string name)
    {
        // The panels laid over the skin would cover the library.
        if (_libraryPanel is not null)
            _libraryPanel.IsVisible = false;
        if (_queuePanel is not null)
            _queuePanel.IsVisible = false;
        ShowFullModePane("library");
        if (((Menus.IAppMenuHost)this).PhoneLook)
        {
            // The touch library is laid over the page on a coming tick: it takes the group then.
            _pendingGroup = (kind, name);
            return;
        }

        _session?.CurrentView?.Elements.OfType<Pardeh.Skinning.Runtime.Elements.LibraryElement>().FirstOrDefault()?.RevealGroup(kind, name);
    }

    private (string Kind, string Name)? _pendingGroup;

    private void ShowProperties(Pardeh.Core.Playback.MediaItem item, Pardeh.Core.Library.LibraryItem? stored)
    {
        long? size = null;
        try
        {
            if (File.Exists(item.Source))
                size = new FileInfo(item.Source).Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        ShowMessage(SongProperties.Describe(item, stored, size));
    }

    private async Task AddFilesToQueue()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions { Title = "Add files to the queue", AllowMultiple = true });
        var paths = files.Select(f => PickedPaths.Of(f)).OfType<string>().ToList();
        if (paths.Count == 0)
            return;
        var wasEmpty = _player.CurrentPlaylist.Count == 0;
        // A playlist file adds its songs.
        _player.Enqueue(Pardeh.Core.Library.PlaylistFormats.Expand(paths));
        if (wasEmpty && _player.CurrentMedia is null && _player.CurrentPlaylist.Count > 0)
            _player.PlayItem(0);
    }

    private async Task ExportPlaylist(string name)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
        {
            Title = "Export the playlist",
            SuggestedFileName = name + ".m3u8",
            DefaultExtension = "m3u8",
            FileTypeChoices = [new Avalonia.Platform.Storage.FilePickerFileType("Playlist") { Patterns = ["*.m3u8"] }],
        });
        if (file is null)
            return;
        try
        {
            // The stored file as it is: it lists full paths, so it works from anywhere on this computer.
            var content = await File.ReadAllBytesAsync(_playlists.FilePath(name));
            await using var target = await file.OpenWriteAsync();
            target.SetLength(0);
            await target.WriteAsync(content);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            ShowMessage("The playlist could not be exported. " + ex.Message);
        }
    }

    /// <summary>The context menus <see cref="SnapshotMenu"/> can render by name, or null.</summary>
    private object[]? SnapshotContextMenu(string name)
    {
        if (_session is not { CurrentView: { } view } session)
            return null;
        var items = _player.CurrentPlaylist.Items;
        IReadOnlyList<MenuEntry>? entries = name.ToLowerInvariant() switch
        {
            "song" when items.Count > 0 => SongMenu.Build(session, view, new SongTarget(items[^1], SongPlace.Queue, () => { }, () => { })),
            "queue" => QueueMenu.Build(session, view, () => { }),
            "app" => Menus.AppMenus.App(this),
            "group" => GroupMenu.Build(session, view, new GroupTarget(items.ToList()) { Playlist = "My Playlist" }),
            _ => null,
        };
        return entries is null ? null : MenuRenderer.Build(entries);
    }

    private async void CopyText(string text)
    {
        if (text.Length > 0 && Top?.Clipboard is { } clipboard)
            await clipboard.SetTextAsync(text);
    }
}
