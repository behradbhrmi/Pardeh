// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: SmallFixesTests.cs
// 
// ====================================================

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Pardeh.Core.Playback;
using Pardeh.Engine;
using Pardeh.Ffmpeg;
using Pardeh.Nava;
using Pardeh.UI.Rendering;

namespace Pardeh.Skinning.Tests;

/// <summary>Embedded subtitles by default, right-to-left subtitle text, window edges and the cursor over menus.</summary>
public sealed class SmallFixesTests
{
    private static SubtitleTrack Track(int stream, string label, bool isDefault = false, bool forced = false) =>
        new("film.mkv", stream, label) { IsDefault = isDefault, IsForced = forced };

    [Fact]
    public void The_track_taken_by_default()
    {
        var signs = Track(1, "English – Signs", isDefault: true, forced: true);
        var english = Track(2, "English");
        var persian = Track(3, "Persian", isDefault: true);
        Assert.Equal(persian, MediaPlayer.PickSubtitleTrack([signs, english, persian], null));
        Assert.Equal(english, MediaPlayer.PickSubtitleTrack([signs, english], null));
        Assert.Equal(english, MediaPlayer.PickSubtitleTrack([signs, english, persian], "English"));
        Assert.Equal(signs, MediaPlayer.PickSubtitleTrack([signs], null));
        Assert.Null(MediaPlayer.PickSubtitleTrack([], null));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_video_starts_with_the_subtitles_inside_it_and_off_stays_off(bool show)
    {
        Assert.SkipWhen(!FfmpegLibrary.IsAvailable, $"FFmpeg not available: {FfmpegLibrary.LoadError}");
        var folder = Directory.CreateTempSubdirectory("pardeh-sub-").FullName;
        try
        {
            var path = Path.Combine(folder, "film.mkv");
            MkvSubtitleTests.WriteMkv(path);
            using var player = new MediaPlayer(new MediaEngine(), new TagMediaInfoReader()) { ShowSubtitles = show };
            player.OpenFiles([path]);
            for (var i = 0; i < 200 && player.DefaultSubtitleLoad is null; i++)
            {
                player.Tick(TimeSpan.FromMilliseconds(20));
                await Task.Delay(20, TestContext.Current.CancellationToken);
            }

            Assert.NotNull(player.DefaultSubtitleLoad);
            await player.DefaultSubtitleLoad;
            Assert.Equal("English", player.EmbeddedSubtitle?.Label);
            Assert.Equal(show, player.ShowSubtitles);
        }
        finally
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    [Theory]
    [InlineData("سلام دنیا", true)]
    [InlineData("Google می‌گوید که این درست است", true)]
    [InlineData("- OK, من آمدم", true)]
    [InlineData("שלום", true)]
    [InlineData("Hello there.", false)]
    [InlineData("He said سلام to everyone in the room", false)]
    [InlineData("1999...", false)]
    public void Which_way_a_cue_reads(string text, bool rightToLeft) => Assert.Equal(rightToLeft, Subtitles.IsRightToLeft(text));

    [Theory]
    [InlineData(".من آمدم", "من آمدم.")]
    [InlineData("؟کجا رفتی\n،بعد از آن", "کجا رفتی؟\nبعد از آن،")]
    [InlineData("!؟چی", "چی!؟")]
    [InlineData("من آمدم.", "من آمدم.")]
    [InlineData("...و بعد رفت", "...و بعد رفت")]
    [InlineData(".من آمدم.", ".من آمدم.")]
    [InlineData(".NET را دوست دارم", ".NET را دوست دارم")]
    [InlineData(".5 درصد", ".5 درصد")]
    [InlineData(".Hello", ".Hello")]
    public void Punctuation_typed_at_the_wrong_end_goes_back(string typed, string shown) => Assert.Equal(shown, Subtitles.RepairPunctuation(typed));

    [Theory]
    [InlineData(2, 300, WindowEdge.West)]
    [InlineData(798, 300, WindowEdge.East)]
    [InlineData(400, 1, WindowEdge.North)]
    [InlineData(400, 598, WindowEdge.South)]
    [InlineData(2, 2, WindowEdge.NorthWest)]
    [InlineData(12, 2, WindowEdge.NorthWest)]
    [InlineData(797, 12, WindowEdge.NorthEast)]
    [InlineData(2, 590, WindowEdge.SouthWest)]
    [InlineData(790, 597, WindowEdge.SouthEast)]
    public void Every_edge_and_corner_of_a_window_resizes_it(double x, double y, WindowEdge edge) =>
        Assert.Equal(edge, ResizeGrips.EdgeAt(new Point(x, y), new Size(800, 600)));

    [Theory]
    [InlineData(400, 300)]
    [InlineData(6, 6)]
    [InlineData(790, 12)]
    [InlineData(-1, 300)]
    [InlineData(800, 300)]
    public void The_inside_of_a_window_is_left_alone(double x, double y) => Assert.Null(ResizeGrips.EdgeAt(new Point(x, y), new Size(800, 600)));

    /// <summary>Why the full-screen cursor must be shown while a menu is open: the menu's rows take the canvas's cursor.</summary>
    [Fact]
    public void A_menu_inherits_the_cursor_of_what_it_opens_on() => Assert.True(InputElement.CursorProperty.Inherits);
}
