// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: LifetimeTests.cs
// 
// ====================================================

using System.Runtime.CompilerServices;
using NAudio.Wave;
using Pardeh.Core.Playback;
using Pardeh.Nava;
using Pardeh.Skinning.Runtime;
using Pardeh.UI.FullMode;
using Pardeh.UI.Rendering;

namespace Pardeh.Skinning.Tests;

/// <summary>What is made again and again (per track, per look) must be collectable once it is let go.</summary>
[Collection("Avalonia rendering")]
public sealed class LifetimeTests
{
    private sealed class SilentSamples : ISampleProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(44100, 2);

        /// <summary>Stands in for what a real chain holds (the decoder's and the stretcher's buffers).</summary>
        public byte[] Payload { get; } = new byte[512 * 1024];

        public int Read(float[] buffer, int offset, int count) => count;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<WeakReference> PlayTracks(EqualizerSettings equalizer, int tracks)
    {
        var made = new List<WeakReference>();
        var buffer = new float[4096];
        for (var i = 0; i < tracks; i++)
        {
            var source = new SilentSamples();
            var pipeline = new NavaPipeline(source, equalizer, new Lock());
            pipeline.Read(buffer, 0, buffer.Length);
            made.Add(new WeakReference(source));
        }

        return made;
    }

    private static int Alive(List<WeakReference> references)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        return references.Count(r => r.IsAlive);
    }

    [Fact]
    public void The_audio_chains_of_finished_tracks_are_collected()
    {
        var equalizer = new EqualizerSettings(); // the player keeps one for as long as it lives
        var sources = PlayTracks(equalizer, 20);

        Assert.True(Alive(sources) <= 1, $"{Alive(sources)} of 20 finished audio chains are still held");
        GC.KeepAlive(equalizer);
    }

    [Fact]
    public void A_changed_equalizer_still_reaches_the_playing_chain()
    {
        var equalizer = new EqualizerSettings();
        var pipeline = new NavaPipeline(new ConstantSamples(), equalizer, new Lock()) { Volume = 1 };
        var buffer = new float[4096];
        pipeline.Read(buffer, 0, buffer.Length);
        var flat = buffer[^1];

        equalizer.Bypass = false;
        for (var band = 0; band < EqualizerSettings.BandCount; band++)
            equalizer.SetGain(band, -14);
        pipeline.Read(buffer, 0, buffer.Length);

        Assert.True(Math.Abs(buffer[^1]) < Math.Abs(flat) * 0.9f, $"{flat} then {buffer[^1]}");
    }

    private sealed class ConstantSamples : ISampleProvider
    {
        private int _n;

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(44100, 2);

        public int Read(float[] buffer, int offset, int count)
        {
            for (var i = 0; i < count; i++)
                buffer[offset + i] = 0.25f * MathF.Sin(2 * MathF.PI * 1000 * (_n++ / 2) / 44100f);
            return count;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<WeakReference> SwitchLooks(MediaPlayer player, int times)
    {
        var made = new List<WeakReference>();
        for (var i = 0; i < times; i++)
        {
            var session = new SkinSession(EmberSkin.Build(), player, new FakeHost(), new AvaloniaImageDecoder(), new MemoryPreferences());
            session.Start();
            session.Tick(TimeSpan.FromMilliseconds(20));
            made.Add(new WeakReference(session));
            session.Dispose();
        }

        return made;
    }

    [Fact]
    public void A_look_that_was_switched_away_from_is_collected()
    {
        TestPlatform.Ensure();
        var player = new MediaPlayer(new FakeEngine(), new FakeInfoReader()); // lives as long as the app
        var sessions = SwitchLooks(player, 6);

        Assert.True(Alive(sessions) <= 1, $"{Alive(sessions)} of 6 closed looks are still held");
        GC.KeepAlive(player);
    }
}
