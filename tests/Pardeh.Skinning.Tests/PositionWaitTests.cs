// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: PositionWaitTests.cs
// 
// ====================================================

using System.Diagnostics;
using NAudio.Wave;
using Pardeh.Engine;
using Pardeh.Nava;

namespace Pardeh.Skinning.Tests;

/// <summary>Reading the position (the interface does, many times a second) never waits out a slow read of the file.</summary>
public sealed class PositionWaitTests
{
    private sealed class Output : IAudioOutput
    {
        public ISampleProvider? Source;
        public PlaybackState PlaybackState => PlaybackState.Playing;
        public event EventHandler<StoppedEventArgs>? PlaybackStopped { add { } remove { } }
        public void Init(ISampleProvider source) => Source = source;
        public void Play() { }
        public void Pause() { }
        public void Stop() { }
        public void Dispose() { }
    }

    /// <summary>Silence whose read can be held, as a read from a sleeping or network drive is.</summary>
    private sealed class SlowDrive : IAudioSource
    {
        private long _at;
        public volatile bool Hold;
        public readonly ManualResetEventSlim Held = new();
        public readonly ManualResetEventSlim Release = new();
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(44100, 2);
        public TimeSpan TotalTime => TimeSpan.FromMinutes(3);
        public TimeSpan CurrentTime { get => TimeSpan.FromSeconds(_at / 2.0 / 44100); set => _at = (long)(value.TotalSeconds * 44100) * 2; }
        public string DecoderName => "slow";
        public void Dispose() { }

        public int Read(float[] buffer, int offset, int count)
        {
            if (Hold)
            {
                Held.Set();
                Release.Wait(TimeSpan.FromSeconds(10));
            }

            Array.Clear(buffer, offset, count);
            _at += count;
            return count;
        }
    }

    [Fact]
    public async Task The_position_comes_back_at_once_while_a_read_is_stuck()
    {
        var output = new Output();
        var drive = new SlowDrive();
        using var player = new NavaPlayer(() => output);
        player.Start(drive);
        var buffer = new float[8820];
        for (var i = 0; i < 10; i++)
            output.Source!.Read(buffer, 0, buffer.Length);
        var before = player.Position;
        Assert.True(before > TimeSpan.FromSeconds(0.5), before.ToString());

        drive.Hold = true;
        var audio = Task.Run(() => output.Source!.Read(buffer, 0, buffer.Length));
        Assert.True(drive.Held.Wait(TimeSpan.FromSeconds(10)));
        var watch = Stopwatch.StartNew();
        var during = player.Position;
        watch.Stop();
        drive.Release.Set();
        await audio;

        Assert.True(watch.ElapsedMilliseconds < 500, $"waited {watch.ElapsedMilliseconds} ms");
        Assert.Equal(before, during);
    }
}
