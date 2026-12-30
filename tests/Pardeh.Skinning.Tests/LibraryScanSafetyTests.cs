// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: LibraryScanSafetyTests.cs
// 
// ====================================================

using Pardeh.Core.Library;
using Pardeh.Core.Playback;

namespace Pardeh.Skinning.Tests;

/// <summary>What the user gave the library (ratings, play counts, removals) while a scan runs, or while a drive is away.</summary>
[Collection("MediaSources statics")]
public sealed class LibraryScanSafetyTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("pardeh-scan-").FullName;

    private string Music => Path.Combine(_folder, "music");

    private string Cache => Path.Combine(_folder, "data", "library.json");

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

    /// <summary>Slow over "b-new", and held at "c-new" until released: a scan stopped half way, after it has shown a part.</summary>
    private sealed class HeldReader : IMediaInfoReader
    {
        public readonly ManualResetEventSlim Held = new();
        public readonly ManualResetEventSlim Release = new();

        public MediaItem Read(string source)
        {
            var name = Path.GetFileNameWithoutExtension(source);
            if (name == "b-new")
                Thread.Sleep(1100); // the scan shows what it has about once a second
            if (name == "c-new")
            {
                Held.Set();
                Release.Wait(TimeSpan.FromSeconds(20));
            }

            return new MediaItem(source);
        }
    }

    private sealed class UnavailableSource : ILibrarySourceProvider
    {
        public bool Handles(string folder) => folder == "virtual:unavailable";

        public IEnumerable<SourceFile> Enumerate(string folder, CancellationToken cancel) =>
            throw new IOException("The media source is temporarily unavailable.");
    }

    private string Add(string name)
    {
        Directory.CreateDirectory(Music);
        var path = Path.Combine(Music, name + ".mp3");
        File.WriteAllText(path, name);
        return path;
    }

    private MediaLibrary Open(IMediaInfoReader reader, params string[] more)
    {
        var library = new MediaLibrary(reader, Cache);
        library.Folders.Clear();
        library.Folders.Add(Music);
        library.Folders.AddRange(more); // the app reads its folders before its cache
        library.LoadCache();
        return library;
    }

    private async Task<(MediaLibrary Library, HeldReader Reader, Task Scan, string A, string D, string E)> HoldAScan()
    {
        var a = Add("a");
        var d = Add("d");
        var e = Add("e");
        var first = Open(new FakeInfoReader());
        await first.ScanAsync();
        first.SetRating(d, 5);
        first.SetRating(e, 4);

        Add("b-new");
        Add("c-new");
        var reader = new HeldReader();
        var library = Open(reader);
        var scan = library.ScanAsync();
        Assert.True(reader.Held.Wait(TimeSpan.FromSeconds(20)));
        return (library, reader, scan, a, d, e);
    }

    [Fact]
    public async Task A_play_during_a_scan_does_not_save_a_part_of_the_library()
    {
        var (library, reader, scan, a, d, e) = await HoldAScan();
        try
        {
            library.RecordPlay(a);
            library.Flush();

            // As if the app were closed here.
            var onDisk = Open(new FakeInfoReader());
            Assert.Equal(5, onDisk.Find(d)?.Rating);
            Assert.Equal(4, onDisk.Find(e)?.Rating);
            Assert.NotNull(library.Find(d));
        }
        finally
        {
            reader.Release.Set();
            await scan;
        }
    }

    [Fact]
    public async Task What_changes_during_a_scan_is_still_so_when_it_ends()
    {
        var (library, reader, scan, a, d, e) = await HoldAScan();
        Assert.True(library.IsScanning);
        library.SetRating(a, 3);
        library.SetRating(d, 1);
        library.Remove([e]);
        reader.Release.Set();
        await scan;
        library.Flush();

        foreach (var view in new[] { library, Open(new FakeInfoReader()) })
        {
            Assert.Equal(3, view.Find(a)?.Rating);
            Assert.Equal(1, view.Find(d)?.Rating);
            Assert.Null(view.Find(e));
            Assert.Equal(4, view.Items.Count);
        }

        Assert.False(library.IsScanning);
    }

    [Fact]
    public async Task A_temporarily_unavailable_source_does_not_clear_the_library()
    {
        var track = Add("known");
        var library = Open(new FakeInfoReader(), "virtual:unavailable");
        await library.ScanAsync();
        library.SetRating(track, 5);
        library.RecordPlay(track);
        library.Flush();

        var previous = MediaSources.Provider;
        try
        {
            MediaSources.Provider = new UnavailableSource();
            await library.ScanAsync();

            Assert.Equal(5, library.Find(track)?.Rating);
            Assert.Equal(1, library.Find(track)?.PlayCount);
            var reloaded = Open(new FakeInfoReader(), "virtual:unavailable");
            Assert.Equal(5, reloaded.Find(track)?.Rating);
            Assert.Equal(1, reloaded.Find(track)?.PlayCount);
        }
        finally
        {
            MediaSources.Provider = previous;
        }
    }

    [Fact]
    public async Task A_drive_that_is_away_keeps_its_ratings()
    {
        // A drive letter nothing uses.
        var letter = "ZYXWVQ".FirstOrDefault(c => !Directory.Exists(c + @":\"));
        Assert.SkipWhen(!OperatingSystem.IsWindows() || letter == default, "needs an unused drive letter");
        var away = letter + @":\Music\song.mp3";
        Directory.CreateDirectory(Path.GetDirectoryName(Cache)!);
        File.WriteAllText(Cache, System.Text.Json.JsonSerializer.Serialize(new[]
        {
            new LibraryItem(away, "Song", "", "", "", "", 0, 60, false, 10, DateTime.UnixEpoch) { Rating = 5, PlayCount = 7 },
        }));
        var here = Add("here");

        var folder = letter + @":\Music";
        var library = Open(new FakeInfoReader(), folder);
        await library.ScanAsync();
        library.Flush();

        var again = Open(new FakeInfoReader(), folder);
        Assert.Equal(5, again.Find(away)?.Rating);
        Assert.Equal(7, again.Find(away)?.PlayCount);
        Assert.NotNull(again.Find(here));
    }

    [Fact]
    public async Task A_file_deleted_from_a_drive_that_is_there_leaves_the_library()
    {
        var a = Add("a");
        var b = Add("b");
        var library = Open(new FakeInfoReader());
        await library.ScanAsync();
        File.Delete(b);
        await library.ScanAsync();
        Assert.NotNull(library.Find(a));
        Assert.Null(library.Find(b));
    }
}
