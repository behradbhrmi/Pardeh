using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Pardeh.Skinning.Runtime;
using Pardeh.Skinning.Runtime.Menus;
using Pardeh.UI.Rendering;

namespace Pardeh.UI;

/// <summary>Context menus built from <see cref="MenuEntry"/> rows.</summary>
internal sealed partial class PlayerView
{
    public void ShowMenu(SkinView view, IReadOnlyList<MenuEntry> entries) => OpenEntries(entries);

    private void OpenEntries(IReadOnlyList<MenuEntry> entries)
    {
        // The next page is posted: the menu that was tapped has to close first.
        Action<IReadOnlyList<MenuEntry>>? openPage = OperatingSystem.IsAndroid()
            ? children => Dispatcher.UIThread.Post(() => OpenEntries(children))
            : null;
        OpenTracked(new ContextMenu { ItemsSource = MenuRenderer.Build(entries, openPage) }, _canvas);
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
