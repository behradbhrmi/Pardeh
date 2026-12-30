// ====================================================
//
// > Solution: Pardeh
//
// > Project: Pardeh.Skinning.Tests
//
// > FileName: EmbeddedLyricsEditorTests.cs
//
// ====================================================

using Pardeh.Core.Changes;
using Pardeh.Core.LyricsKit;
using Pardeh.Nava;
using TagLib.Id3v2;
using TagLib.Ogg;
using static Pardeh.Skinning.Tests.LyricsTestData;

namespace Pardeh.Skinning.Tests;

[Collection("MediaSources statics")]
public sealed class EmbeddedLyricsEditorTests : IDisposable
{
    private readonly string _folder = NewTempFolder("pardeh-embedded-lyrics-edit-");

    public EmbeddedLyricsEditorTests() =>
        Assert.SkipWhen(FfmpegTool.Tool is null, "ffmpeg is not in tools/ffmpeg (scripts/get-ffmpeg.ps1)");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Make(string name, string codec, params (string Key, string Value)[] tags)
    {
        var path = Path.Combine(_folder, name);
        FfmpegTool.MakeAudio(path, codec, tags.ToDictionary(t => t.Key, t => t.Value));
        return path;
    }

    [Fact]
    public void Edits_one_USLT_frame_and_keeps_other_lyrics_and_custom_frames()
    {
        var path = Make("song.mp3", "libmp3lame", ("title", "Song"));
        using (var file = TagLib.File.Create(path))
        {
            var id3 = (TagLib.Id3v2.Tag)file.GetTag(TagLib.TagTypes.Id3v2, true);
            id3.AddFrame(new UnsynchronisedLyricsFrame("main", "eng", TagLib.StringType.UTF8) { Text = "original main" });
            id3.AddFrame(new UnsynchronisedLyricsFrame("alternate", "eng", TagLib.StringType.UTF8) { Text = "keep alternate" });
            UserTextInformationFrame.Get(id3, "Lyrics source", true).Text = ["old credit"];
            UserTextInformationFrame.Get(id3, "custom_note", true).Text = ["keep custom note"];
            file.Save();
        }

        var editor = new TagEditor();
        var before = editor.Read(path, "song.mp3");
        var target = Assert.Single(before.EmbeddedLyrics!.Where(f => f.Id.StartsWith("id3v2:USLT:eng:main:", StringComparison.Ordinal)));
        var edit = editor.Edit(path, "song.mp3", new TagFields
        {
            EmbeddedLyrics = [target with { Value = "replacement main" }]
        });

        Assert.True(edit.Written);
        var now = editor.Read(path, "song.mp3");
        Assert.Contains(now.EmbeddedLyrics!, f => f.Id == target.Id && f.Value == "replacement main");
        Assert.Contains(now.EmbeddedLyrics!, f => f.Id.Contains(":alternate:", StringComparison.Ordinal) && f.Value == "keep alternate");
        Assert.Contains(now.EmbeddedLyrics!, f => f.Id.StartsWith("id3v2:TXXX:Lyrics source:", StringComparison.Ordinal) && f.Value == "old credit");

        using (var file = TagLib.File.Create(path))
        {
            var id3 = (TagLib.Id3v2.Tag)file.GetTag(TagLib.TagTypes.Id3v2);
            Assert.Contains(id3.GetFrames<UserTextInformationFrame>(),
                f => f.Description == "custom_note" && f.Text.Contains("keep custom note"));
        }

        editor.Edit(path, "song.mp3", edit.Before);
        var restored = editor.Read(path, "song.mp3");
        Assert.Contains(restored.EmbeddedLyrics!, f => f.Id == target.Id && f.Value == "original main");
    }

