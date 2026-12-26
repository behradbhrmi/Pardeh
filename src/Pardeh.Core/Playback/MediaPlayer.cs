// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Core
// 
// > FileName: MediaPlayer.cs
// 
// ====================================================

using System.Globalization;
using Pardeh.Core.Library;

namespace Pardeh.Core.Playback;

/// <summary>
///     The player: playlist, transport state machine and settings on top of an <see cref="IPlaybackEngine" />.
///     All members must be used from one (UI) thread; engine callbacks are marshalled to it.
/// </summary>
public sealed partial class MediaPlayer : IDisposable
{

    private const double ScanSpeed = 5.0; // seconds of media per second while scanning

    /// <summary>The play speeds offered in menus (Play › Play Speed).</summary>
    public static readonly double[] RatePresets = [0.25, 0.5, 0.75, 1, 1.25, 1.5, 1.75, 2, 2.5, 3, 4];

    private static readonly string[] FolderArtNames =
        ["folder.jpg", "AlbumArtSmall.jpg", "cover.jpg", "front.jpg", "folder.png", "cover.png"];

    private readonly SynchronizationContext? _context;

    private readonly IPlaybackEngine _engine;

    private readonly IMediaInfoReader _infoReader;

    private double _balance;


    private MediaItem? _crossfadedFrom;

    private bool _mute;

    /// <summary>The language chosen last ("Persian"); later items (the next episode) start with it when they have it.</summary>
    private string? _preferredAudio;

    /// <summary>The track chosen last ("Persian"); later videos (the next episode) start with it when they have it.</summary>
    private string? _preferredSubtitle;

    private double _rate = 1;

    private PlayState _stateBeforeScan;

    private CancellationTokenSource? _subtitleLoad;

    /// <summary>This item's subtitles have been decided (a track or a file was loaded or asked for).</summary>
    private bool _subtitlesSettled;

    private double _volume = 50;

    public MediaPlayer(IPlaybackEngine engine, IMediaInfoReader infoReader)
    {
        _engine = engine;
        _infoReader = infoReader;
        _context = SynchronizationContext.Current;
        _engine.PlaybackEnded += OnEnginePlaybackEnded;
        _engine.AdvancedToNext += OnEngineAdvanced;
        _engine.Volume = (float)(_volume / 100);
        CurrentPlaylist.Changed += (_, _) => PlaylistChanged?.Invoke(this, EventArgs.Empty);
        SetStatus("Ready");
        SetPlayState(PlayState.Ready);
    }

    public Playlist CurrentPlaylist { get; } = new("Now Playing");

    public MediaItem? CurrentMedia { get; private set; }

    public EqualizerSettings Equalizer => _engine.Equalizer;

    /// <summary>Video Settings: brightness, contrast, hue, saturation (applied when drawing frames).</summary>
    public VideoSettings Video { get; } = new();

    public PlayState PlayState { get; private set; } = PlayState.Undefined;

    public OpenState OpenState { get; private set; } = OpenState.Undefined;

    public string Status { get; private set; } = string.Empty;

    /// <summary>Subtitles of the current item (a sidecar .srt / .vtt / .ass, or one loaded by hand), or null.</summary>
    public Subtitles? Subtitles { get; private set; }

    /// <summary>Play › Captions and Subtitles: show them when there are any.</summary>
    public bool ShowSubtitles { get; set; } = true;

    /// <summary>The subtitle text to show now, or null.</summary>
    public string? CurrentSubtitle =>
        ShowSubtitles && Subtitles is { } subtitles
            ? subtitles.TextAt(TimeSpan.FromSeconds(CurrentPosition) + AudioDelay - SubtitleDelay)
            : null;

    /// <summary>The subtitle tracks inside the current video (they appear a moment after it opens).</summary>
    public IReadOnlyList<SubtitleTrack> SubtitleTracks => _engine.SubtitleTracks;

