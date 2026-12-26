// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: PerfBench.cs
// 
// ====================================================

using System.Diagnostics;
using Pardeh.Core.Library;
using Pardeh.Core.Playback;
using Pardeh.Skinning.Runtime;
using Pardeh.UI.FullMode;
using Pardeh.UI.Rendering;

namespace Pardeh.Skinning.Tests;

/// <summary>
/// Measurements of the hot paths, off unless PARDEH_BENCH=1. They print numbers and assert nothing, so that a slow machine
/// never fails the build; the allocation limits that must hold are tested in <see cref="PerformanceTests"/>.
/// </summary>
[Collection("Avalonia rendering")]
public sealed partial class PerfBench
{
    private static bool Enabled => Environment.GetEnvironmentVariable("PARDEH_BENCH") == "1";

    private static void Report(string line)
    {
        if (Environment.GetEnvironmentVariable("PARDEH_BENCH_OUT") is { Length: > 0 } file)
            File.AppendAllText(file, line + Environment.NewLine);
        try
        {
            TestContext.Current.TestOutputHelper?.WriteLine(line);
        }
        catch (InvalidOperationException)
        {
            // The interface thread carries the context of the test that started it, which may be over; the file has the line.
        }
    }

    /// <summary>Runs <paramref name="action"/> repeatedly and reports the time and the bytes allocated per run.</summary>
    internal static (double Microseconds, double Bytes) Measure(int runs, Action action)
    {
        for (var i = 0; i < Math.Min(runs, 200); i++)
            action(); // warm-up: tiered compilation, caches
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        var started = Stopwatch.GetTimestamp();
        for (var i = 0; i < runs; i++)
            action();
        return (Stopwatch.GetElapsedTime(started).TotalMilliseconds * 1000 / runs,
            (GC.GetAllocatedBytesForCurrentThread() - bytes) / (double)runs);
    }

    private static IEnumerable<(string Key, Func<Pardeh.Skinning.Model.SkinPackage> Build)> Looks()
    {
        yield return ("pardeh", () => FullModeSkin.Build(null));
        yield return ("ember", EmberSkin.Build);
        yield return ("aero10", TenSkin.Build);
        yield return ("horizon", HorizonSkin.Build);
        yield return ("fluent-phone", () => PhoneSkin.Build("fluent-phone"));
        // The imported original, when this machine has it: the biggest script load of all.
        if (Pardeh.Skinning.Wmp.WmpResources.Find() is { } resources)
            yield return ("wmp9", () => Pardeh.Skinning.Wmp.WmzLoader.FromNode(
                Pardeh.Skinning.Wmp.MainAppSkin.Adapt(new Pardeh.Skinning.Wmp.WszDecoder(resources.GetText("res://wmploc/RT_TEXT/MAINAPPSKIN.WSZ")!, resources.GetString).Decode()),
                "wmp9://mainappskin"));
    }

    private static (SkinSession Session, MediaPlayer Player) StartLook(Func<Pardeh.Skinning.Model.SkinPackage> build, bool playing, int queue)
    {
        var player = new MediaPlayer(new FakeEngine(), new FakeInfoReader());
        var session = new SkinSession(build(), player, new FakeHost(), new AvaloniaImageDecoder(), new MemoryPreferences()) { Resources = Pardeh.Skinning.Wmp.WmpResources.Find() };
        session.Start();
        if (playing)
            player.OpenFiles(Enumerable.Range(1, queue).Select(i => $"C:/media/song {i}.mp3"));
        for (var i = 0; i < 40; i++)
            session.Tick(TimeSpan.FromMilliseconds(100));
        return (session, player);
    }