    [Fact]
    public void Edits_a_SYLT_frame_without_losing_synchronization()
    {
        var path = Make("sync.mp3", "libmp3lame", ("title", "Song"));
        using (var file = TagLib.File.Create(path))
        {
            var id3 = (TagLib.Id3v2.Tag)file.GetTag(TagLib.TagTypes.Id3v2, true);
            id3.AddFrame(new SynchronisedLyricsFrame("lyrics", "eng", SynchedTextType.Lyrics)
            {
                Format = TimestampFormat.AbsoluteMilliseconds,
                Text = [new SynchedText(1000, "old line"), new SynchedText(2500, "second line")]
            });
            file.Save();
        }

        var editor = new TagEditor();
        var before = editor.Read(path, "sync.mp3");
        var target = Assert.Single(before.EmbeddedLyrics!.Where(f => f.Id.StartsWith("id3v2:SYLT:", StringComparison.Ordinal)));
        const string replacement = "[00:02.00]new first line\n[00:04.50]new second line";
        editor.Edit(path, "sync.mp3", new TagFields
        {
            EmbeddedLyrics = [target with { Value = replacement }]
        });

        var now = Assert.Single(editor.Read(path, "sync.mp3").EmbeddedLyrics!);
        Assert.True(now.Synchronized);
        var parsed = LrcParser.Parse(now.Value, LyricsSources.Embedded);
        Assert.Equal(2, parsed.Lines.Count);
        Assert.Equal(TimeSpan.FromSeconds(2), parsed.Lines[0].Time);
        Assert.Equal("new first line", parsed.Lines[0].Text);
        Assert.Equal(TimeSpan.FromMilliseconds(4500), parsed.Lines[1].Time);
        Assert.Equal("new second line", parsed.Lines[1].Text);
    }


    [Fact]
    public void Edits_a_custom_lyrics_credit_frame_without_touching_other_TXXX_frames()
    {
        var path = Make("custom.mp3", "libmp3lame", ("title", "Song"));
        using (var file = TagLib.File.Create(path))
        {
            var id3 = (TagLib.Id3v2.Tag)file.GetTag(TagLib.TagTypes.Id3v2, true);
            UserTextInformationFrame.Get(id3, "SYNCEDLYRICS", true).Text = ["[00:01.00]keep synced lyrics"];
            UserTextInformationFrame.Get(id3, "Lyrics source", true).Text = ["old credit"];
            UserTextInformationFrame.Get(id3, "custom_note", true).Text = ["keep note"];
            file.Save();
        }

        var editor = new TagEditor();
        var before = editor.Read(path, "custom.mp3");
        var target = Assert.Single(before.EmbeddedLyrics!.Where(f =>
            f.Id.StartsWith("id3v2:TXXX:Lyrics source:", StringComparison.Ordinal)));
        editor.Edit(path, "custom.mp3", new TagFields
        {
            EmbeddedLyrics = [target with { Value = "new credit" }]
        });

        var now = editor.Read(path, "custom.mp3");
        Assert.Contains(now.EmbeddedLyrics!, f => f.Id == target.Id && f.Value == "new credit");
        Assert.Contains(now.EmbeddedLyrics!, f => f.Id.StartsWith("id3v2:TXXX:SYNCEDLYRICS:", StringComparison.Ordinal) &&
                                                 f.Value.Contains("[00:01.00]", StringComparison.Ordinal));
        using var after = TagLib.File.Create(path);
        var saved = (TagLib.Id3v2.Tag)after.GetTag(TagLib.TagTypes.Id3v2);
        Assert.Contains(saved.GetFrames<UserTextInformationFrame>(),
            f => f.Description == "custom_note" && f.Text.Contains("keep note"));
    }

    [Fact]
    public void Edits_one_Vorbis_lyrics_value_and_preserves_its_sibling_value()
    {
        var path = Make("song.flac", "flac", ("title", "Song"));
        using (var file = TagLib.File.Create(path))
        {
            var xiph = (XiphComment)file.GetTag(TagLib.TagTypes.Xiph, true);
            xiph.SetField("LYRICS", ["first value", "second value"]);
            file.Save();
        }

        var editor = new TagEditor();
        var before = editor.Read(path, "song.flac");
        var target = Assert.Single(before.EmbeddedLyrics!.Where(f => f.Id == "xiph:LYRICS:1"));
        editor.Edit(path, "song.flac", new TagFields
        {
            EmbeddedLyrics = [target with { Value = "edited second value" }]
        });

        var now = editor.Read(path, "song.flac").EmbeddedLyrics!;
        Assert.Contains(now, f => f.Id == "xiph:LYRICS:0" && f.Value == "first value");
        Assert.Contains(now, f => f.Id == "xiph:LYRICS:1" && f.Value == "edited second value");
    }


