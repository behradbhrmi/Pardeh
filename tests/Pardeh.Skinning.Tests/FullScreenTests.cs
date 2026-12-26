// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: FullScreenTests.cs
// 
// ====================================================

using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Pardeh.Core.Input;
using Pardeh.Core.Playback;
using Pardeh.Engine;
using Pardeh.UI;
using Pardeh.UI.Rendering;
using Xunit;

namespace Pardeh.Skinning.Tests;

/// <summary>What the full-screen controls write, and the player features they added.</summary>
public sealed class FullScreenTextTests
{
    [Theory]
    [InlineData("Sample.Film.2004.1080p.BluRay.10bit.x265.GROUP.Dubbed", "Sample Film (2004)")]
    [InlineData("2001.A.Space.Odyssey.1968.2160p.UHD", "2001 A Space Odyssey (1968)")]
    [InlineData("1917.2019.720p.WEB-DL", "1917 (2019)")]
    [InlineData("Some_Show_s1e2_720p_HDTV", "Some Show · S01E02")]
    [InlineData("A Film (1999)", "A Film (1999)")]
    [InlineData("Home movie.1080p", "Home movie")]
    [InlineData("holiday in the hills", "holiday in the hills")]
    [InlineData("v1.2 notes", "v1.2 notes")]
    [InlineData("2012", "2012")]
    [InlineData("1080p", "1080p")]
    public void A_release_file_name_reads_as_a_title(string name, string expected) =>
        Assert.Equal(expected, PlaybackText.CleanVideoTitle(name));

    [Theory]
    [InlineData(1920, 800, "1080p")]
    [InlineData(3840, 1600, "4K")]
    [InlineData(1280, 534, "720p")]
    [InlineData(720, 576, "576p")]
    public void A_cinema_shaped_picture_keeps_its_class(int width, int height, string expected) =>
        Assert.Equal(expected, PlaybackText.ResolutionLabel(width, height));

    [Fact]
    public void The_ending_time_follows_the_play_speed()
    {
        var now = new DateTime(2026, 1, 1, 22, 51, 0);
        Assert.Equal("Ends at 23:41", PlaybackText.EndsAt(now, 4857, 7864, 1));
        Assert.Equal("Ends at 23:31 · 40:05 at 1.25×", PlaybackText.EndsAt(now, 4857, 7864, 1.25));
        Assert.Null(PlaybackText.EndsAt(now, 10, 0, 1));
    }

    private static (MediaPlayer Player, FakeEngine Engine) Playing()
    {
        var engine = new FakeEngine { VideoSize = (1920, 800) };
        var player = new MediaPlayer(engine, new FakeInfoReader());
        player.OpenFiles(["C:/media/one.mp4", "C:/media/two.mp4"]);
        return (player, engine);
    }

    [Fact]
    public void Audio_delay_steps_and_starts_at_zero_for_the_next_item()
    {
        var (player, _) = Playing();
        player.NudgeAudioDelay(1);
        player.NudgeAudioDelay(1);
        Assert.Equal(TimeSpan.FromMilliseconds(100), player.AudioDelay);
        Assert.Equal("+0.10 s", MediaPlayer.DescribeAudioDelay(player.AudioDelay));
        player.SetAudioDelay(TimeSpan.FromSeconds(-99));
        Assert.Equal(TimeSpan.FromSeconds(-10), player.AudioDelay);
        player.Next();
        Assert.Equal(TimeSpan.Zero, player.AudioDelay);
    }

    [Fact]
    public void A_frame_step_pauses_first()
    {
        var (player, engine) = Playing();
        Assert.True(player.StepFrame());
        Assert.Equal(PlayState.Paused, player.PlayState);
        Assert.Equal(1, engine.Steps);
        player.Stop();
        Assert.False(player.StepFrame());
    }

    [Fact]
    public void Frame_step_and_audio_delay_are_commands_Pardeh_can_run()
    {
        foreach (var id in new[] { KeyCmd.FrameStep, KeyCmd.AudioDelayUp, KeyCmd.AudioDelayDown })
            Assert.True(KeyCommandCatalog.Find(id)!.Supported, id);
    }
}

