// ====================================================
//
// > Solution: Pardeh
//
// > Project: Pardeh.Skinning.Tests
//
// > FileName: SidecarLyricsWriterTests.cs
//
// ====================================================

using System.Text;
using Pardeh.Core.LyricsKit;
using static Pardeh.Skinning.Tests.LyricsTestData;

namespace Pardeh.Skinning.Tests;

public sealed class SidecarLyricsWriterTests : IDisposable
{
    private readonly string _folder = NewTempFolder("pardeh-sidecar-write-");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Song()
    {
        var path = Path.Combine(_folder, "song.mp3");
        File.WriteAllBytes(path, "audio"u8.ToArray());
        return path;
    }

    [Fact]
    public void Saves_synchronized_lyrics_as_utf8_lrc_and_preserves_timestamps_and_persian()
    {
        var song = Song();
        var lyrics = new Lyrics(
        [
            new LyricLine(TimeSpan.FromMilliseconds(1250), "سلام دنیا"),
            new LyricLine(TimeSpan.FromSeconds(4), "خط دوم")
        ], true);

        var path = SidecarLyricsWriter.Save(song, lyrics);

        Assert.Equal(Path.Combine(_folder, "song.lrc"), path);
        var bytes = File.ReadAllBytes(path);
        Assert.False(bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble));
        var read = SidecarLyricsSource.ParseFile(LyricsDecoder.Decode(bytes), path)!;
        Assert.True(read.Synced);
        Assert.Equal(["سلام دنیا", "خط دوم"], read.Lines.Select(line => line.Text));
        Assert.Equal(TimeSpan.FromMilliseconds(1250), read.Lines[0].Time);
    }

    [Fact]
    public void Saves_plain_lyrics_as_txt()
    {
        var song = Song();
        var lyrics = new Lyrics([new LyricLine(TimeSpan.Zero, "First line"), new LyricLine(TimeSpan.Zero, "Second line")], false);

        var path = SidecarLyricsWriter.Save(song, lyrics);

        Assert.Equal(Path.Combine(_folder, "song.txt"), path);
        Assert.Equal(["First line", "Second line"],
            SidecarLyricsSource.ParseFile(LyricsDecoder.Decode(File.ReadAllBytes(path)), path)!.Lines.Select(line => line.Text));
    }

    [Fact]
    public void Does_not_overwrite_an_existing_sidecar_without_explicit_permission()
    {
        var song = Song();
        var existing = Path.Combine(_folder, "song.lrc");
        File.WriteAllText(existing, "[00:01.00]keep this");

        Assert.Throws<IOException>(() => SidecarLyricsWriter.Save(song,
            new Lyrics([new LyricLine(TimeSpan.FromSeconds(2), "replacement")], true)));
        Assert.Equal("[00:01.00]keep this", File.ReadAllText(existing));
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp"));
    }

    [Fact]
    public void Replaces_an_existing_sidecar_only_when_requested()
    {
        var song = Song();
        var existing = Path.Combine(_folder, "song.lrc");
        File.WriteAllText(existing, "[00:01.00]old");

        var path = SidecarLyricsWriter.Save(song,
            new Lyrics([new LyricLine(TimeSpan.FromSeconds(2), "new")], true), overwrite: true);

        Assert.Equal(existing, path);
        Assert.Contains("new", File.ReadAllText(path));
        Assert.DoesNotContain("old", File.ReadAllText(path));
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp"));
    }

    [Theory]
    [InlineData(true, ".txt")]
    [InlineData(false, ".lrc")]
    public void Does_not_create_a_second_sidecar_in_another_format(bool synced, string existingExtension)
    {
        var song = Song();
        var existing = Path.Combine(_folder, "song" + existingExtension);
        File.WriteAllText(existing, "keep existing lyrics");
        var lyrics = new Lyrics([new LyricLine(TimeSpan.FromSeconds(1), "replacement")], synced);

        Assert.Throws<IOException>(() => SidecarLyricsWriter.Save(song, lyrics));
        Assert.Equal("keep existing lyrics", File.ReadAllText(existing));
        var sidecars = Directory.GetFiles(_folder, "song.*")
            .Where(path => Path.GetExtension(path) is ".lrc" or ".txt")
            .ToArray();
        Assert.Single(sidecars);
        Assert.Equal(existing, sidecars[0]);
    }


    [Fact]
    public void Delegates_content_uri_saves_to_the_platform_writer()
    {
        var old = Pardeh.Core.Library.MediaSources.ContentSidecarWriter;
        try
        {
            var called = false;
            Pardeh.Core.Library.MediaSources.ContentSidecarWriter = (source, lyrics, overwrite) =>
            {
                called = true;
                Assert.Equal("content://tree/song", source);
                Assert.True(overwrite);
                Assert.True(lyrics.Synced);
                return "content://tree/song.lrc";
            };
            var result = SidecarLyricsWriter.Save("content://tree/song",
                new Lyrics([new LyricLine(TimeSpan.FromSeconds(1), "line")], true), overwrite: true);
            Assert.True(called);
            Assert.Equal("content://tree/song.lrc", result);
        }
        finally
        {
            Pardeh.Core.Library.MediaSources.ContentSidecarWriter = old;
        }
    }

    [Fact]
    public void Rejects_content_uris_when_no_platform_writer_is_available()
    {
        var old = Pardeh.Core.Library.MediaSources.ContentSidecarWriter;
        try
        {
            Pardeh.Core.Library.MediaSources.ContentSidecarWriter = null;
            Assert.Throws<IOException>(() => SidecarLyricsWriter.Save("content://tree/song",
                new Lyrics([new LyricLine(TimeSpan.Zero, "words")], false)));
        }
        finally
        {
            Pardeh.Core.Library.MediaSources.ContentSidecarWriter = old;
        }
    }

    [Fact]
    public void Rejects_content_uris_and_empty_lyrics()
    {
        var lyrics = new Lyrics([new LyricLine(TimeSpan.Zero, "words")], false);
        Assert.Throws<ArgumentException>(() => SidecarLyricsWriter.Save("content://media/song.mp3", lyrics));
        Assert.Throws<InvalidDataException>(() => SidecarLyricsWriter.Save(Song(), new Lyrics([], false)));
    }
}