    [Fact]
    public void Applies_multiple_duplicate_Vorbis_edits_from_highest_index_down()
    {
        var path = Make("batch.flac", "flac", ("title", "Song"));
        using (var file = TagLib.File.Create(path))
        {
            var xiph = (XiphComment)file.GetTag(TagLib.TagTypes.Xiph, true);
            xiph.SetField("LYRICS", ["remove first", "edit second", "keep third"]);
            file.Save();
        }

        var editor = new TagEditor();
        var before = editor.Read(path, "batch.flac");
        var first = Assert.Single(before.EmbeddedLyrics!.Where(f => f.Id == "xiph:LYRICS:0"));
        var second = Assert.Single(before.EmbeddedLyrics.Where(f => f.Id == "xiph:LYRICS:1"));
        editor.Edit(path, "batch.flac", new TagFields
        {
            EmbeddedLyrics = [first with { Value = string.Empty }, second with { Value = "edited second" }]
        });

        var now = editor.Read(path, "batch.flac").EmbeddedLyrics!;
        Assert.Contains(now, f => f.Id == "xiph:LYRICS:0" && f.Value == "edited second");
        Assert.Contains(now, f => f.Id == "xiph:LYRICS:1" && f.Value == "keep third");
    }

    [Fact]
    public void Removing_a_lyrics_field_removes_only_that_field()
    {
        var path = Make("song.mp3", "libmp3lame", ("title", "Song"));
        using (var file = TagLib.File.Create(path))
        {
            var id3 = (TagLib.Id3v2.Tag)file.GetTag(TagLib.TagTypes.Id3v2, true);
            id3.AddFrame(new UnsynchronisedLyricsFrame("main", "eng", TagLib.StringType.UTF8) { Text = "remove me" });
            id3.AddFrame(new UnsynchronisedLyricsFrame("alternate", "eng", TagLib.StringType.UTF8) { Text = "keep me" });
            file.Save();
        }

        var editor = new TagEditor();
        var before = editor.Read(path, "song.mp3");
        var target = Assert.Single(before.EmbeddedLyrics!.Where(f => f.Id.StartsWith("id3v2:USLT:eng:main:", StringComparison.Ordinal)));
        editor.Edit(path, "song.mp3", new TagFields
        {
            EmbeddedLyrics = [target with { Value = string.Empty }]
        });

        var now = editor.Read(path, "song.mp3").EmbeddedLyrics!;
        Assert.DoesNotContain(now, f => f.Id == target.Id);
        Assert.Contains(now, f => f.Value == "keep me");
    }


    [Fact]
    public void Adds_a_plain_USLT_field_to_MP3_and_undo_removes_it()
    {
        var path = Make("new-plain.mp3", "libmp3lame", ("title", "Song"));
        var editor = new TagEditor();
        var field = editor.NewEmbeddedLyricsField(path, "new-plain.mp3", "new plain lyrics");

        Assert.Equal("id3v2:USLT:eng::0", field.Id);
        var edit = editor.Edit(path, "new-plain.mp3", new TagFields { EmbeddedLyrics = [field] });
        Assert.Contains(editor.Read(path, "new-plain.mp3").EmbeddedLyrics!,
            f => f.Id == field.Id && f.Value == "new plain lyrics");

        editor.Edit(path, "new-plain.mp3", edit.Before);
        Assert.DoesNotContain(editor.Read(path, "new-plain.mp3").EmbeddedLyrics!, f => f.Id == field.Id);
    }

    [Fact]
    public void Adds_a_synchronized_SYLT_field_to_MP3_and_keeps_timestamps()
    {
        var path = Make("new-sync.mp3", "libmp3lame", ("title", "Song"));
        var editor = new TagEditor();
        const string lrc = "[00:01.25]first line\n[00:03.75]second line";
        var field = editor.NewEmbeddedLyricsField(path, "new-sync.mp3", lrc);

        Assert.Equal("id3v2:SYLT:0", field.Id);
        editor.Edit(path, "new-sync.mp3", new TagFields { EmbeddedLyrics = [field] });
        var saved = Assert.Single(editor.Read(path, "new-sync.mp3").EmbeddedLyrics!);
        Assert.True(saved.Synchronized);
        var parsed = LrcParser.Parse(saved.Value, LyricsSources.Embedded);
        Assert.Equal(TimeSpan.FromMilliseconds(1250), parsed.Lines[0].Time);
        Assert.Equal(TimeSpan.FromMilliseconds(3750), parsed.Lines[1].Time);
    }