    /// <summary>The embedded track whose cues are showing, or null (none, or a subtitle file).</summary>
    public SubtitleTrack? EmbeddedSubtitle { get; private set; }

    /// <summary>The loading of the track taken by itself, once it has started (for tests).</summary>
    public Task? DefaultSubtitleLoad { get; private set; }

    /// <summary>Audio tracks of the current item: languages inside the file, plus separate audio files (dubs).</summary>
    public IReadOnlyList<AudioTrack> AudioTracks => _engine.AudioTracks;

    public int CurrentAudioTrack => _engine.CurrentAudioTrack;

    /// <summary>Chapters of the current item (valid once <see cref="CurrentMediaChanged" /> has fired).</summary>
    public IReadOnlyList<Chapter> Chapters => _engine.Chapters;

    /// <summary>Play speed: 0.25 – 4 (1 = normal), pitch kept. Stays for the following items, as in the classic player.</summary>
    public double Rate
    {
        get => _rate;

        set
        {
            var rate = Math.Round(Math.Clamp(value, 0.25, 4), 3);

            if (Math.Abs(rate - _rate) < 1e-6)
                return;
            _rate = rate;
            _engine.Rate = rate;
            SetStatus(FormattableString.Invariant($"Play speed {rate:0.##}×"));
            RateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>0 – 100.</summary>
    public double Volume
    {
        get => _volume;

        set
        {
            _volume = Math.Clamp(value, 0, 100);
            _engine.Volume = (float)(_volume / 100);
        }
    }

    /// <summary>-100 (left) – 100 (right).</summary>
    public double Balance
    {
        get => _balance;

        set
        {
            _balance = Math.Clamp(value, -100, 100);
            _engine.Balance = (float)(_balance / 100);
        }
    }

    public bool Mute
    {
        get => _mute;

        set
        {
            _mute = value;
            ApplyMute();
        }
    }

    public bool Shuffle
    {
        get => CurrentPlaylist.Shuffle;

        set
        {
            if (CurrentPlaylist.Shuffle == value)
                return;
            CurrentPlaylist.Shuffle = value;
            ModeChanged?.Invoke(this, ("shuffle", value));
        }
    }

    public bool Loop
    {
        get => CurrentPlaylist.Loop;

        set
        {
            if (CurrentPlaylist.Loop == value)
                return;
            CurrentPlaylist.Loop = value;
            ModeChanged?.Invoke(this, ("loop", value));
        }
    }

    /// <summary>Current position in seconds.</summary>
    public double CurrentPosition
    {
        get => _engine.IsOpen ? _engine.Position.TotalSeconds : 0;

        set => SetPosition(value, SeekKind.Direct);
    }

    /// <summary>What the latest <see cref="Seeked" /> was: where from, where to, and why.</summary>
    public SeekInfo LastSeek { get; private set; }

    /// <summary>Duration of the current media in seconds.</summary>
    public double Duration => _engine.IsOpen ? _engine.Duration.TotalSeconds : 0;

    /// <summary>"mm:ss" while media is open, else empty.</summary>
    public string CurrentPositionString =>
        OpenState == OpenState.MediaOpen && PlayState is not (PlayState.Stopped or PlayState.Ready)
            ? FormatTime(CurrentPosition)
            : string.Empty;

    public string DurationString => _engine.IsOpen ? FormatTime(Duration) : string.Empty;

    /// <summary>Equivalent of WMP's player.URL setter.</summary>
    public string Url
    {
        get => CurrentMedia?.Source ?? string.Empty;

        set => OpenFiles([value], false);
    }

    /// <summary>True when the open media has a picture.</summary>
    public bool HasVideo => _engine.IsOpen && _engine.VideoSize.Width > 0;

    /// <summary>The video frame to show now, or null.</summary>
    public VideoFrame? CurrentVideoFrame => _engine.CurrentVideoFrame;

    public void Dispose()
    {
        AbandonConnect();
        _engine.PlaybackEnded -= OnEnginePlaybackEnded;
        _engine.AdvancedToNext -= OnEngineAdvanced;
        _engine.Dispose();
    }

    public event EventHandler<PlayState>? PlayStateChanged;

    public event EventHandler<OpenState>? OpenStateChanged;

    public event EventHandler<string>? StatusChanged;

    public event EventHandler<(string Mode, bool Value)>? ModeChanged;

    public event EventHandler? CurrentMediaChanged;

    public event EventHandler? PlaylistChanged;

    public event EventHandler<string>? Error;

    /// <summary>Uses a subtitle file for the current item. False when it has no usable cues.</summary>
    public bool LoadSubtitles(string path)
    {
        if (Subtitles.Load(path) is not { } loaded)
            return false;
        _subtitleLoad?.Cancel(); // a track still being read must not replace the file chosen now
        _subtitlesSettled = true;
        Subtitles = loaded;
        EmbeddedSubtitle = null;
        ShowSubtitles = true;

        return true;
    }

    /// <summary>
    ///     The track a video starts with: the one with the preferred label, else the one the file marks as default, else the
    ///     first. A forced track (signs only) is taken only when there is no other.
    /// </summary>
    public static SubtitleTrack? PickSubtitleTrack(IReadOnlyList<SubtitleTrack> tracks, string? preferred)
    {
        return tracks.FirstOrDefault(t => t.Label == preferred)
               ?? tracks.FirstOrDefault(t => t.IsDefault && !t.IsForced)
               ?? tracks.FirstOrDefault(t => !t.IsForced)
               ?? (tracks.Count > 0 ? tracks[0] : null);
    }

    /// <summary>
    ///     A video with subtitles inside starts with them, unless a subtitle file next to it was taken. The tracks are listed
    ///     a
    ///     moment after it opens. Subtitles that were turned off stay off: the track is only made ready.
    /// </summary>
    private void SelectSubtitleByDefault()
    {
        if (_subtitlesSettled || Subtitles is not null || !HasVideo || CurrentMedia is not { } media)
            return;
        var tracks = _engine.SubtitleTracks;

        if (tracks.Count == 0 || tracks[0].Source != media.Source ||
            PickSubtitleTrack(tracks, _preferredSubtitle) is not { } track)
            return;
        DefaultSubtitleLoad = LoadSubtitleTrackAsync(track, false);
    }

    /// <summary>
    ///     Reads an embedded subtitle track (in the background) and shows it. False when it has no usable cues or the
    ///     item changed meanwhile.
    /// </summary>
    public Task<bool> SelectSubtitleTrackAsync(SubtitleTrack track)
    {
        _preferredSubtitle = track.Label;

        return LoadSubtitleTrackAsync(track, true);
    }

    private async Task<bool> LoadSubtitleTrackAsync(SubtitleTrack track, bool show)
    {
        _subtitlesSettled = true;
        _subtitleLoad?.Cancel();
        var load = _subtitleLoad = new CancellationTokenSource();
        var item = CurrentMedia;
        IReadOnlyList<SubtitleCue>? cues;

        try
        {
            cues = await Task.Run(() => _engine.ReadSubtitleTrack(track, load.Token));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false;
        }

        if (load.IsCancellationRequested || !ReferenceEquals(item, CurrentMedia) || cues is null ||
            Subtitles.FromCues(track.Label, cues) is not { } loaded)
            return false;
        Subtitles = loaded;
        EmbeddedSubtitle = track;
        if (show)
            ShowSubtitles = true;

        return true;
    }

    public void SelectAudioTrack(int index)
    {
        _engine.SelectAudioTrack(index);
        if (index >= 0 && index < AudioTracks.Count)
            _preferredAudio = LanguageOf(AudioTracks[index].Label);
    }

    /// <summary>Plays a separate audio file (a dub) with the current video, from the same position.</summary>
    public bool AddAudioFile(string path)
    {
        return _engine.AddAudioFile(path);
    }

    private static string LanguageOf(string label)
    {
        var end = label.IndexOfAny(['–', '(']);

        return (end > 0 ? label[..end] : label).Trim();
    }

    private void ApplyPreferredAudio()
    {
        if (_preferredAudio is not { Length: > 0 } preferred || AudioTracks.Count < 2)
            return;
        var tracks = AudioTracks;

        for (var i = 0; i < tracks.Count; i++)
            if (tracks[i].Stream >= 0 &&
                LanguageOf(tracks[i].Label).Equals(preferred, StringComparison.OrdinalIgnoreCase))
            {
                if (i != CurrentAudioTrack)
                    _engine.SelectAudioTrack(i);

                return;
            }
    }

    public event EventHandler? RateChanged;

    /// <summary>The next faster (+1) or slower (-1) preset speed.</summary>
    public void StepRate(int direction)
    {
        var next = direction > 0
            ? RatePresets.FirstOrDefault(r => r > _rate + 1e-6, RatePresets[^1])
            : RatePresets.LastOrDefault(r => r < _rate - 1e-6, RatePresets[0]);
        Rate = next;
    }

    private void SetPosition(double seconds, SeekKind kind, double requested = 0, string? label = null)
    {
        if (!_engine.IsOpen)
            return;
        var from = CurrentPosition;
        var to = Math.Clamp(seconds, 0, Math.Max(0, Duration));
        _engine.Position = TimeSpan.FromSeconds(to);
        LastSeek = new SeekInfo(kind, from, to, requested, label);
        Seeked?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    ///     Raised after the position was set directly (a seek, a skip, a scan step), so that mirrors such as the Android
    ///     media session can follow.
    /// </summary>
    public event EventHandler? Seeked;

    /// <summary>
    ///     The position a relative seek of <paramref name="delta" /> seconds from <paramref name="position" /> lands on, in
    ///     [0, duration].
    ///     Going forward never lands on the very end (the item would finish and the next one start): it stops 0.5 s before it,
    ///     or at the end of a very short item.
    /// </summary>
    public static double ClampSeek(double position, double delta, double duration)
    {
        if (double.IsNaN(position) || position < 0)
            position = 0;
        var target = position + delta;
        var end = duration > 1 ? duration - 0.5 : Math.Max(0, duration);

        return Math.Clamp(target, 0, Math.Max(0, end));
    }

    /// <summary>
    ///     Skips <paramref name="seconds" /> (negative = back) from the current position, clamped to the item. Does
    ///     nothing when nothing is open.
    /// </summary>
    public void SeekBy(double seconds)
    {
        if (!_engine.IsOpen)
            return;
        SetPosition(ClampSeek(CurrentPosition, seconds, Duration), SeekKind.Relative, seconds);
    }

    public static string FormatTime(double seconds)
    {
        if (double.IsNaN(seconds) || seconds < 0)
            seconds = 0;
        var t = TimeSpan.FromSeconds(Math.Floor(seconds));

        return t.TotalHours >= 1
            ? string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds)
            : string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", t.Minutes, t.Seconds);
    }

    /// <summary>Replaces the playlist with the given sources and starts playing the first.</summary>
    public void OpenFiles(IEnumerable<string> sources, bool autoPlay = true)
    {
        // Playlist files (.m3u, .wpl, .asx …) open as their entries.
        var list = PlaylistFormats.Expand(sources).ToList();

        if (list.Count == 0)
            return;

        StopInternal(PlayState.Stopped);
        CurrentPlaylist.Clear();
        foreach (var source in list)
            CurrentPlaylist.Add(ReadInfo(source));

        CurrentPlaylist.SetCurrent(0);
        if (autoPlay)
            OpenCurrentAndPlay();
    }

    /// <summary>Replaces the playlist with already-known items (e.g. from the library) and plays one.</summary>
    public void OpenItems(IEnumerable<MediaItem> items, int startIndex)
    {
        var list = items.ToList();

        if (list.Count == 0)
            return;

        StopInternal(PlayState.Stopped);
        CurrentPlaylist.Clear();
        foreach (var item in list)
            CurrentPlaylist.Add(item);
        CurrentPlaylist.SetCurrent(Math.Clamp(startIndex, 0, list.Count - 1));
        OpenCurrentAndPlay();
    }

    /// <summary>Adds sources to the end of the playlist.</summary>
    public void Enqueue(IEnumerable<string> sources)
    {
        foreach (var source in sources)
            CurrentPlaylist.Add(ReadInfo(source));
    }

    public void PlayItem(int index)
    {
        CurrentPlaylist.SetCurrent(index);
        OpenCurrentAndPlay();
    }

    public void Play()
    {
        if (IsConnecting)
        {
            _connectPlay = true; // it starts when the connection is there

            return;
        }

        switch (PlayState)
        {
            case PlayState.Playing:
                return;
            case PlayState.Paused:
                _engine.Play();
                SetPlayState(PlayState.Playing);
                SetStatus("Playing");

                return;
            case PlayState.ScanForward or PlayState.ScanReverse:
                EndScan();

                return;
        }

        if (CurrentPlaylist.Count == 0)
            return;
        if (CurrentPlaylist.CurrentIndex < 0)
            CurrentPlaylist.SetCurrent(0);

        if (_engine.IsOpen && CurrentMedia == CurrentPlaylist.Current)
        {
            _engine.Play();
            SetPlayState(PlayState.Playing);
            SetStatus("Playing");
        }
        else
        {
            OpenCurrentAndPlay();
        }
    }

    public void Pause()
    {
        if (IsConnecting)
        {
            _connectPlay = false;

            return;
        }

        if (PlayState is not (PlayState.Playing or PlayState.ScanForward or PlayState.ScanReverse))
            return;
        if (PlayState != PlayState.Playing)
            EndScan(false);
        _engine.Pause();
        SetPlayState(PlayState.Paused);
        SetStatus("Paused");
        SaveVideoPosition();
    }

    public void Stop()
    {
        if (IsConnecting)
        {
            CancelConnect();

            return;
        }

        StopInternal(PlayState.Stopped);
        // A live stream cannot be rewound: Play connects to it again.
        if (_engine.IsOpen && CurrentMedia is { } item && NetworkMedia.IsNetwork(item.Source) &&
            _engine.Duration <= TimeSpan.Zero)
            _engine.Close();
        SetNetwork(NetworkPhase.None);
    }

    public void Next()
    {
        if (!CurrentPlaylist.MoveNext())
            return;
        OpenCurrentAndPlay();
    }

    public void Previous()
    {
        // Like WMP 9: always the previous item; at the first one, back to its start.
        if (!CurrentPlaylist.MovePrevious())
        {
            CurrentPosition = 0;

            return;
        }

        OpenCurrentAndPlay();
    }

    public void FastForward()
    {
        BeginScan(PlayState.ScanForward);
    }

    public void FastReverse()
    {
        BeginScan(PlayState.ScanReverse);
    }

    /// <summary>
    ///     The current item's cover: the picture embedded in the file, else a folder image (folder.jpg, cover.jpg …).
    ///     Null when there is none.
    /// </summary>
    public byte[]? GetAlbumArt(MediaItem item)
    {
        if (_infoReader.ReadPicture(item.Source) is { Length: > 0 } embedded)
            return embedded;

        try
        {
            if (Path.GetDirectoryName(item.Source) is { Length: > 0 } folder && Directory.Exists(folder))
            {
                foreach (var name in FolderArtNames)
                {
                    var path = Path.Combine(folder, name);

                    if (File.Exists(path))
                        return File.ReadAllBytes(path);
                }

                // AlbumArt_{GUID}_Large.jpg, as the classic player saved them.
                if (Directory.EnumerateFiles(folder, "AlbumArt_*_Large.jpg").FirstOrDefault() is { } classic)
                    return File.ReadAllBytes(classic);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
        }

        return null;
    }

    /// <summary>WMP's controls.isAvailable(name).</summary>
    public bool IsAvailable(string name)
    {
        var open = _engine.IsOpen;
        var hasItems = CurrentPlaylist.Count > 0;

        return name.ToLowerInvariant() switch
        {
            "play" => hasItems && PlayState != PlayState.Playing,
            "pause" => PlayState is PlayState.Playing or PlayState.ScanForward or PlayState.ScanReverse,
            "stop" => PlayState is PlayState.Playing or PlayState.Paused or PlayState.ScanForward
                or PlayState.ScanReverse,
            "next" => CurrentPlaylist.HasNext,
            "previous" => hasItems,
            "fastforward" or "fastreverse" => open &&
                                              PlayState is PlayState.Playing or PlayState.ScanForward
                                                  or PlayState.ScanReverse,
            "currentposition" or "seek" => open,
            "currentitem" => hasItems,
            _ => false
        };
    }

    /// <summary>Crossfading: near the end of an audio track, start the next one while this one fades out.</summary>
    private void CheckCrossfade()
    {
        var eq = Equalizer;

        if (!eq.CrossFade || eq.CrossFadeSeconds <= 0 || PlayState != PlayState.Playing || HasVideo ||
            SleepAtEndOfTrack || SectionLoopActive
            || CurrentMedia is not { } current || ReferenceEquals(current, _crossfadedFrom) || !CurrentPlaylist.HasNext)
            return;

        var duration = Duration;
        var window = eq.CrossFadeSeconds;

        if (duration < window * 2 || CurrentPosition < duration - window)
            return;

        _crossfadedFrom = current;

        if (!CurrentPlaylist.MoveNext())
            return;
        var next = CurrentPlaylist.Current;

        if (next is null || NetworkMedia.IsNetwork(next.Source) ||
            MediaLibrary.VideoExtensions.Contains(Path.GetExtension(next.Source)))
        {
            OpenCurrentAndPlay();

            return;
        }

        OpenCurrentAndPlay(window);
    }

    /// <summary>Call regularly (e.g. every 30 ms) from the UI thread.</summary>
    public void Tick(TimeSpan elapsed)
    {
        TickSleepTimer(elapsed);
        TickVideoPosition(elapsed);
        TickSectionLoop();
        SelectSubtitleByDefault();
        CheckCrossfade();
        CheckGapless();
        TickNetwork(elapsed);

        if (PlayState is PlayState.ScanForward or PlayState.ScanReverse)
        {
            var delta = elapsed.TotalSeconds * ScanSpeed * (PlayState == PlayState.ScanForward ? 1 : -1);
            var target = CurrentPosition + delta;

            if (target <= 0)
            {
                SetPosition(0, SeekKind.Silent);
                EndScan();
            }
            else if (target >= Duration)
            {
                EndScan(false);
                OnEnginePlaybackEndedCore();
            }
            else
            {
                SetPosition(target, SeekKind.Silent);
            }
        }
    }

    public bool GetSpectrum(Span<float> bins)
    {
        return _engine.GetSpectrum(bins);
    }

    public bool GetWaveform(Span<float> samples)
    {
        return _engine.GetWaveform(samples);
    }

    private MediaItem ReadInfo(string source)
    {
        try
        {
            return _infoReader.Read(source);
        }
        catch
        {
            return new MediaItem(source);
        }
    }

    /// <summary>Makes <paramref name="item" /> the current one: what belonged to the track before it is let go.</summary>
    private void BeginItem(MediaItem item)
    {
        CurrentMedia = item;
        SubtitleDelay = TimeSpan.Zero;
        _engine.AudioDelay = TimeSpan.Zero;
        ResumedAt = null;

        if (LoopStart is not null || LoopEnd is not null)
        {
            LoopStart = LoopEnd = null; // a section belongs to one track
            SectionLoopChanged?.Invoke(this, EventArgs.Empty);
        }

        _subtitleLoad?.Cancel();
        _subtitlesSettled = false;
        EmbeddedSubtitle = null;
        Subtitles = Subtitles.FindFor(item.Source) is { } subtitleFile ? Subtitles.Load(subtitleFile) : null;
    }

    private void OpenCurrentAndPlay(double crossfadeSeconds = 0, bool play = true, double startAt = 0)
    {
        var item = CurrentPlaylist.Current;

        if (item is null)
            return;

        SaveVideoPosition(); // where the video being left was
        AbandonConnect();
        _reconnects = 0;
        SetNetwork(NetworkPhase.None);
        if (crossfadeSeconds <= 0)
            _engine.Stop();
        SetOpenState(OpenState.MediaChanging);
        SetPlayState(PlayState.Transitioning);
        SetStatus("Opening media...");

        DropPrepared();
        BeginItem(item);
        SetOpenState(OpenState.MediaOpening);

        if (NetworkMedia.IsNetwork(item.Source) && _engine.OpensInBackground(item.Source))
        {
            _engine.Close();
            StartConnect(item, play, startAt, TimeSpan.Zero);

            return;
        }

        try
        {
            if (crossfadeSeconds > 0)
                _engine.OpenCrossfade(item.Source, crossfadeSeconds);
            else
                _engine.Open(item.Source);
            ApplyReplayGain();
        }
        catch (Exception ex)
        {
            CurrentMedia = null;
            SetOpenState(OpenState.Undefined);
            SetPlayState(PlayState.Stopped);
            SetStatus("Cannot play the file");
            Error?.Invoke(this, $"{item.Source}: {ex.Message}");

            return;
        }

        FinishOpen(item, play, startAt);
    }

    /// <summary>The rest of opening, once the engine has the media.</summary>
    private void FinishOpen(MediaItem item, bool play, double startAt)
    {
        if (item.Duration == TimeSpan.Zero)
            item.Duration = _engine.Duration;
        var (videoWidth, videoHeight) = _engine.VideoSize;

        if (videoWidth > 0)
        {
            item.VideoWidth = videoWidth;
            item.VideoHeight = videoHeight;
        }

        ApplyPreferredAudio();
        if (play)
            ResumeVideo(item);
        CurrentMediaChanged?.Invoke(this, EventArgs.Empty);
        SetOpenState(OpenState.MediaOpen);
        ApplyMute();

        if (!play)
        {
            // Restored from the last session: loaded and waiting at its old position, paused.
            if (startAt > 0.5 && startAt < _engine.Duration.TotalSeconds - 1)
                _engine.Position = TimeSpan.FromSeconds(startAt);
            SetPlayState(PlayState.Paused);
            SetStatus("Paused");

            return;
        }

        // A file that was connected again after a drop carries on where it was.
        if (startAt > 0.5 && startAt < _engine.Duration.TotalSeconds - 1)
            _engine.Position = TimeSpan.FromSeconds(startAt);
        _engine.Play();
        SetPlayState(PlayState.Playing);
        SetStatus(ResumedAt is { } resumed ? $"Playing (resumed at {FormatTime(resumed)})" : "Playing");
    }

    /// <summary>
    ///     Puts back the queue of the last session: the items, the current one loaded and paused at
    ///     <paramref name="positionSeconds" />.
    ///     Nothing plays until the user presses Play.
    /// </summary>
    public void RestoreQueue(IEnumerable<MediaItem> items, int index, double positionSeconds)
    {
        var list = items.ToList();

        if (list.Count == 0 || CurrentMedia is not null)
            return;
        CurrentPlaylist.Clear();
        foreach (var item in list)
            CurrentPlaylist.Add(item);
        CurrentPlaylist.SetCurrent(Math.Clamp(index, 0, list.Count - 1));

        if (CurrentPlaylist.Current is { } restored && NetworkMedia.IsNetwork(restored.Source))
            return; // nothing is fetched from the network at start: Play connects
        OpenCurrentAndPlay(0, false, positionSeconds);
    }

    private void StopInternal(PlayState finalState)
    {
        AbandonConnect();
        if (PlayState is PlayState.ScanForward or PlayState.ScanReverse)
            EndScan(false);
        SaveVideoPosition();

        if (_engine.IsOpen)
        {
            _engine.Stop();
            _engine.Position = TimeSpan.Zero;
        }

        if (PlayState != finalState)
        {
            SetPlayState(finalState);
            SetStatus(finalState == PlayState.Stopped ? "Stopped" : "Ready");
        }
    }

    private void BeginScan(PlayState scanState)
    {
        if (!_engine.IsOpen || PlayState is not (PlayState.Playing or PlayState.ScanForward or PlayState.ScanReverse))
            return;
        if (PlayState is PlayState.Playing)
            _stateBeforeScan = PlayState.Playing;
        SetPlayState(scanState);
        SetStatus(scanState == PlayState.ScanForward ? "Fast Forward" : "Rewind");
        ApplyMute();
    }

    private void EndScan(bool resume = true)
    {
        if (PlayState is not (PlayState.ScanForward or PlayState.ScanReverse))
            return;
        SetPlayState(resume ? _stateBeforeScan : PlayState.Playing);
        ApplyMute();
        if (resume)
            SetStatus("Playing");
    }

    private void ApplyMute()
    {
        _engine.Muted = _mute || PlayState is PlayState.ScanForward or PlayState.ScanReverse;
    }

    private void OnEnginePlaybackEnded(object? sender, EventArgs e)
    {
        if (_context is null)
            OnEnginePlaybackEndedCore();
        else
            _context.Post(_ => OnEnginePlaybackEndedCore(), null);
    }

    private void OnEnginePlaybackEndedCore()
    {
        if (PlayState is PlayState.Stopped or PlayState.Paused)
            return;

        if (TryReconnect())
            return;

        if (CurrentMedia is { } finished && HasVideo)
            VideoPositions?.Set(finished.Source, null); // seen to the end: next time from the start
        SetPlayState(PlayState.MediaEnded);

        if (SleepAtEndOfTrack)
        {
            // The sleep timer waits for this track's end: the next track is loaded but not played.
            SleepAtEndOfTrack = false;
            SleepTimerChanged?.Invoke(this, EventArgs.Empty);
            if (CurrentPlaylist.MoveNext())
                OpenCurrentAndPlay(0, false);
            else
                StopInternal(PlayState.Stopped);

            return;
        }

        if (CurrentPlaylist.MoveNext())
            OpenCurrentAndPlay();
        else
            StopInternal(PlayState.Stopped);
    }

    private void SetPlayState(PlayState state)
    {
        if (PlayState == state)
            return;
        PlayState = state;
        PlayStateChanged?.Invoke(this, state);
    }

    private void SetOpenState(OpenState state)
    {
        if (OpenState == state)
            return;
        OpenState = state;
        OpenStateChanged?.Invoke(this, state);
    }

    /// <summary>
    ///     Writes the head's own message ("Picture saved to …") on the status line, and raises <see cref="Announced" /> so
    ///     that it
    ///     can also be shown over the picture (the same text twice in a row is raised both times).
    /// </summary>
    public void Announce(string message)
    {
        SetStatus(message);
        Announced?.Invoke(this, message);
    }

    public event EventHandler<string>? Announced;

    private void SetStatus(string status)
    {
        if (Status == status)
            return;
        Status = status;
        StatusChanged?.Invoke(this, status);
    }

}