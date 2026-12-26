// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: FullScreenControls.cs
// 
// ====================================================

using Avalonia;
using Avalonia.Media;
using Pardeh.Core.Playback;

namespace Pardeh.UI.Rendering;

/// <summary>What the full-screen controls need from the window around them: the things that open a dialog or are saved.</summary>
internal interface IFullScreenHost
{

    AppSettings Settings { get; }

    void SaveSettings();

    /// <summary>The subtitles on offer: files next to the video and tracks inside it.</summary>
    IReadOnlyList<FullScreenChoice> SubtitleChoices();

    void LoadSubtitleFile();

    void LoadAudioFile();

    void SetAspect(string key);

    /// <summary>Runs a keymap command, so it answers as its key does.</summary>
    void RunCommand(string command);

    void NameMarker();

    /// <summary>The first key of a command ("Ctrl+L"), or null.</summary>
    string? KeyText(string command);

    void ExitFullScreen();

}

/// <summary>One entry of a list the host fills.</summary>
internal sealed record FullScreenChoice(string Label, Func<bool> IsChosen, Action Choose);

/// <summary>How the full-screen controls are arranged (<see cref="AppSettings.FullScreenLayout" />).</summary>
internal enum FullScreenLayout
{

    /// <summary>Title and clock at the top, controls across the bottom, on soft shading.</summary>
    Cinema,

    /// <summary>The title at the top and one floating panel above the bottom edge.</summary>
    Panel,

    /// <summary>One bar along the bottom with the title in it.</summary>
    Bar

}

/// <summary>
///     The full-screen controls: shown when the mouse moves, hidden after a few idle seconds (with the cursor). They stay
///     while the pointer is on them, a menu of theirs is open or a slider is dragged. Drawn over the picture in one of
///     three layouts; everything here is in their own units, which grow with the screen (<see cref="ScaleFor" />).
/// </summary>
internal sealed partial class FullScreenControls
{

    private static readonly TimeSpan HideAfter = TimeSpan.FromSeconds(3);

    private static readonly TimeSpan FadeIn = TimeSpan.FromMilliseconds(120);

    private static readonly TimeSpan FadeOut = TimeSpan.FromMilliseconds(250);

    private static readonly TimeSpan TipAfter = TimeSpan.FromMilliseconds(500);

    private readonly List<Hit> _hits = [];

    /// <summary>The parts of the screen the controls cover: a pointer resting there keeps them.</summary>
    private readonly List<Rect> _regions = [];

    private string? _dragging;

    private string? _hoverId;

    private DateTime _hoverSince;

    private DateTime _lastActivity;

    private Point? _pointer;

    private double _scale = 1;

    private Rect _seek, _volume;

    private DateTime _shownSince;

    private double _topInset, _bottomInset;

    public IFullScreenHost? Host { get; set; }

    /// <summary>The time, replaced by tests.</summary>
    public Func<DateTime> Now { get; set; } = static () => DateTime.Now;

    private bool PointerOnControls => _pointer is { } p && _regions.Any(r => r.Contains(p));

    private bool Held => _dragging is not null || OpenMenu != PopupKind.None || PointerOnControls;

    /// <summary>The controls (and so the mouse pointer) are on the screen.</summary>
    public bool IsShown => Held || IsRecent(Now() - _lastActivity);

    /// <summary>The room the controls take at the top of the screen now (0 while hidden), in the screen's units.</summary>
    public double TopInset => IsShown ? _topInset * _scale : 0;

    /// <summary>The room the controls take at the bottom of the screen now (0 while hidden), in the screen's units.</summary>
    public double BottomInset => IsShown ? _bottomInset * _scale : 0;

    // ---- For tests --------------------------------------------------------------------------------------------------

    /// <summary>The buttons of the last frame, in the screen's units.</summary>
    internal IReadOnlyList<(string Id, Rect Area)> Buttons =>
        _hits.Select(h => (h.Id,
            new Rect(h.Area.X * _scale, h.Area.Y * _scale, h.Area.Width * _scale, h.Area.Height * _scale))).ToList();

