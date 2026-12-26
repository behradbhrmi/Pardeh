// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: IAppMenuHost.cs
// 
// ====================================================

using Pardeh.Core.Playback;
using Pardeh.Skinning.Runtime.Menus;

namespace Pardeh.UI.Menus;

/// <summary>An action of the app that takes no value and has no key command of its own.</summary>
internal enum AppAction
{

    AddFolder,

    RescanLibrary,

    OpenLibrary,

    ImportFromWindowsXp,

    ForgetAddresses,

    LoadAudioFile,

    NextAudioTrack,

    LoadSubtitleFile,

    VideoAdjustments,

    Equalizer,

    AddNamedMarker,

    PhoneTools,

    AddSkin,

    OpenSkinsFolder,

    SkinChooser,

    NowPlaying,

    ToggleEnhancements,

    ShowLyrics,

    LyricsWindow,

    KeyboardShortcuts,

    About,

    PlayerMenu,

    Minimize,

    Maximize,

    CloseWindow

}

/// <summary>A row the app names: a skin, a look, a recent address, a subtitle file.</summary>
internal sealed record MenuChoice(string Name, bool Chosen, Action Run)
{

    public bool Enabled { get; init; } = true;

    /// <summary>The key command whose key is shown beside the row.</summary>
    public string? Shortcut { get; init; }

}

/// <summary>A library job whose label says how it stands ("Clean Up Library (12)...").</summary>
internal sealed record LibraryJob(string Id, string Text, Action Run);

/// <summary>
///     What the app menus need from the player view. What is about playback alone goes straight to
///     <see cref="Player" />.
/// </summary>
internal interface IAppMenuHost
{

    MediaPlayer Player { get; }

    /// <summary>Android: rows marked <see cref="MenuEntry.DesktopOnly" /> are left out.</summary>
    bool Phone { get; }

    bool FullScreen { get; }

    bool FullMode { get; }

    /// <summary>One of the phone looks is showing (it has the playback tools sheet, and its own lyrics view).</summary>
    bool PhoneLook { get; }

    bool AlwaysOnTop { get; }

    bool HasDesktopWidget { get; }

    double Zoom { get; }

    // ---- Open ---------------------------------------------------------------------------------------

    IReadOnlyList<MenuChoice> RecentAddresses { get; }

    bool CanImportFromWindowsXp { get; }

    bool CanAdjustVideo { get; }

    /// <summary>The subtitle files next to the video and the subtitle tracks inside it.</summary>
    IReadOnlyList<MenuChoice> Subtitles { get; }

    // ---- Lyrics -------------------------------------------------------------------------------------

    bool LyricsOnStage { get; }

    bool LyricsWindowOpen { get; }

    // ---- View ---------------------------------------------------------------------------------------

    IReadOnlyList<MenuChoice> Looks { get; }

    /// <summary>The built-in full modes, to switch to.</summary>
    IReadOnlyList<MenuChoice> FullModeSkins { get; }

    /// <summary>The installed skin files.</summary>
    IReadOnlyList<MenuChoice> Skins { get; }

    IReadOnlyList<MenuChoice> WindowStyles { get; }

    /// <summary>The original full mode is showing, so its panes can be opened.</summary>
    bool EnhancementsAvailable { get; }

    bool EnhancementsShown { get; }

    /// <summary>Search, downloads and the looked-up songs.</summary>
    IReadOnlyList<LibraryJob> OnlineJobs { get; }

    /// <summary>Cleanup, checks and duplicates.</summary>
    IReadOnlyList<LibraryJob> CleanupJobs { get; }

    int CleanupWaiting { get; }

    /// <summary>"Undo ..." for the last file change, or null.</summary>
    LibraryJob? Undo { get; }

    void SetZoom(double zoom);

    /// <summary>Runs a key command, so the menu and its key do the same thing.</summary>
    void Command(string keyCommand);

    void Do(AppAction action);

    // ---- Playback, audio, video ---------------------------------------------------------------------

    void SetReplayGain(ReplayGainMode mode);

    void SetGapless(bool on);

    void SetResumeVideos(bool on);

    void SetAspect(string key);

    void RenameMarker(int index);

    void Lyrics(string action);

    void ShowEnhancement(string view);

    bool NowPlayingOption(string name);

    void ToggleNowPlayingOption(string name);

    // ---- The song and the library -------------------------------------------------------------------

    /// <summary>The song menu of what is playing, or empty when nothing is.</summary>
    IReadOnlyList<MenuEntry> PlayingSong();

}