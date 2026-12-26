// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: DataFilesTests.cs
// 
// ====================================================

using System.Text;
using Pardeh.Core.Library;
using Pardeh.Core.Storage;

namespace Pardeh.Skinning.Tests;

/// <summary>The app's own files are replaced whole, and the big ones are written without the caller waiting.</summary>
public sealed class DataFilesTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("pardeh-data-").FullName;

    private string File_(string name) => Path.Combine(_folder, name);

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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Writing_replaces_the_file_makes_the_folder_and_leaves_no_temporary_one(bool toDisk)
    {
        var path = File_(Path.Combine("deeper", "a.json"));

        DataFiles.Write(path, "first", toDisk);
        DataFiles.Write(path, "second, longer", toDisk);

        Assert.Equal("second, longer", File.ReadAllText(path));
        Assert.Equal([path], Directory.GetFiles(Path.GetDirectoryName(path)!));
        Assert.NotEqual(0xEF, File.ReadAllBytes(path)[0]); // no byte order mark, as before
    }

    /// <summary>A write that cannot finish (here the file is held by another program) leaves the old contents.</summary>
    [Fact]
    public void A_write_that_fails_leaves_the_old_file()
    {
        var path = File_("a.json");
        DataFiles.Write(path, "old");

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (OperatingSystem.IsWindows())
                Assert.ThrowsAny<Exception>(() => DataFiles.Write(path, "new"));
        }

        Assert.Equal(OperatingSystem.IsWindows() ? "old" : File.ReadAllText(path), File.ReadAllText(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void Saves_made_together_are_written_once_with_the_latest_contents()
    {
        var path = File_("b.json");
        var file = new BackgroundFile(path, TimeSpan.FromMinutes(1));
        var made = 0;

        foreach (var text in new[] { "one", "two", "three" })
            file.Save(() =>
            {
                made++;
                return Encoding.UTF8.GetBytes(text);
            });
        Assert.False(File.Exists(path));
        file.Flush();
        file.Flush();

        Assert.Equal("three", File.ReadAllText(path));
        Assert.Equal(1, made);
    }

    [Fact]
    public async Task A_waiting_save_is_written_by_itself()
    {
        var path = File_("c.json");
        var file = new BackgroundFile(path, TimeSpan.FromMilliseconds(20));

        file.Save(() => "soon"u8.ToArray());

        for (var i = 0; i < 200 && !File.Exists(path); i++)
            await Task.Delay(10, TestContext.Current.CancellationToken);
        Assert.Equal("soon", File.ReadAllText(path));
    }

    [Fact]
    public async Task A_rating_is_on_disk_at_once_and_a_play_count_after_flushing()
    {
        var song = File_("song.mp3");
        File.WriteAllText(song, "x");
        var cache = File_("library.json");
        var library = new MediaLibrary(new FakeInfoReader(), cache);
        library.Folders.Clear();
        library.AddFiles([song]);
        await library.ScanAsync();

        LibraryItem Saved()
        {
            var again = new MediaLibrary(new FakeInfoReader(), cache);
            again.LoadCache();
            return Assert.Single(again.Items);
        }

        library.SetRating(song, 4);
        Assert.Equal(4, Saved().Rating);

        library.RecordPlay(song);
        library.Flush();
        Assert.Equal((4, 1), (Saved().Rating, Saved().PlayCount));
    }
}