    [Fact]
    public void Drawing_a_frame()
    {
        if (!Enabled)
            Assert.Skip("set PARDEH_BENCH=1");
        TestPlatform.Ensure();
        TestPlatform.OnUiThread(() =>
        {
            foreach (var (key, build) in Looks())
            {
                var (session, _) = StartLook(build, playing: true, queue: 40);
                using (session)
                {
                    var view = session.CurrentView!;
                    var renderer = new SkinRenderer();
                    using var target = new Avalonia.Media.Imaging.RenderTargetBitmap(
                        new Avalonia.PixelSize(Math.Max(1, (int)view.Root.Width), Math.Max(1, (int)view.Root.Height)));
                    var (us, bytes) = Measure(300, () =>
                    {
                        using var context = target.CreateDrawingContext();
                        renderer.Render(context, view);
                    });
                    Report($"frame {key}: {us:0} us, {bytes / 1024:0.0} KB, {view.Root.Width}x{view.Root.Height}");
                }
            }
        });
    }

    /// <summary>
    /// One frame of each classic visualization over made-up music, at the 320 pixel buffer the window uses. It is drawn into a
    /// target as small as the buffer's shape allows, so that the figure is the working out of the picture, not its scaling.
    /// PARDEH_BENCH_FRAMES=&lt;folder&gt; also writes each one's buffer after 90 frames, to compare two versions.
    /// </summary>
    [Fact]
    public void Computing_a_visualization()
    {
        if (!Enabled)
            Assert.Skip("set PARDEH_BENCH=1");
        TestPlatform.Ensure();
        TestPlatform.OnUiThread(() =>
        {
            var folder = Environment.GetEnvironmentVariable("PARDEH_BENCH_FRAMES");
            using var target = new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize(32, 26));
            var bounds = new Avalonia.Rect(0, 0, 32, 26);
            for (var index = 0; index < VisualizationCatalog.All.Count; index++)
            {
                var title = VisualizationCatalog.All[index].Title;
                var time = 0.0;
                using var renderer = new VisualizationRenderer { Source = new DemoTap(() => time) };
                void Frame()
                {
                    time += 1.0 / 60;
                    using var context = target.CreateDrawingContext();
                    renderer.Render(context, bounds, index, null, 1.0 / 60);
                }

                if (folder is { Length: > 0 })
                {
                    for (var i = 0; i < 90; i++)
                        Frame();
                    var buffer = (byte[])typeof(VisualizationRenderer).GetField("_frame", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(renderer)!;
                    File.WriteAllBytes(Path.Combine(folder, $"viz-{index:00}.bin"), buffer);
                }

                var (us, bytes) = Measure(300, Frame);
                Report($"viz {title}: {us:0} us, {bytes / 1024:0.0} KB");
            }
        });
    }

    [Fact]
    public void Loading_a_look()
    {
        if (!Enabled)
            Assert.Skip("set PARDEH_BENCH=1");
        TestPlatform.Ensure();
        foreach (var (key, build) in Looks())
        {
            double art = 0, start = 0;
            for (var run = 0; run < 3; run++)
            {
                var t0 = Stopwatch.GetTimestamp();
                var package = build();
                var t1 = Stopwatch.GetTimestamp();
                using var session = new SkinSession(package, new MediaPlayer(new FakeEngine(), new FakeInfoReader()), new FakeHost(), new AvaloniaImageDecoder(), new MemoryPreferences()) { Resources = Pardeh.Skinning.Wmp.WmpResources.Find() };
                session.Start();
                session.Tick(TimeSpan.FromMilliseconds(15));
                art = Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds; // the last run is the warm one
                start = Stopwatch.GetElapsedTime(t1).TotalMilliseconds;
                if (run == 0)
                    Report($"load {key} first: build {art:0} ms, session {start:0} ms");
            }

            Report($"load {key} warm: build {art:0} ms, session {start:0} ms");
        }
    }