    [Fact]
    public void Adds_a_LYRICS_field_to_FLAC_without_replacing_other_metadata()
    {
        var path = Make("new.flac", "flac", ("title", "Song"));
        var editor = new TagEditor();
        var field = editor.NewEmbeddedLyricsField(path, "new.flac", "plain FLAC lyrics");

        Assert.Equal("xiph:LYRICS:0", field.Id);
        editor.Edit(path, "new.flac", new TagFields { EmbeddedLyrics = [field] });
        Assert.Contains(editor.Read(path, "new.flac").EmbeddedLyrics!,
            f => f.Id == field.Id && f.Value == "plain FLAC lyrics");
        using var saved = TagLib.File.Create(path);
        Assert.Equal("Song", saved.Tag.Title);
    }


    [Fact]
    public void New_MP3_lyrics_field_preserves_an_existing_source_credit_frame()
    {
        var path = Make("source-credit.mp3", "libmp3lame", ("title", "Song"));
        using (var file = TagLib.File.Create(path))
        {
            var id3 = (TagLib.Id3v2.Tag)file.GetTag(TagLib.TagTypes.Id3v2, true);
            UserTextInformationFrame.Get(id3, "Lyrics source", true).Text = ["source credit"];
            file.Save();
        }

        var editor = new TagEditor();
        var field = editor.NewEmbeddedLyricsField(path, "source-credit.mp3", "new lyrics");
        Assert.Equal("id3v2:USLT:eng::0", field.Id);
        editor.Edit(path, "source-credit.mp3", new TagFields { EmbeddedLyrics = [field] });

        var fields = editor.Read(path, "source-credit.mp3").EmbeddedLyrics!;
        Assert.Contains(fields, f => f.Id.StartsWith("id3v2:TXXX:Lyrics source:", StringComparison.Ordinal) &&
                                     f.Value == "source credit");
        Assert.Contains(fields, f => f.Id == field.Id && f.Value == "new lyrics");
    }

    [Fact]
    public void New_format_level_field_refuses_to_replace_existing_MP4_lyrics()
    {
        var path = Make("existing.m4a", "aac", ("title", "Song"));
        using (var file = TagLib.File.Create(path))
        {
            file.Tag.Lyrics = "existing lyrics";
            file.Save();
        }
        var editor = new TagEditor();

        Assert.Throws<TagEditException>(() =>
            editor.NewEmbeddedLyricsField(path, "existing.m4a", "replacement lyrics"));
    }

    [Fact]
    public void Adds_format_level_lyrics_to_MP4()
    {
        var path = Make("new.m4a", "aac", ("title", "Song"));
        var editor = new TagEditor();
        var field = editor.NewEmbeddedLyricsField(path, "new.m4a", "plain MP4 lyrics");

        Assert.Equal("tag:lyrics", field.Id);
        editor.Edit(path, "new.m4a", new TagFields { EmbeddedLyrics = [field] });
        Assert.Contains(editor.Read(path, "new.m4a").EmbeddedLyrics!,
            f => f.Id == "tag:lyrics" && f.Value == "plain MP4 lyrics");
    }

    [Fact]
    public void Edits_format_level_MP4_lyrics()
    {
        var path = Make("song.m4a", "aac", ("title", "Song"), ("lyrics", "old words"));
        var editor = new TagEditor();
        var before = editor.Read(path, "song.m4a");
        var target = Assert.Single(before.EmbeddedLyrics!);
        Assert.Equal("tag:lyrics", target.Id);

        editor.Edit(path, "song.m4a", new TagFields
        {
            EmbeddedLyrics = [target with { Value = "new words" }]
        });

        Assert.Contains(editor.Read(path, "song.m4a").EmbeddedLyrics!, f => f.Id == "tag:lyrics" && f.Value == "new words");
    }
}
