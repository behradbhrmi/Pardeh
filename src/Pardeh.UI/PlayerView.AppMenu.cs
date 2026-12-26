// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: PlayerView.AppMenu.cs
// 
// ====================================================

using Avalonia.Controls;
using Avalonia.Threading;
using Pardeh.Core.Input;
using Pardeh.Core.Playback;
using Pardeh.Skinning.Runtime;
using Pardeh.Skinning.Runtime.Menus;
using Pardeh.UI.FullMode;
using Pardeh.UI.Menus;

namespace Pardeh.UI;

/// <summary>The player view's side of <see cref="AppMenus" />.</summary>
internal sealed partial class PlayerView : IAppMenuHost
{

    private bool _quickPanelDismisses;

    MediaPlayer IAppMenuHost.Player => _player;

    bool IAppMenuHost.Phone => OperatingSystem.IsAndroid();

    bool IAppMenuHost.FullScreen => _fullScreen;

    bool IAppMenuHost.FullMode => IsFullMode;

    bool IAppMenuHost.PhoneLook => PhoneSkin.IsPhoneKey(CurrentFullModeKey()) && IsFullMode;

    bool IAppMenuHost.AlwaysOnTop => AppSettings.Current.AlwaysOnTop;

    bool IAppMenuHost.HasDesktopWidget => MiniWidgetToggle is not null;

    double IAppMenuHost.Zoom => AppSettings.Current.SkinZoom;

    void IAppMenuHost.SetZoom(double zoom)
    {
        AppSettings.Current.SkinZoom = zoom;
        AppSettings.Current.Save();
    }

    void IAppMenuHost.Command(string keyCommand)
    {
        RunKeyCommand(keyCommand);
    }

    void IAppMenuHost.Do(AppAction action)
    {
        switch (action)
        {
            case AppAction.AddFolder:
                AddFolderToLibrary();

                break;
            case AppAction.RescanLibrary:
                _ = _library.ScanAsync();

                break;
            case AppAction.OpenLibrary:
                ShowFullModePane("library");

                break;
            case AppAction.ImportFromWindowsXp:
                ImportFromWindowsXp();

                break;
            case AppAction.ForgetAddresses:
                ForgetAddresses();

                break;
            case AppAction.LoadAudioFile:
                LoadAudioFile();

                break;
            case AppAction.NextAudioTrack:
                CycleAudioTrack();

                break;
            case AppAction.LoadSubtitleFile:
                LoadSubtitleFile();

                break;
            case AppAction.VideoAdjustments:
                ShowVideoAdjustments();

                break;
            case AppAction.Equalizer:
                ShowEffects();

                break;
            case AppAction.AddNamedMarker:
                _ = NameMarker(null);

                break;
            case AppAction.PhoneTools:
                ShowPhoneTools();

                break;
            case AppAction.AddSkin:
                ChooseSkinWithDialog();

                break;
            case AppAction.OpenSkinsFolder:
                SkinLibrary.OpenUserFolder();

                break;
            case AppAction.SkinChooser:
                ShowFullModePane("skins");

                break;
            case AppAction.NowPlaying:
                ShowFullModePane("now");

                break;
            case AppAction.ToggleEnhancements:
                _session?.MediaCenter.SetMember("showSettings", !((IAppMenuHost)this).EnhancementsShown);

                break;
            case AppAction.ShowLyrics:
                ToggleLyricsView();

                break;
            case AppAction.LyricsWindow:
                ToggleLyricsWindow();

                break;
            case AppAction.KeyboardShortcuts:
                ShowSettingsPage("Keyboard");

                break;
            case AppAction.About:
                ShowAbout();

                break;
            case AppAction.PlayerMenu: // posted: the menu it was chosen from has to close first
                Dispatcher.UIThread.Post(ShowAppMenu);

                break;
            case AppAction.Minimize:
                WindowState = WindowState.Minimized;

                break;
            case AppAction.Maximize:
                ToggleMaximize();

                break;
            case AppAction.CloseWindow:
                Close();

                break;
        }
    }

