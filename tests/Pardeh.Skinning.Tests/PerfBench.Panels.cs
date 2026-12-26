// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: PerfBench.Panels.cs
// 
// ====================================================

using System.Reflection;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Pardeh.Core.Library;
using Pardeh.Core.Playback;
using Pardeh.Engine;
using Pardeh.Skinning.Runtime;
using Pardeh.Skinning.Runtime.Elements;
using Pardeh.UI;
using Pardeh.UI.Rendering;

namespace Pardeh.Skinning.Tests;

/// <summary>The panels that write a lot of text: the full-screen controls, subtitles, the library and the list panes.</summary>
public sealed partial class PerfBench
{
    private sealed class QuietHost : IFullScreenHost
    {
        public AppSettings Settings { get; } = new();
        public void SaveSettings() { }
        public IReadOnlyList<FullScreenChoice> SubtitleChoices() => [];
        public void LoadSubtitleFile() { }
        public void LoadAudioFile() { }
        public void SetAspect(string key) { }
        public void RunCommand(string command) { }
        public void NameMarker() { }
        public string? KeyText(string command) => "Ctrl+K";
        public void ExitFullScreen() { }
    }

    private static void MeasureDrawing(string name, int width, int height, Action<DrawingContext> draw)
    {
        using var target = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
        var (us, bytes) = Measure(300, () =>
        {
            using var context = target.CreateDrawingContext();
            draw(context);
        });
        Report($"{name}: {us:0} us, {bytes / 1024:0.0} KB");
    }

    [Fact]
    public void Drawing_the_full_screen_controls()
    {
        if (!Enabled)
            Assert.Skip("set PARDEH_BENCH=1");
        TestPlatform.Ensure();
        TestPlatform.OnUiThread(() =>
        {
            foreach (var layout in new[] { "Cinema", "Panel", "Bar" })
            {
                foreach (var modern in new[] { true, false })
                {
                    var engine = new FakeEngine { VideoSize = (1920, 800) };
                    engine.Tracks.AddRange([new AudioTrack("x", 1, "German"), new AudioTrack("x", 2, "English")]);
                    engine.ChapterList.AddRange([new Chapter("Opening", TimeSpan.Zero, TimeSpan.FromSeconds(60)), new Chapter("The Market", TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(180))]);
                    var player = new MediaPlayer(engine, new FakeInfoReader());
                    player.OpenFiles(["C:/media/Sample.Film.2004.1080p.BluRay.x265.mkv", "C:/media/two.mp4"]);
                    engine.Position = TimeSpan.FromSeconds(111);
                    var host = new QuietHost();
                    host.Settings.FullScreenLayout = layout;
                    host.Settings.ModernFullScreenBar = modern;
                    var now = new DateTime(2026, 1, 1, 22, 51, 0);
                    var controls = new FullScreenControls { Host = host, Now = () => now };
                    controls.Activity();
                    now += TimeSpan.FromSeconds(1);
                    var size = new Size(1920, 1080);
                    MeasureDrawing($"fullscreen {layout} {(modern ? "modern" : "classic")}", 1920, 1080, context => controls.Draw(context, size, player));
                }
            }
        });
    }

    [Fact]
    public void Drawing_a_subtitle()
    {
        if (!Enabled)
            Assert.Skip("set PARDEH_BENCH=1");
        TestPlatform.Ensure();
        TestPlatform.OnUiThread(() =>
        {
            var draw = typeof(SkinRenderer).GetMethod("DrawSubtitle", BindingFlags.NonPublic | BindingFlags.Static)!
                .CreateDelegate<Action<DrawingContext, string, Rect, bool, double>>();
            var picture = new Rect(0, 0, 1920, 1080);
            MeasureDrawing("subtitle two lines, 1080p", 1920, 1080, context =>
                draw(context, "We should leave before the market opens,\nor we will never get across the square.", picture, true, double.PositiveInfinity));
        });
    }

    [Fact]
    public void Drawing_the_library_and_a_list_pane()
    {
        if (!Enabled)
            Assert.Skip("set PARDEH_BENCH=1");
        TestPlatform.Ensure();
        var folder = Path.Combine(Path.GetTempPath(), $"pardeh-bench-lib-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            var items = Enumerable.Range(1, 300).Select(i =>
            {
                var path = Path.Combine(folder, $"song {i:000}.mp3");
                File.WriteAllText(path, "x");
                return new LibraryItem(path, $"A rather long song title that has to be cut, number {i}", $"Artist {i % 17}", $"Album {i % 31}", "Jazz", "2003", i % 12, 200 + i, false, i % 6, DateTime.UtcNow);
            }).ToList();
            var cache = Path.Combine(folder, "library.json");
            File.WriteAllText(cache, JsonSerializer.Serialize(items));
            TestPlatform.OnUiThread(() =>
            {
                foreach (var (name, attributes) in new[]
                {
                    ("library dark", "<LIBRARY id=\"p\" width=\"900\" height=\"600\"/>"),
                    ("library light", "<LIBRARY id=\"p\" width=\"900\" height=\"600\" light=\"true\"/>"),
                    ("list pane", "<LISTPANE id=\"p\" kind=\"skins\" width=\"900\" height=\"600\"/>"),
                    ("list pane glass", "<LISTPANE id=\"p\" kind=\"skins\" glass=\"true\" width=\"900\" height=\"600\"/>"),
                })
                {
                    var library = new MediaLibrary(new FakeInfoReader(), cache);
                    library.LoadCache();
                    var wms = $"<THEME id=\"t\"><VIEW id=\"v\" width=\"900\" height=\"600\">{attributes}</VIEW></THEME>";
                    var package = Pardeh.Skinning.Wmp.WmzLoader.FromFiles(new() { ["t.wms"] = Encoding.UTF8.GetBytes(wms) }, "memory://t");
                    var player = new MediaPlayer(new FakeEngine(), new FakeInfoReader());
                    using var session = new SkinSession(package, player, new FakeHost(), new AvaloniaImageDecoder(), new MemoryPreferences())
                    {
                        Library = library,
                        Playlists = new PlaylistStore(Path.Combine(folder, "Playlists")),
                    };
                    session.Start();
                    player.OpenFiles([items[3].Path]);
                    for (var i = 0; i < 5; i++)
                        session.Tick(TimeSpan.FromMilliseconds(100));
                    var renderer = new SkinRenderer();
                    MeasureDrawing(name, 900, 600, context => renderer.Render(context, session.CurrentView!));
                }
            });
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
