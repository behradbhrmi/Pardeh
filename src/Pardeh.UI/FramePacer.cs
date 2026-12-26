// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: FramePacer.cs
// 
// ====================================================

namespace Pardeh.UI;

/// <summary>What the window's tick does next: whether to draw now, and when to come back.</summary>
internal readonly record struct Pace(bool Draw, TimeSpan Interval);

/// <summary>
///     How often the player view ticks and redraws. Redrawing the whole window sixty times a second while nothing moves
///     cost
///     about a third of a processor core and kept the graphics card awake, so the full rate is kept for when something
///     plays,
///     moves or is being used.
/// </summary>
internal sealed class FramePacer
{

    /// <summary>The full rate: smooth video and visualizations (30 ms beat against 24 / 30 fps video and looked jerky).</summary>
    public static readonly TimeSpan Fast = TimeSpan.FromMilliseconds(15);

    /// <summary>At rest in sight: enough to notice a change within a tenth of a second.</summary>
    public static readonly TimeSpan Resting = TimeSpan.FromMilliseconds(100);

    /// <summary>
    ///     Playing out of sight: nothing is drawn, but crossfades, gapless joins and repeated sections are timed by the
    ///     tick.
    /// </summary>
    public static readonly TimeSpan HiddenPlaying = TimeSpan.FromMilliseconds(40);

    /// <summary>At rest out of sight.</summary>
    public static readonly TimeSpan HiddenResting = TimeSpan.FromMilliseconds(250);

    /// <summary>The full rate goes on this long after the last sign of life, so that what fades or settles is seen to the end.</summary>
    public static readonly TimeSpan Linger = TimeSpan.FromSeconds(2);

    /// <summary>
    ///     At rest the window is still drawn this often: for whatever changes without saying so, such as a cover that has just
    ///     been read from disk.
    /// </summary>
    public static readonly TimeSpan SafetyRedraw = TimeSpan.FromMilliseconds(500);

    private TimeSpan _activeUntil = Linger;

    private TimeSpan _lastDraw = TimeSpan.MinValue / 2;

    /// <summary>Something happened (input, a change of the player): the full rate from now. True when it was at rest.</summary>
    public bool Wake(TimeSpan now)
    {
        var resting = now >= _activeUntil;
        _activeUntil = now + Linger;

        return resting;
    }

    /// <param name="now">A monotonic clock.</param>
    /// <param name="visible">The window can be seen: not minimized, and the app in the foreground.</param>
    /// <param name="playing">Sound or picture is running.</param>
    /// <param name="moving">Something on screen moves on its own: an animation, a message, a scrolling list.</param>
    /// <param name="changed">The skin changed since the last drawing.</param>
    public Pace Next(TimeSpan now, bool visible, bool playing, bool moving, bool changed)
    {
        if (!visible)
            return new Pace(false, playing ? HiddenPlaying : HiddenResting);

        if (playing || moving || changed)
            _activeUntil = now + Linger;
        var active = now < _activeUntil;

        if (!active && now - _lastDraw < SafetyRedraw)
            return new Pace(false, Resting);
        _lastDraw = now;

        return new Pace(true, active ? Fast : Resting);
    }

}