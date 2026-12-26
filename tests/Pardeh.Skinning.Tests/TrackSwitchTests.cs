// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: TrackSwitchTests.cs
// 
// ====================================================

using NAudio.Wave;
using Pardeh.Ffmpeg;
using Pardeh.Nava;

namespace Pardeh.Skinning.Tests;

/// <summary>
/// Changing the audio track while playing. A picture is timed off the sound's position, so a position that reads as zero
/// for even a moment sends the film to its start and back again (seconds of black or a still picture).
/// </summary>
public sealed class TrackSwitchTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("pardeh-switch-").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private sealed class FakeOutput : IAudioOutput
    {
        public ISampleProvider? Source;
        public bool Disposed;

        public PlaybackState PlaybackState { get; private set; }

        public event EventHandler<StoppedEventArgs>? PlaybackStopped;

        public void Init(ISampleProvider source) => Source = source;

        public void Play() => PlaybackState = PlaybackState.Playing;

        public void Pause() => PlaybackState = PlaybackState.Paused;

        public void Stop()
        {
            PlaybackState = PlaybackState.Stopped;
            PlaybackStopped?.Invoke(this, new StoppedEventArgs());
        }

        public void Dispose() => Disposed = true;

        /// <summary>
        /// What the device would take: the next samples, and how loud they are on average (resampling a square wave overshoots
        /// at its edges, so the largest sample says little).
        /// </summary>
        public float Pull(int samples)
        {
            var buffer = new float[samples];
            var read = Source!.Read(buffer, 0, buffer.Length);
            return read == 0 ? 0 : buffer.Take(read).Average(Math.Abs);
        }
    }

    /// <summary>Thirty seconds of a square wave of one loudness, so that the two files can be told apart.</summary>
    private string Write(string name, int rate, float level)
    {
        var path = Path.Combine(_folder, name);
        using var writer = new WaveFileWriter(path, new WaveFormat(rate, 16, 2));
        var second = new float[rate * 2];
        for (var i = 0; i < second.Length; i++)
            second[i] = (i / 100 % 2 == 0 ? level : -level);
        for (var s = 0; s < 30; s++)
            writer.WriteSamples(second, 0, second.Length);
        return path;
    }

    [Theory]
    [InlineData(44100, 44100)]
    [InlineData(44100, 48000)]
    [InlineData(48000, 22050)]
    public async Task Another_track_comes_in_at_the_same_place_without_the_position_ever_jumping(int firstRate, int secondRate)
    {
        Assert.SkipWhen(!FfmpegLibrary.IsAvailable, $"FFmpeg not available: {FfmpegLibrary.LoadError}");
        var first = Write("first.wav", firstRate, 0.2f);
        var second = Write("second.wav", secondRate, 0.8f);

        var outputs = new List<FakeOutput>();
        using var player = new NavaPlayer(() =>
        {
            outputs.Add(new FakeOutput());
            return outputs[^1];
        })
        { Volume = 1 };
        player.Start(NavaPlayer.OpenSource(first, out _)!);
        player.ListTracks(first);
        player.Play();
        player.Position = TimeSpan.FromSeconds(12);
        for (var i = 0; i < 500 && !(player.Position.TotalSeconds >= 12 && outputs[0].Pull(256) > 0); i++)
            await Task.Delay(2, TestContext.Current.CancellationToken);
        Assert.InRange(outputs[0].Pull(8192), 0.15f, 0.25f);

        // The picture's clock asks for the position all the time.
        var lowest = double.MaxValue;
        var highest = double.MinValue;
        using var done = new CancellationTokenSource();
        using var watching = new ManualResetEventSlim();
        // A thread of its own, and reading before the change begins: in a busy test run a pooled task may start after it.
        var watcher = Task.Factory.StartNew(() =>
        {
            while (!done.IsCancellationRequested)
            {
                var at = player.Position.TotalSeconds;
                lowest = Math.Min(lowest, at);
                highest = Math.Max(highest, at);
                watching.Set();
            }
        }, TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        watching.Wait(TestContext.Current.CancellationToken);

        Assert.True(player.AddFile(second));
        await player.TrackSwitch;
        done.Cancel();
        await watcher;

        var playing = outputs.Single(o => !o.Disposed);
        Assert.True(playing.PlaybackState == PlaybackState.Playing);
        Assert.Single(outputs); // the sound device is left running: nothing to stop, start or fill again
        Assert.InRange(lowest, 11.9, 13.0);
        Assert.InRange(highest, 11.9, 13.0);
        Assert.Equal("File: second.wav", player.Tracks[player.CurrentTrack].Label);
        playing.Pull(8192);
        Assert.InRange(playing.Pull(8192), 0.7f, 0.9f);
    }

    [Fact]
    public async Task Choosing_again_before_the_first_choice_is_ready_plays_the_last_one()
    {
        Assert.SkipWhen(!FfmpegLibrary.IsAvailable, $"FFmpeg not available: {FfmpegLibrary.LoadError}");
        var first = Write("first.wav", 44100, 0.2f);
        FakeOutput? output = null;
        using var player = new NavaPlayer(() => output = new FakeOutput()) { Volume = 1 };
        player.Start(NavaPlayer.OpenSource(first, out _)!);
        player.ListTracks(first);
        player.Play();

        player.AddFile(Write("second.wav", 44100, 0.8f));
        var earlier = player.TrackSwitch;
        player.AddFile(Write("third.wav", 44100, 0.5f));
        await Task.WhenAll(earlier, player.TrackSwitch);

        output!.Pull(8192);
        Assert.InRange(output.Pull(8192), 0.4f, 0.6f);
        Assert.Equal("File: third.wav", player.Tracks[player.CurrentTrack].Label);
    }

    [Fact]
    public async Task Closing_while_a_track_is_being_opened_leaves_nothing_playing()
    {
        Assert.SkipWhen(!FfmpegLibrary.IsAvailable, $"FFmpeg not available: {FfmpegLibrary.LoadError}");
        var first = Write("first.wav", 44100, 0.2f);
        using var player = new NavaPlayer(() => new FakeOutput());
        player.Start(NavaPlayer.OpenSource(first, out _)!);
        player.ListTracks(first);
        var failures = new List<Exception>();
        player.Failed += (_, e) => failures.Add(e);

        player.AddFile(Write("second.wav", 44100, 0.8f));
        player.Close();
        await player.TrackSwitch;

        Assert.False(player.IsOpen);
        Assert.Empty(failures);
    }
}