/// <summary>The three layouts drawn over a stand-in picture: what is on them, that it fits, and what presses do.</summary>
[Collection("Avalonia rendering")]
public sealed class FullScreenControlTests
{
    private sealed class Host : IFullScreenHost
    {
        public AppSettings Settings { get; } = new();
        public int Saved, Exits, SubtitleLookUps;
        public List<string> Commands { get; } = [];
        public void SaveSettings() => Saved++;

        public IReadOnlyList<FullScreenChoice> SubtitleChoices()
        {
            SubtitleLookUps++;
            return [new("English", () => false, () => { }), new("French", () => false, () => { })];
        }

        public void LoadSubtitleFile() => Commands.Add("loadSubtitles");
        public void LoadAudioFile() => Commands.Add("loadAudio");
        public void SetAspect(string key) => Commands.Add("aspect:" + key);
        public void RunCommand(string command) => Commands.Add(command);
        public void NameMarker() => Commands.Add("nameMarker");
        public string? KeyText(string command) => "K";
        public void ExitFullScreen() => Exits++;
    }

    private sealed class Preview : ISeekPreview
    {
        private readonly VideoFrame _frame;
        public List<TimeSpan> Asked { get; } = [];
        public bool Disposed;

        public Preview()
        {
            var pixels = new byte[256 * 108 * 4];
            for (var i = 0; i < pixels.Length; i += 4)
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (80, 110, (byte)(i / 600 % 255), 255);
            _frame = new VideoFrame(256, 108, pixels, 1);
        }

        public void Request(TimeSpan at) => Asked.Add(at);
        public VideoFrame? Picture(TimeSpan at) => _frame;
        public void Dispose() => Disposed = true;
    }

    private sealed class Stage
    {
        public Host Host { get; } = new();
        public FakeEngine Engine { get; } = new() { VideoSize = (1920, 800) };
        public Preview Preview { get; } = new();
        public MediaPlayer Player { get; }
        public FullScreenControls Controls { get; } = new();
        public DateTime Now = new(2026, 1, 1, 22, 51, 0);
        public Size Size;

        public Stage(string layout, double width, double height)
        {
            Engine.Preview = Preview;
            Engine.Tracks.AddRange([new AudioTrack("x", 1, "German"), new AudioTrack("x", 2, "English")]);
            Engine.ChapterList.AddRange([new Chapter("Opening", TimeSpan.Zero, TimeSpan.FromSeconds(60)), new Chapter("The Market", TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(180))]);
            Player = new MediaPlayer(Engine, new FakeInfoReader());
            Player.OpenFiles(["C:/media/Sample.Film.2004.1080p.BluRay.x265.mkv", "C:/media/two.mp4"]);
            Engine.Position = TimeSpan.FromSeconds(111);
            Host.Settings.FullScreenLayout = layout;
            Host.Settings.ModernFullScreenBar = true;
            Controls.Host = Host;
            Controls.Now = () => Now;
            Size = new Size(width, height);
            Controls.Activity();
            Now += TimeSpan.FromSeconds(1);
        }

        public void Draw(string? picture = null)
        {
            TestPlatform.Ensure();
            using var bitmap = new RenderTargetBitmap(new PixelSize((int)Size.Width, (int)Size.Height), new Vector(96, 96));
            using (var context = bitmap.CreateDrawingContext())
            {
                context.FillRectangle(Brushes.Black, new Rect(Size));
                context.FillRectangle(new SolidColorBrush(Color.FromRgb(72, 66, 58)), new Rect(0, Size.Height * 0.13, Size.Width, Size.Height * 0.74));
                Controls.Draw(context, Size, Player);
            }

            // PARDEH_FULLSCREEN_SHOTS=<folder> keeps the pictures, to look at.
            if (picture is not null && Environment.GetEnvironmentVariable("PARDEH_FULLSCREEN_SHOTS") is { Length: > 0 } folder)
            {
                Directory.CreateDirectory(folder);
                bitmap.Save(Path.Combine(folder, picture + ".png"), PngBitmapEncoderOptions.Default);
            }
        }

        public bool Has(string id) => Controls.Buttons.Any(b => b.Id == id || b.Id.EndsWith(":" + id, StringComparison.Ordinal));