    IReadOnlyList<MenuChoice> IAppMenuHost.RecentAddresses =>
        AppSettings.Current.RecentAddresses
            .Select(address => new MenuChoice(Short(address), false, () => _ = OpenAddress(address))).ToList();

    bool IAppMenuHost.CanImportFromWindowsXp => Platform.WmpImport is not null;

    void IAppMenuHost.SetReplayGain(ReplayGainMode mode)
    {
        _player.ReplayGain = mode;
        AppSettings.Current.ReplayGain = mode.ToString();
        AppSettings.Current.Save();
    }

    void IAppMenuHost.SetGapless(bool on)
    {
        _player.Gapless = on;
        AppSettings.Current.Gapless = on;
        AppSettings.Current.Save();
    }

    void IAppMenuHost.SetResumeVideos(bool on)
    {
        _player.ResumeVideos = on;
        AppSettings.Current.ResumeVideos = on;
        AppSettings.Current.Save();
    }

    void IAppMenuHost.SetAspect(string key)
    {
        SetAspect(key);
    }

    // The quick panel is not laid over the full screen, and a skin has none.
    bool IAppMenuHost.CanAdjustVideo => _player.HasVideo && IsFullMode && !_fullScreen;

    IReadOnlyList<MenuChoice> IAppMenuHost.Subtitles
    {
        get
        {
            var choices = SubtitleFilesNextToMedia().Select(path => new MenuChoice(Path.GetFileName(path),
                string.Equals(_player.Subtitles?.Path, path, StringComparison.OrdinalIgnoreCase), () =>
                {
                    if (_player.LoadSubtitles(path))
                        _player.ShowSubtitles = true;
                    else
                        ShowMessage("No subtitles could be read from that file.");
                })).ToList();
            choices.AddRange(_player.SubtitleTracks.Select(track => new MenuChoice("Embedded: " + track.Label,
                _player.EmbeddedSubtitle == track, async () =>
                {
                    if (!await SelectSubtitleTrack(track))
                        ShowMessage("No subtitles could be read from that track.");
                })));

            return choices;
        }
    }

    void IAppMenuHost.RenameMarker(int index)
    {
        _ = NameMarker(index);
    }

    bool IAppMenuHost.LyricsOnStage => AppSettings.Current.LyricsOnStage;

    bool IAppMenuHost.LyricsWindowOpen => _lyricsWindow is not null;

    void IAppMenuHost.Lyrics(string action)
    {
        LyricsCommand([action]);
    }

    IReadOnlyList<MenuChoice> IAppMenuHost.Looks => FullModeLooks.Select(look =>
        new MenuChoice(look.Name, AppSettings.Current.FullModeLook == look.Key, () => SetFullModeLook(look.Key))
        {
            Enabled = look.Key != "wmp9" || _wmpResources is not null
        }).ToList();

    IReadOnlyList<MenuChoice> IAppMenuHost.FullModeSkins => BuiltInFullModes().Select(look =>
        new MenuChoice(look.Name + " (full mode)", IsFullMode && CurrentFullModeKey() == look.Key, () =>
        {
            SetFullModeLook(look.Key);
            LoadFullMode();
        })).ToList();

    IReadOnlyList<MenuChoice> IAppMenuHost.Skins => SkinLibrary.Discover().Select(path =>
        new MenuChoice(Path.GetFileNameWithoutExtension(path),
            string.Equals(path, _session?.Package.SourcePath, StringComparison.OrdinalIgnoreCase),
            () => LoadSkin(path))).ToList();

