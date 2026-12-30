// ====================================================
//
// > Solution: Pardeh
//
// > Project: Pardeh.Nava
//
// > FileName: TagLyricsWriter.cs
//
// ====================================================

using System.Text;
using Pardeh.Core.Changes;
using Pardeh.Core.LyricsKit;
using TagLib;
using TagLib.Id3v2;
using TagLib.Ogg;
using File = TagLib.File;
using Tag = TagLib.Id3v2.Tag;

namespace Pardeh.Nava;

/// <summary>
/// Writes only the selected embedded lyrics field. Frame/value indexes are the stable indexes exposed by
/// <see cref="TagLyricsSource.ReadFields(File)"/>; an empty value removes just that field.
/// </summary>
internal static class TagLyricsWriter
{
    public static TagLyricsField NewField(File file, string name, string value)
    {
        ValidateSize(value);
        if (TagLyricsSource.ParseText(value) is not { HasText: true } lyrics)
            throw new TagEditException("There is no usable lyrics text to embed.");

        var extension = Path.GetExtension(name).ToLowerInvariant();
        if (extension is ".mp3" or ".mp2" or ".mp1" or ".wav" or ".aif" or ".aiff")
        {
            var id3 = file.GetTag(TagTypes.Id3v2, false) as Tag;
            if (lyrics.Synced)
            {
                var index = id3?.GetFrames<SynchronisedLyricsFrame>().Count() ?? 0;
                return new TagLyricsField($"id3v2:SYLT:{index}", value, true);
            }

            var plainIndex = id3?.GetFrames<UnsynchronisedLyricsFrame>().Count() ?? 0;
            return new TagLyricsField($"id3v2:USLT:eng::{plainIndex}", value, false);
        }

        if (extension is ".flac" or ".ogg" or ".oga" or ".opus" or ".spx")
        {
            var key = lyrics.Synced ? "SYNCEDLYRICS" : "LYRICS";
            var index = (file.GetTag(TagTypes.Xiph, false) as XiphComment)?.GetField(key).Length ?? 0;
            return new TagLyricsField($"xiph:{key}:{index}", value, lyrics.Synced);
        }

        if (!string.IsNullOrWhiteSpace(file.Tag.Lyrics))
            throw new TagEditException("This file already has embedded lyrics; review the existing field before replacing it.");

        return new TagLyricsField("tag:lyrics", value, lyrics.Synced);
    }

    public static void Write(File file, IReadOnlyList<TagLyricsField> changes)
    {
        // Removing a value shifts later indexes in the same frame/key collection. Apply higher indexes first so
        // a batch can safely edit and remove several duplicate fields at once.
        foreach (var change in changes.OrderBy(CollectionKey, StringComparer.Ordinal)
                     .ThenByDescending(FieldIndex))
        {
            ValidateSize(change.Value);
            if (change.Id.StartsWith("id3v2:SYLT:", StringComparison.Ordinal))
            {
                var index = Index(change.Id, "id3v2:SYLT:");
                var id3 = file.GetTag(TagTypes.Id3v2, change.Value.Length > 0) as Tag;
                var frames = id3?.GetFrames<SynchronisedLyricsFrame>().ToArray() ?? [];
                if (index > frames.Length || (index == frames.Length && change.Value.Length == 0))
                    throw new TagEditException("The selected synchronized lyrics frame is no longer present.");
                var lyrics = TagLyricsSource.ParseText(change.Value);
                if (change.Value.Length > 0 && lyrics is not { Synced: true, HasText: true })
                    throw new TagEditException("A SYLT frame must contain synchronized LRC timestamps.");
                if (index == frames.Length)
                {
                    id3!.AddFrame(new SynchronisedLyricsFrame("lyrics", "eng", SynchedTextType.Lyrics)
                    {
                        Format = TimestampFormat.AbsoluteMilliseconds,
                        Text = ToSynchedText(lyrics!)
                    });
                }
                else if (change.Value.Length == 0)
                    id3!.RemoveFrame(frames[index]);
                else
                {
                    frames[index].Format = TimestampFormat.AbsoluteMilliseconds;
                    frames[index].Text = ToSynchedText(lyrics!);
                }

                continue;
            }

            if (change.Id.StartsWith("id3v2:USLT:", StringComparison.Ordinal))
            {
                var (language, description, index) = Uslt(change.Id);
                var id3 = file.GetTag(TagTypes.Id3v2, change.Value.Length > 0) as Tag;
                var frames = id3?.GetFrames<UnsynchronisedLyricsFrame>().ToArray() ?? [];
                if (index > frames.Length || (index == frames.Length && change.Value.Length == 0))
                    throw new TagEditException("The selected unsynchronized lyrics frame is no longer present.");
                if (index == frames.Length)
                    id3!.AddFrame(new UnsynchronisedLyricsFrame(description, language, StringType.UTF8)
                    {
                        Text = change.Value
                    });
                else
                {
                    var frame = frames[index];
                    if (!string.Equals(frame.Language, language, StringComparison.Ordinal) ||
                        !string.Equals(frame.Description ?? string.Empty, description, StringComparison.Ordinal))
                        throw new TagEditException("The selected lyrics frame changed. Read the file again before editing.");
                    if (change.Value.Length == 0)
                        id3!.RemoveFrame(frame);
                    else
                        frame.Text = change.Value;
                }

                continue;
            }

            if (change.Id.StartsWith("id3v2:TXXX:", StringComparison.Ordinal))
            {
                var (description, index) = Txxx(change.Id);
                var id3 = file.GetTag(TagTypes.Id3v2, change.Value.Length > 0) as Tag;
                var frames = id3?.GetFrames<UserTextInformationFrame>().ToArray() ?? [];
                if (index >= frames.Length)
                    throw new TagEditException("The selected custom lyrics field is no longer present.");
                var frame = frames[index];
                if (!string.Equals(frame.Description ?? string.Empty, description, StringComparison.Ordinal))
                    throw new TagEditException("The selected custom lyrics field changed. Read the file again before editing.");
                if (change.Value.Length == 0)
                    id3!.RemoveFrame(frame);
                else
                    frame.Text = change.Value.Split('\n');

                continue;
            }

            if (change.Id.StartsWith("xiph:", StringComparison.Ordinal))
            {
                var (key, index) = Xiph(change.Id);
                if (file.GetTag(TagTypes.Xiph, change.Value.Length > 0) is not XiphComment xiph)
                    throw new TagEditException("This file no longer supports Vorbis lyrics fields.");
                var values = xiph.GetField(key);
                if (index > values.Length || (index == values.Length && change.Value.Length == 0))
                    throw new TagEditException("The selected Vorbis lyrics value is no longer present.");
                if (index == values.Length)
                    xiph.SetField(key, [.. values, change.Value]);
                else if (change.Value.Length == 0)
                {
                    var remaining = values.Where((_, i) => i != index).ToArray();
                    if (remaining.Length == 0)
                        xiph.RemoveField(key);
                    else
                        xiph.SetField(key, remaining);
                }
                else
                {
                    values[index] = change.Value;
                    xiph.SetField(key, values);
                }

                continue;
            }

            if (change.Id == "tag:lyrics")
            {
                file.Tag.Lyrics = change.Value.Length == 0 ? null : change.Value;
                continue;
            }

            throw new TagEditException("Pardeh does not support editing this embedded lyrics field.");
        }
    }

