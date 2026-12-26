// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.App
// 
// > FileName: WindowsPlaybackAwake.cs
// 
// ====================================================

using System.Runtime.InteropServices;
using Avalonia.Threading;
using Pardeh.Core.Playback;

namespace Pardeh.App.Platform;

/// <summary>
///     Keeps Windows awake while Pardeh is actively playing media. The execution-state request is made on Avalonia's
///     long-lived UI thread, not a transient decoder/event thread, and is cleared when playback stops or this is disposed.
/// </summary>
internal sealed class WindowsPlaybackAwake : IDisposable
{

    private const uint EsContinuous = 0x80000000;

    private const uint EsSystemRequired = 0x00000001;

    private const uint EsDisplayRequired = 0x00000002;

    private readonly Action<string> _log;

    private readonly MediaPlayer _player;

    private volatile bool _disposed;

    public WindowsPlaybackAwake(MediaPlayer player, Action<string> log)
    {
        _player = player;
        _log = log;
        _player.PlayStateChanged += OnPlaybackChanged;
        _player.CurrentMediaChanged += OnMediaChanged;
        Dispatcher.UIThread.Post(Apply);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _player.PlayStateChanged -= OnPlaybackChanged;
        _player.CurrentMediaChanged -= OnMediaChanged;
        Dispatcher.UIThread.Post(Apply);
    }

    private void OnPlaybackChanged(object? sender, PlayState state)
    {
        Dispatcher.UIThread.Post(Apply);
    }

    private void OnMediaChanged(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(Apply);
    }

    private void Apply()
    {
        var active = !_disposed
                     && _player.CurrentMedia is not null
                     && _player.PlayState is PlayState.Playing
                         or PlayState.ScanForward
                         or PlayState.ScanReverse
                         or PlayState.Buffering
                         or PlayState.Waiting
                         or PlayState.Transitioning
                         or PlayState.Reconnecting;

        var flags = EsContinuous | (active ? EsSystemRequired | EsDisplayRequired : 0u);
        if (SetThreadExecutionState(flags) == 0)
            _log($"Windows playback-awake request failed (Win32 error {Marshal.GetLastWin32Error()}).");
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint SetThreadExecutionState(uint esFlags);

}