    /// <summary>What starting a track costs, over up to 60 files of the folder in PARDEH_BENCH_MEDIA (read only; no names are printed).</summary>
    [Fact]
    public void Opening_a_track()
    {
        var folder = Environment.GetEnvironmentVariable("PARDEH_BENCH_MEDIA");
        if (!Enabled || folder is not { Length: > 0 })
            Assert.Skip("set PARDEH_BENCH=1 and PARDEH_BENCH_MEDIA");
        var all = Directory.EnumerateFiles(folder, "*.*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
            .Where(f => Pardeh.Nava.NavaPlayer.IsAudioFile(f)).ToList();
        var files = all.Where((_, i) => i % Math.Max(1, all.Count / 60) == 0).Take(60).ToList();
        var open = new List<double>();
        var chapters = new List<double>();
        var tracks = new List<double>();
        foreach (var pass in new[] { 0, 1 }) // the first pass brings the files into the system's cache
        {
            foreach (var file in files)
            {
                var t0 = Stopwatch.GetTimestamp();
                using var source = Pardeh.Nava.NavaPlayer.OpenSource(file, out _);
                var t1 = Stopwatch.GetTimestamp();
                Pardeh.Nava.FfmpegAudioSource.ListChapters(file);
                var t2 = Stopwatch.GetTimestamp();
                Pardeh.Nava.FfmpegAudioSource.ListTracks(file);
                if (pass == 0)
                    continue;
                open.Add(Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds);
                chapters.Add(Stopwatch.GetElapsedTime(t1, t2).TotalMilliseconds);
                tracks.Add(Stopwatch.GetElapsedTime(t2).TotalMilliseconds);
            }
        }

        static string Of(List<double> times) => $"median {times.Order().ElementAt(times.Count / 2):0.0} ms, worst {times.Max():0.0} ms";
        Report($"open {files.Count} files, decoder: {Of(open)}");
        Report($"open {files.Count} files, chapters again: {Of(chapters)}");
        Report($"open {files.Count} files, audio tracks again: {Of(tracks)}");
    }

    [Fact]
    public void Skin_update_per_tick()
    {
        if (!Enabled)
            Assert.Skip("set PARDEH_BENCH=1");
        TestPlatform.Ensure();
        foreach (var (key, build) in Looks())
        {
            foreach (var playing in new[] { false, true })
            {
                var engine = new FakeEngine();
                var player = new MediaPlayer(engine, new FakeInfoReader());
                using var session = new SkinSession(build(), player, new FakeHost(), new AvaloniaImageDecoder(), new MemoryPreferences()) { Resources = Pardeh.Skinning.Wmp.WmpResources.Find() };
                session.Start();
                if (playing)
                    player.OpenFiles(["C:/media/song.mp3"]);
                for (var i = 0; i < 20; i++)
                    session.Tick(TimeSpan.FromMilliseconds(100));
                var view = session.CurrentView!;
                var (us, bytes) = Measure(2000, () => session.Tick(TimeSpan.FromMilliseconds(15)));
                Report($"tick {key} {(playing ? "playing" : "stopped")}: {us:0} us, {bytes / 1024:0.0} KB, elements {view.Elements.Count}");
            }
        }
    }

    /// <summary>Sort and filter synthetic 10k / 50k libraries. Set PARDEH_BENCH=1 to print elapsed time and allocations.</summary>
    [Fact]
    public void Sorting_and_filtering_a_large_library()
    {
        if (!Enabled)
            Assert.Skip("set PARDEH_BENCH=1");

        foreach (var count in new[] { 10_000, 50_000 })
        {
            var items = Enumerable.Range(0, count).Select(i => new LibraryItem(
                $"/bench/{i:D6}.mp3",
                $"Track {i % 7_500:D5}",
                $"Artist {i % 1_200:D4}",
                $"Album {i % 2_400:D4}",
                i % 8 == 0 ? "Jazz" : "Rock",
                (1980 + i % 45).ToString(),
                i % 18 + 1,
                90 + i % 4_000,
                false,
                1_000_000 + i,
                DateTime.UnixEpoch.AddMinutes(i))).ToList();

            foreach (var field in new[] { SortField.Title, SortField.Artist, SortField.Album })
            {
                var (us, bytes) = Measure(5, () => _ = TrackSort.Sort(items, new SortSpec(field)));
                Report($"library sort {count:N0} by {field}: {us:0} us, {bytes / 1024:0.0} KB");
            }

            var (filterUs, filterBytes) = Measure(5, () =>
                _ = items.Count(i => QueueFilter.Contains(i.Title, "track 0042") || QueueFilter.Contains(i.Artist, "artist 0042")));
            Report($"library filter {count:N0}: {filterUs:0} us, {filterBytes / 1024:0.0} KB");
        }
    }


}