    private static void ValidateSize(string value)
    {
        if (Encoding.UTF8.GetByteCount(value) > LyricsLimits.MaxBytes)
            throw new TagEditException("Lyrics are too large to embed in this audio file.");
    }

    private static SynchedText[] ToSynchedText(Pardeh.Core.LyricsKit.Lyrics lyrics)
    {
        return [.. lyrics.Lines.Select(line =>
            new SynchedText((uint)Math.Clamp((long)line.Time.TotalMilliseconds, 0, uint.MaxValue), line.Text))];
    }

    private static string CollectionKey(TagLyricsField field)
    {
        if (field.Id.StartsWith("id3v2:SYLT:", StringComparison.Ordinal))
            return "id3v2:SYLT";
        if (field.Id.StartsWith("id3v2:USLT:", StringComparison.Ordinal))
            return "id3v2:USLT";
        if (field.Id.StartsWith("id3v2:TXXX:", StringComparison.Ordinal))
            return "id3v2:TXXX";
        if (field.Id.StartsWith("xiph:", StringComparison.Ordinal))
        {
            var last = field.Id.LastIndexOf(':');
            return last > 5 ? field.Id[..last] : field.Id;
        }

        return field.Id;
    }

    private static int FieldIndex(TagLyricsField field)
    {
        var last = field.Id.LastIndexOf(':');
        return last >= 0 && int.TryParse(field.Id[(last + 1)..], out var index) ? index : -1;
    }

    private static int Index(string id, string prefix)
    {
        return int.TryParse(id[prefix.Length..], out var index) && index >= 0
            ? index
            : throw new TagEditException("The selected lyrics field has an invalid identifier.");
    }

    private static (string Language, string Description, int Index) Uslt(string id)
    {
        var rest = id["id3v2:USLT:".Length..];
        var first = rest.IndexOf(':');
        var last = rest.LastIndexOf(':');
        if (first < 0 || last <= first || !int.TryParse(rest[(last + 1)..], out var index) || index < 0)
            throw new TagEditException("The selected USLT field has an invalid identifier.");
        return (rest[..first], rest[(first + 1)..last], index);
    }

    private static (string Description, int Index) Txxx(string id)
    {
        var rest = id["id3v2:TXXX:".Length..];
        var last = rest.LastIndexOf(':');
        if (last < 0 || !int.TryParse(rest[(last + 1)..], out var index) || index < 0)
            throw new TagEditException("The selected TXXX field has an invalid identifier.");
        return (rest[..last], index);
    }

    private static (string Key, int Index) Xiph(string id)
    {
        var rest = id["xiph:".Length..];
        var last = rest.LastIndexOf(':');
        if (last < 0 || !int.TryParse(rest[(last + 1)..], out var index) || index < 0)
            throw new TagEditException("The selected Vorbis field has an invalid identifier.");
        return (rest[..last], index);
    }
}