        /// <summary>Presses a button of the last frame by its name (a menu row by its text) and draws again.</summary>
        public void Click(string id)
        {
            var button = Controls.Buttons.Last(b => b.Id == id || (b.Id.StartsWith("popup:", StringComparison.Ordinal) && b.Id.EndsWith(":" + id, StringComparison.Ordinal)));
            var centre = button.Area.Center;
            Assert.True(Controls.Press(centre, Player));
            Controls.Release();
            Draw();
        }
    }

    public static TheoryData<string, int, int> Screens()
    {
        var data = new TheoryData<string, int, int>();
        foreach (var layout in new[] { "Cinema", "Panel", "Bar" })
        {
            foreach (var (width, height) in new[] { (1920, 1080), (3840, 2160), (1280, 720), (1024, 768), (800, 600), (640, 360), (420, 740) })
                data.Add(layout, width, height);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Screens))]
    public void Every_layout_fits_every_screen(string layout, int width, int height) => TestPlatform.OnUiThread(() =>
    {
        var stage = new Stage(layout, width, height);
        stage.Draw($"{layout}-{width}x{height}");
        var buttons = stage.Controls.Buttons;
        foreach (var needed in new[] { "playpause", "speed", "more", "exit", "time" })
            Assert.True(buttons.Any(b => b.Id == needed), $"{needed} is missing");
        foreach (var (id, area) in buttons)
            Assert.True(area.X >= -0.5 && area.Y >= -0.5 && area.Right <= width + 0.5 && area.Bottom <= height + 0.5, $"{id} is off the screen: {area}");
        for (var i = 0; i < buttons.Count; i++)
        {
            for (var j = i + 1; j < buttons.Count; j++)
            {
                var both = buttons[i].Area.Intersect(buttons[j].Area);
                Assert.True(both.Width < 1 || both.Height < 1, $"{buttons[i].Id} and {buttons[j].Id} overlap");
            }
        }

        Assert.True(stage.Controls.SeekArea.Width >= 100, "the seek bar is too short");
        Assert.InRange(stage.Controls.BottomInset, 1, height * 0.5);
    });

    [Theory]
    [InlineData("Cinema")]
    [InlineData("Panel")]
    [InlineData("Bar")]
    public void The_menus_open_work_and_close(string layout) => TestPlatform.OnUiThread(() =>
    {
        var stage = new Stage(layout, 1920, 1080);
        stage.Draw();

        stage.Click("speed");
        stage.Draw($"{layout}-menu-speed");
        stage.Click("1.5×");
        Assert.Equal(1.5, stage.Player.Rate);
        stage.Draw($"{layout}-at-speed");
        Assert.True(stage.Controls.ClosePopup());
        stage.Draw();

        stage.Click("subtitles");
        stage.Draw($"{layout}-menu-tracks");
        stage.Click("English"); // the audio column's: it comes first, the subtitle one is drawn after
        stage.Click("subtitles"); // the button that opened it closes it
        Assert.False(stage.Controls.ClosePopup());

        stage.Click("picture");
        stage.Click("16:9");
        Assert.Contains("aspect:16:9", stage.Host.Commands);

        stage.Click("more");
        stage.Draw($"{layout}-menu-more");
        stage.Click("Media information");
        stage.Draw($"{layout}-menu-info");
        stage.Click("‹  Back");
        stage.Click("Sleep timer");
        stage.Click("30 minutes");
        Assert.True(stage.Player.SleepTimerActive);

        stage.Click("more");
        stage.Click("Controls");
        stage.Draw($"{layout}-menu-layout");
        stage.Click("Floating panel");
        Assert.Equal("Panel", stage.Host.Settings.FullScreenLayout);
        Assert.True(stage.Host.Saved > 0);

        stage.Controls.ClosePopup();
        stage.Draw();
        stage.Click("exit");
        Assert.Equal(1, stage.Host.Exits);
    });

    [Fact]
    public void Everything_switched_on_shows_in_the_classic_style() => TestPlatform.OnUiThread(() =>
    {
        var stage = new Stage("Cinema", 1920, 1080);
        stage.Host.Settings.ModernFullScreenBar = false;
        stage.Player.Rate = 1.25;
        stage.Player.Shuffle = true;
        stage.Player.Loop = true;
        stage.Player.StartSleepTimer(TimeSpan.FromMinutes(25));
        stage.Player.SetSectionStart();
        stage.Player.SetAudioDelay(TimeSpan.FromMilliseconds(50));
        stage.Draw("Cinema-classic-busy");
        Assert.True(stage.Has("shuffle"));
    });

    [Fact]
    public void A_click_on_the_right_hand_time_swaps_it() => TestPlatform.OnUiThread(() =>
    {
        var stage = new Stage("Cinema", 1920, 1080);
        stage.Draw();
        stage.Click("time");
        Assert.False(stage.Host.Settings.FullScreenShowRemaining);
        stage.Click("time");
        Assert.True(stage.Host.Settings.FullScreenShowRemaining);
    });

    [Fact]
    public void Pointing_at_the_seek_bar_asks_for_a_preview_of_that_place() => TestPlatform.OnUiThread(() =>
    {
        var stage = new Stage("Cinema", 1920, 1080);
        stage.Draw();
        var seek = stage.Controls.SeekArea;
        stage.Controls.PointerAt(new Point(seek.X + seek.Width * 0.75, seek.Center.Y), stage.Player);
        stage.Draw("Cinema-preview");
        Assert.InRange(stage.Preview.Asked[^1].TotalSeconds, 133, 137); // three quarters of three minutes
        Assert.Equal(111, stage.Player.CurrentPosition); // pointing does not seek

        stage.Controls.Reset();
        Assert.True(stage.Preview.Disposed);
    });

    [Fact]
    public void With_previews_off_no_reader_is_asked() => TestPlatform.OnUiThread(() =>
    {
        var stage = new Stage("Panel", 1920, 1080);
        stage.Host.Settings.FullScreenSeekPreview = false;
        stage.Draw();
        var seek = stage.Controls.SeekArea;
        stage.Controls.PointerAt(seek.Center, stage.Player);
        stage.Draw("Panel-preview-off");
        Assert.Empty(stage.Preview.Asked);
    });

    [Fact]
    public void An_open_subtitle_menu_follows_to_the_next_video() => TestPlatform.OnUiThread(() =>
    {
        var stage = new Stage("Cinema", 1920, 1080);
        stage.Draw();
        stage.Click("subtitles");
        stage.Draw();
        Assert.Equal(1, stage.Host.SubtitleLookUps); // once, however often it is drawn

        stage.Player.Next();
        stage.Draw();
        stage.Draw();
        Assert.Equal(2, stage.Host.SubtitleLookUps);
    });

    [Fact]
    public void A_clock_set_back_does_not_hold_them_on_the_screen() => TestPlatform.OnUiThread(() =>
    {
        var stage = new Stage("Cinema", 1920, 1080);
        stage.Draw();
        stage.Now -= TimeSpan.FromHours(1);
        Assert.False(stage.Controls.IsShown);
        stage.Controls.Activity();
        Assert.True(stage.Controls.IsShown);
    });

    [Fact]
    public void They_hide_when_idle_but_stay_under_the_pointer_and_with_a_menu_open() => TestPlatform.OnUiThread(() =>
    {
        var stage = new Stage("Cinema", 1920, 1080);
        stage.Draw();
        var play = stage.Controls.Buttons.Single(b => b.Id == "playpause").Area.Center;

        stage.Controls.PointerAt(play, stage.Player);
        stage.Now += TimeSpan.FromSeconds(10);
        stage.Draw();
        Assert.True(stage.Controls.IsShown); // the pointer rests on them

        stage.Controls.PointerLeft();
        stage.Now += TimeSpan.FromSeconds(4);
        Assert.False(stage.Controls.IsShown);
        stage.Host.Settings.FullScreenProgressLine = true;
        stage.Draw("Cinema-hidden-line");
        Assert.Equal(0, stage.Controls.BottomInset);

        // A tap on hidden controls only brings them up.
        var playing = stage.Player.PlayState;
        Assert.False(stage.Controls.Press(play, stage.Player));
        Assert.Equal(playing, stage.Player.PlayState);
        Assert.True(stage.Controls.IsShown);

        stage.Draw();
        stage.Controls.PointerLeft();
        stage.Click("more");
        stage.Controls.PointerLeft();
        stage.Now += TimeSpan.FromSeconds(10);
        Assert.True(stage.Controls.IsShown);
    });
}