    IReadOnlyList<MenuChoice> IAppMenuHost.WindowStyles => WindowStyles.Select(entry =>
        new MenuChoice(entry.Name, IsFullMode && CurrentWindowStyle == entry.Style, () => SetWindowStyle(entry.Style))
        {
            Shortcut = entry.Style switch
            {
                WindowStyle.TitleBar => KeyCmd.TitleBar, WindowStyle.Bars => KeyCmd.BarsStyle, _ => null
            }
        }).ToList();

    bool IAppMenuHost.EnhancementsAvailable => IsFullMode && _session?.Package.SourcePath == OriginalFullModeSource;

    bool IAppMenuHost.EnhancementsShown =>
        ((IAppMenuHost)this).EnhancementsAvailable && SkinValue.ToBool(_session!.MediaCenter.GetMember("showSettings"));

    void IAppMenuHost.ShowEnhancement(string view)
    {
        if (!IsFullMode)
            LoadFullMode();
        _session?.ShowEnhancement(view);
    }

    bool IAppMenuHost.NowPlayingOption(string name)
    {
        return _session is { } session && SkinValue.ToBool(session.MediaCenter.GetMember(name));
    }

    void IAppMenuHost.ToggleNowPlayingOption(string name)
    {
        _session?.MediaCenter.SetMember(name, !((IAppMenuHost)this).NowPlayingOption(name));
    }

    IReadOnlyList<MenuEntry> IAppMenuHost.PlayingSong()
    {
        return _player.CurrentMedia is { } media && _session is { CurrentView: { } view } session
            ? SongMenu.Build(session, view, new SongTarget(media, SongPlace.NowPlaying, () => { }, () => { }))
            : [];
    }

    IReadOnlyList<LibraryJob> IAppMenuHost.OnlineJobs => _changes is null || _cleanup is null ? [] : OnlineJobs();

    IReadOnlyList<LibraryJob> IAppMenuHost.CleanupJobs => CleanupJobs();

    int IAppMenuHost.CleanupWaiting => _cleanup is { Store.ShowBadges: true } cleanup ? cleanup.Pending().Count : 0;

    LibraryJob? IAppMenuHost.Undo => UndoJob();

    private void ShowAppMenu()
    {
        OpenEntries(AppMenus.App(this));
    }

    /// <summary>The rows of a menu the skins and the window frame ask for by name.</summary>
    private IReadOnlyList<MenuEntry> NamedMenu(string name)
    {
        return name.ToLowerInvariant() switch
        {
            // No name: the whole menu bar (the full-mode "Show menu bar" button).
            "" => AppMenus.BarNames.Select(bar => MenuEntry.Submenu("bar." + bar, bar, AppMenus.Bar(this, bar)))
                .ToList(),
            "app" => AppMenus.App(this),
            "nowplayingoptions" => _session is null ? [] : AppMenus.NowPlayingOptions(this),
            var bar => AppMenus.Bar(this, bar)
        };
    }

    /// <summary>A page of full mode, from a skin too.</summary>
    private void ShowFullModePane(string pane)
    {
        if (!IsFullMode)
            LoadFullMode();
        ShowPane(pane);
    }

    private void ShowVideoAdjustments()
    {
        if (_session?.Package.SourcePath == OriginalFullModeSource)
        {
            _session.ShowEnhancement("VideoSettingsView");
        }
        else if (((IAppMenuHost)this).PhoneLook)
        {
            ShowPane("skins");
        }
        else if (_quickPanel is not { IsVisible: true, Tab: "video" })
        {
            ToggleQuickPanel("video");
            // Ember has a button that closes its panel; elsewhere Esc or a press on the player does.
            _quickPanelDismisses = CurrentFullModeKey() != "ember";
        }
    }

    /// <summary>Closes the video panel opened from a menu, where the look has no button for it. False when it is not open.</summary>
    private bool DismissQuickPanel()
    {
        if (!_quickPanelDismisses || _quickPanel is not { IsVisible: true })
            return false;
        _quickPanelDismisses = false;
        CloseQuickPanel();

        return true;
    }

}