    internal Rect SeekArea => new(_seek.X * _scale, _seek.Y * _scale, _seek.Width * _scale, _seek.Height * _scale);

    /// <summary>A negative wait means the clock was set back (the end of summer time): that must not hold them up for an hour.</summary>
    private static bool IsRecent(TimeSpan idle)
    {
        return idle >= TimeSpan.Zero && idle < HideAfter + FadeOut;
    }

    /// <summary>The mouse moved or something else asked for the controls: show them again.</summary>
    public void Activity()
    {
        var now = Now();
        if (!IsShown)
            _shownSince = now;
        _lastActivity = now;
    }

    /// <summary>Leaving full screen: no menu, drag or preview is carried over.</summary>
    public void Reset()
    {
        OpenMenu = PopupKind.None;
        _dragging = null;
        _popupPress = null;
        _pointer = null;
        _hoverId = null;
        _lastActivity = default;
        _topInset = _bottomInset = 0;
        _regions.Clear();
        _hits.Clear();
        ClosePreview();
    }

    public static FullScreenLayout LayoutOf(string? key)
    {
        return Enum.TryParse<FullScreenLayout>(key, out var layout) ? layout : FullScreenLayout.Cinema;
    }

    /// <summary>Larger on a taller screen; on Android a finger needs more room than a mouse.</summary>
    public static double ScaleFor(Size size, bool touch)
    {
        var scale = touch
            ? Math.Clamp(Math.Min(size.Width, size.Height) / 360, 1, 1.35)
            : Math.Clamp(size.Height / 864, 1, 2);

        return Math.Max(1, Math.Min(scale, size.Width / 640));
    }

    public void Draw(DrawingContext context, Size size, MediaPlayer player)
    {
        var now = Now();

        if (Host is null)
            return;
        var settings = Host.Settings;
        _scale = ScaleFor(size, OperatingSystem.IsAndroid());
        using var scaled = context.PushTransform(Matrix.CreateScale(_scale, _scale));
        var area = new Size(size.Width / _scale, size.Height / _scale);

        if (!IsShown)
        {
            _hits.Clear();
            _regions.Clear();
            ClosePreview();
            if (settings.FullScreenProgressLine && player.Duration > 0)
                DrawThinLine(context, area, player);

            return;
        }

        if (Held)
            _lastActivity = now;
        var idle = now - _lastActivity;
        var opacity = idle > HideAfter ? 1 - (idle - HideAfter) / FadeOut : (now - _shownSince) / FadeIn;
        using var faded = context.PushOpacity(Math.Clamp(opacity, 0.05, 1));

        _hits.Clear();
        _regions.Clear();
        _seek = _volume = default;
        var theme = settings.ModernFullScreenBar ? Theme.Modern : Theme.Classic;
        var facts = ReadFacts(player, settings);

        switch (LayoutOf(settings.FullScreenLayout))
        {
            case FullScreenLayout.Panel:
                DrawPanel(context, theme, area, player, facts);

                break;
            case FullScreenLayout.Bar:
                DrawBar(context, theme, area, player, facts);

                break;
            default:
                DrawCinema(context, theme, area, player, facts);

                break;
        }

        if (OpenMenu != PopupKind.None)
            DrawPopup(context, theme, area, player);
        else
            _popupArea = default;

        if (!DrawSeekPreview(context, theme, area, player))
            DrawToolTip(context, theme, area, now);
    }

    // ---- Input ------------------------------------------------------------------------------------------------------

    private Point Local(Point screen)
    {
        return new Point(screen.X / _scale, screen.Y / _scale);
    }

    /// <summary>The mouse is here (moving or dragging).</summary>
    public void PointerAt(Point screen, MediaPlayer player)
    {
        Activity();
        var p = Local(screen);
        _pointer = p;
        var hover = HitAt(p)?.Id;

        if (hover != _hoverId)
        {
            _hoverId = hover;
            _hoverSince = Now();
        }

        Drag(p, player);
    }