/// <summary>The previews, frame stepping and file details with the real engine, on a video made for the test.</summary>
public sealed class FullScreenEngineTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("pardeh-fullscreen").FullName;

    private string MakeVideo()
    {
        Assert.SkipWhen(FfmpegTool.Tool is null, "ffmpeg is not in tools/ffmpeg (scripts/get-ffmpeg.ps1)");
        var path = Path.Combine(_folder, "clip.mkv");
        // 12 s at 25 pictures a second, a key picture every 5 s, no sound (so no audio device is needed).
        FfmpegTool.Run("-f", "lavfi", "-i", "testsrc=size=640x360:rate=25:duration=12", "-c:v", "mpeg4", "-g", "125", "-q:v", "4", path);
        return path;
    }

    private static bool WaitFor(Func<bool> done, int milliseconds = 5000)
    {
        for (var waited = 0; waited < milliseconds; waited += 10)
        {
            if (done())
                return true;
            Thread.Sleep(10);
        }

        return done();
    }

    [Fact]
    public void A_preview_comes_first_from_the_key_picture_then_from_the_place_itself()
    {
        var path = MakeVideo();
        using var engine = new MediaEngine();
        engine.Open(path);
        using var preview = engine.OpenSeekPreview(path);
        Assert.NotNull(preview);

        var wanted = TimeSpan.FromSeconds(8);
        preview.Request(wanted);
        Assert.True(WaitFor(() => preview.Picture(wanted) is { } p && Math.Abs((p.Time - wanted).TotalSeconds) < 0.1), "no picture of the place");
        var picture = preview.Picture(wanted)!;
        Assert.Equal(256, picture.Width);
        Assert.Equal(144, picture.Height);

        // Back again, and quickly over several places: the last asked for is the one that ends up made.
        foreach (var second in new[] { 1, 11, 3, 6 })
            preview.Request(TimeSpan.FromSeconds(second));
        var last = TimeSpan.FromSeconds(6);
        Assert.True(WaitFor(() => preview.Picture(last) is { } p && Math.Abs((p.Time - last).TotalSeconds) < 0.1), "the last request was lost");
    }

    [Fact]
    public void Stepping_shows_one_picture_at_a_time_and_playing_goes_on_from_there()
    {
        var path = MakeVideo();
        using var engine = new MediaEngine();
        engine.Open(path);
        engine.Position = TimeSpan.FromSeconds(3);
        // After a seek the picture runs up to the place; it is there once it stops changing.
        Assert.True(WaitFor(() => engine.CurrentVideoFrame is { } f && Math.Abs(f.Time.TotalSeconds - 3) < 0.01), "no picture at the start");
        Thread.Sleep(200);
        var first = engine.CurrentVideoFrame!.Time;

        for (var step = 1; step <= 20; step++)
        {
            Assert.True(engine.StepFrame());
            var expected = first + TimeSpan.FromMilliseconds(40 * step);
            Assert.True(WaitFor(() => Math.Abs((engine.CurrentVideoFrame!.Time - expected).TotalMilliseconds) < 5),
                $"step {step} shows {engine.CurrentVideoFrame!.Time}, not {expected}");
        }

        // Twenty pictures on (more than the half second that counts as a jump back): it must stay.
        var held = engine.CurrentVideoFrame!.Time;
        Thread.Sleep(300);
        Assert.Equal(held, engine.CurrentVideoFrame!.Time);
        Assert.InRange((engine.Position - held).TotalMilliseconds, -5, 5);

        engine.Play();
        Assert.True(WaitFor(() => engine.CurrentVideoFrame!.Time > held + TimeSpan.FromMilliseconds(200)), "playing did not go on");
        Assert.True(engine.Position > held);
    }

    [Fact]
    public void The_file_details_name_the_streams()
    {
        var path = MakeVideo();
        using var engine = new MediaEngine();
        var details = engine.ReadDetails(path);
        Assert.Contains(details, d => d is { Label: "Picture size", Value: "640 × 360" });
        Assert.Contains(details, d => d is { Label: "Frame rate", Value: "25 fps" });
        Assert.Contains(details, d => d.Label == "Video" && d.Value.Contains("8-bit", StringComparison.Ordinal));
    }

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
}
