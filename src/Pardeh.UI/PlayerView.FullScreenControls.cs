// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: PlayerView.FullScreenControls.cs
// 
// ====================================================

using Pardeh.UI.Rendering;

namespace Pardeh.UI;

/// <summary>What the full-screen controls ask of the window: dialogs, saved choices and the keymap.</summary>
internal sealed partial class PlayerView : IFullScreenHost
{

    AppSettings IFullScreenHost.Settings => AppSettings.Current;

    void IFullScreenHost.SaveSettings()
    {
        AppSettings.Current.Save();
    }

    /// <summary>The subtitle files next to the video, then the tracks inside it, as in the Captions and Subtitles menu.</summary>
    IReadOnlyList<FullScreenChoice> IFullScreenHost.SubtitleChoices()
    {
        // The list is made when its menu opens; what is chosen is asked for each time it is drawn.
        var choices = new List<FullScreenChoice>();
        foreach (var path in SubtitleFilesNextToMedia())
            choices.Add(new FullScreenChoice(Path.GetFileName(path),
                () => _player.ShowSubtitles && _player.EmbeddedSubtitle is null &&
                      string.Equals(_player.Subtitles?.Path, path, StringComparison.OrdinalIgnoreCase),
                () =>
                {
                    if (_player.LoadSubtitles(path))
                        _player.ShowSubtitles = true;
                    else
                        ShowMessage("No subtitles could be read from that file.");
                }));

        foreach (var track in _player.SubtitleTracks)
            choices.Add(new FullScreenChoice(track.Label,
                () => _player.ShowSubtitles && _player.EmbeddedSubtitle == track,
                async () =>
                {
                    if (!await SelectSubtitleTrack(track))
                        ShowMessage("No subtitles could be read from that track.");
                }));

        return choices;
    }

    void IFullScreenHost.LoadSubtitleFile()
    {
        LoadSubtitleFile();
    }

    void IFullScreenHost.LoadAudioFile()
    {
        LoadAudioFile();
    }

    void IFullScreenHost.SetAspect(string key)
    {
        SetAspect(key);
    }

    void IFullScreenHost.RunCommand(string command)
    {
        RunKeyCommand(command);
    }

    void IFullScreenHost.NameMarker()
    {
        _ = NameMarker(null);
    }

    string? IFullScreenHost.KeyText(string command)
    {
        return Keymaps.KeyText(command);
    }

    void IFullScreenHost.ExitFullScreen()
    {
        SetFullScreen(false);
    }

}