    /// <summary>The pointer left the screen (or the finger was lifted): nothing is hovered.</summary>
    public void PointerLeft()
    {
        _pointer = null;
        _hoverId = null;
    }

    private Hit? HitAt(Point p)
    {
        // The last drawn is on top. A menu hides what is under it.
        var inPopup = OpenMenu != PopupKind.None && _popupArea.Contains(p);

        for (var i = _hits.Count - 1; i >= 0; i--)
        {
            var hit = _hits[i];

            if (hit.Area.Contains(p) && (!inPopup || hit.Id.StartsWith(PopupPrefix, StringComparison.Ordinal)))
                return hit;
        }

        return null;
    }

    /// <summary>A left press: handles the controls and their menus. False when the press was on the picture.</summary>
    public bool Press(Point screen, MediaPlayer player)
    {
        var wasShown = IsShown;
        Activity();

        if (!wasShown)
            return false; // nothing was there to press: a tap only brings the controls up
        var p = Local(screen);
        _pointer = p;

        if (OpenMenu != PopupKind.None)
        {
            if (_popupArea.Contains(p))
            {
                // Chosen on release, so that a finger can drag a long list without choosing from it.
                _popupPress = (p, _popupScroll, false);

                return true;
            }

            var opener = HitAt(p);
            var open = OpenMenu;
            ClosePopup();
            // The button that opened the menu closes it; any other button also does what it says.
            if (opener is { } other && !OpensPopup(other.Id, open))
                other.Click?.Invoke();

            return true;
        }

        if (_seek.Width > 0 && _seek.Inflate(new Thickness(2, 4)).Contains(p))
        {
            _dragging = "seek";
            Drag(p, player);

            return true;
        }

        if (_volume.Width > 0 && _volume.Inflate(new Thickness(2, 4)).Contains(p))
        {
            _dragging = "volume";
            Drag(p, player);

            return true;
        }

        if (HitAt(p) is { } hit)
        {
            hit.Click?.Invoke();

            return true;
        }

        return _regions.Any(r => r.Contains(p)); // a press on the controls never falls through to the picture
    }

    private void Drag(Point p, MediaPlayer player)
    {
        if (_popupPress is var (start, scroll, moved))
        {
            if (moved || Math.Abs(p.Y - start.Y) > 8)
            {
                _popupPress = (start, scroll, true);
                _popupScroll = Math.Clamp(scroll + start.Y - p.Y, 0, _popupMaxScroll);
            }

            return;
        }

        switch (_dragging)
        {
            case "seek" when player.Duration > 0 && _seek.Width > 0:
                player.CurrentPosition = SeekFraction(p.X) * player.Duration;

                break;
            case "volume" when _volume.Width > 0:
                player.Volume = Math.Clamp((p.X - _volume.X) / _volume.Width, 0, 1) * 100;
                player.Mute = false;

                break;
        }
    }

    private double SeekFraction(double x)
    {
        return Math.Clamp((x - _seek.X) / _seek.Width, 0, 1);
    }

    public void Release()
    {
        _dragging = null;

        if (_popupPress is var (start, _, moved))
        {
            _popupPress = null;
            if (!moved && HitAt(start) is { } hit)
                hit.Click?.Invoke();
        }
    }

    /// <summary>The mouse wheel: scrolls a long menu, or sets the volume over its slider. False when it did neither.</summary>
    public bool Wheel(Point screen, double delta, MediaPlayer player)
    {
        if (!IsShown)
            return false;
        var p = Local(screen);
        Activity();

        if (OpenMenu != PopupKind.None && _popupArea.Contains(p))
        {
            _popupScroll = Math.Clamp(_popupScroll - delta * 40, 0, _popupMaxScroll);

            return true;
        }

        if (_volume.Width > 0 && _volume.Inflate(new Thickness(40, 14)).Contains(p) && delta != 0)
        {
            player.Volume += delta > 0 ? 5 : -5;
            player.Mute = false;

            return true;
        }

        return false;
    }

    /// <summary>What a press can land on, from the last frame drawn.</summary>
    private readonly record struct Hit(string Id, Rect Area, Action? Click, string? Tip);

}