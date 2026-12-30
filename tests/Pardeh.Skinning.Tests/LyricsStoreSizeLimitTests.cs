using Pardeh.Core.LyricsKit;

namespace Pardeh.Skinning.Tests;

public sealed class LyricsStoreSizeLimitTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("pardeh-lyrics-size-").FullName;
    private static readonly LyricsTrackKey Track = new("Song", "Artist", "Album", 200);

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    private static string OversizedText() => new('ع', LyricsLimits.MaxBytes / 2 + 1);

    private static Lyrics OversizedLyrics() =>
        new([new LyricLine(TimeSpan.Zero, OversizedText())], synced: false);

    [Fact]
    public void Saving_an_oversized_override_is_rejected_without_indexing_it()
    {
        var store = new LyricsStore(_folder);

        Assert.Throws<IOException>(() => store.SaveOverride(Track, OversizedLyrics()));

        Assert.Equal(LyricsPieces.None, store.PiecesOf(Track));
        Assert.Empty(Directory.GetFiles(_folder, "*.txt"));
    }

    [Fact]
    public void Saving_oversized_fetched_lyrics_is_rejected_without_indexing_them()
    {
        var store = new LyricsStore(_folder);

        Assert.Throws<IOException>(() => store.SaveFetched(Track, OversizedLyrics(), "test", DateTime.UtcNow));

        Assert.Equal(LyricsPieces.None, store.PiecesOf(Track));
        Assert.Empty(Directory.GetFiles(Path.Combine(_folder, "online")));
    }

    [Fact]
    public void Saving_oversized_chords_text_is_rejected_without_indexing_it()
    {
        var store = new LyricsStore(_folder);

        Assert.Throws<IOException>(() => store.SaveChordsText(Track, OversizedText()));

        Assert.Equal(LyricsPieces.None, store.PiecesOf(Track));
        Assert.Empty(Directory.GetFiles(_folder, "*.cho"));
    }
}
