// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: FramePacerTests.cs
// 
// ====================================================

using Pardeh.Core.Playback;
using Pardeh.Skinning.Runtime;
using Pardeh.UI;
using Pardeh.UI.FullMode;
using Pardeh.UI.Rendering;

namespace Pardeh.Skinning.Tests;

/// <summary>The tick runs fast while something plays, moves or changes, and rests otherwise.</summary>
[Collection("Avalonia rendering")]
public sealed class FramePacerTests
{
    private static TimeSpan At(double seconds) => TimeSpan.FromSeconds(seconds);

    private static Pace Rest(FramePacer pacer, double at, bool changed = false) =>
        pacer.Next(At(at), visible: true, playing: false, moving: false, changed);

    [Fact]
    public void Playing_draws_every_tick_at_the_full_rate()
    {
        var pacer = new FramePacer();

        foreach (var at in new[] { 10.0, 10.015, 60.0 })
            Assert.Equal(new Pace(true, FramePacer.Fast), pacer.Next(At(at), true, playing: true, moving: false, changed: false));
    }

    [Fact]
    public void Something_moving_keeps_the_full_rate()
    {
        var pacer = new FramePacer();

        Assert.Equal(new Pace(true, FramePacer.Fast), pacer.Next(At(10), true, false, moving: true, changed: false));
    }

    [Fact]
    public void A_change_is_drawn_and_the_full_rate_lingers_then_rests()
    {
        var pacer = new FramePacer();

        Assert.Equal(new Pace(true, FramePacer.Fast), Rest(pacer, 10, changed: true));
        Assert.Equal(new Pace(true, FramePacer.Fast), Rest(pacer, 11.9));
        Assert.Equal(FramePacer.Resting, Rest(pacer, 12.1).Interval);
    }

    [Fact]
    public void At_rest_the_window_is_drawn_only_now_and_then()
    {
        var pacer = new FramePacer();

        var drawn = Enumerable.Range(0, 100).Count(i => Rest(pacer, 10 + i * 0.1).Draw);

        Assert.InRange(drawn, 15, 21); // ten seconds, one safety drawing each half second
    }

    [Fact]
    public void Input_wakes_a_resting_tick_once()
    {
        var pacer = new FramePacer();
        Rest(pacer, 10);

        Assert.True(pacer.Wake(At(20)));
        Assert.False(pacer.Wake(At(20.5)));
        Assert.Equal(new Pace(true, FramePacer.Fast), Rest(pacer, 20.5));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Out_of_sight_nothing_is_drawn(bool playing)
    {
        var pace = new FramePacer().Next(At(10), visible: false, playing, moving: true, changed: true);

        Assert.False(pace.Draw);
        Assert.Equal(playing ? FramePacer.HiddenPlaying : FramePacer.HiddenResting, pace.Interval);
    }

    public static TheoryData<string> Looks => ["pardeh", "ember", "aero10", "horizon", "fluent-phone", "glass-phone", "winamp-phone", "luna", "fluent"];

    /// <summary>With nothing playing a look must settle: one that changes something on every tick would never rest.</summary>
    [Theory]
    [MemberData(nameof(Looks))]
    public void A_look_with_nothing_playing_stops_changing(string key)
    {
        TestPlatform.Ensure();
        var build = key switch
        {
            "pardeh" => FullModeSkin.Build(null),
            "ember" => EmberSkin.Build(),
            "aero10" => TenSkin.Build(),
            "horizon" => HorizonSkin.Build(),
            _ when PhoneSkin.IsPhoneKey(key) => PhoneSkin.Build(key),
            _ => FullModeDesigner.Build(FullModeDesign.All.Single(d => d.Key == key)),
        };
        using var session = new SkinSession(build, new MediaPlayer(new FakeEngine(), new FakeInfoReader()), new FakeHost(), new AvaloniaImageDecoder(), new MemoryPreferences());
        session.Start();
        for (var i = 0; i < 100; i++)
            session.Tick(TimeSpan.FromMilliseconds(100));

        var before = session.ChangeCount;
        for (var i = 0; i < 100; i++)
            session.Tick(TimeSpan.FromMilliseconds(100));

        Assert.Equal(before, session.ChangeCount);
    }

    [Fact]
    public void A_change_to_an_element_is_counted()
    {
        TestPlatform.Ensure();
        using var session = new SkinSession(EmberSkin.Build(), new MediaPlayer(new FakeEngine(), new FakeInfoReader()), new FakeHost(), new AvaloniaImageDecoder(), new MemoryPreferences());
        session.Start();
        var before = session.ChangeCount;

        session.CurrentView!.Root.Set("alpha", 200.0);

        Assert.True(session.ChangeCount > before);
    }
}
