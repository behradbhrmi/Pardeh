// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning
// 
// > FileName: SongProperties.cs
// 
// ====================================================

using System.Globalization;
using System.Text;
using Pardeh.Core.Library;
using Pardeh.Core.Playback;

namespace Pardeh.Skinning.Runtime.Menus;

/// <summary>What Properties says about a file: one "Name: value" line each, leaving out what is not known.</summary>
public static class SongProperties
{

    /// <param name="stored">The library's entry, or null for a file the library does not hold.</param>
    /// <param name="size">The file's length in bytes; null when it cannot be read.</param>
    public static string Describe(MediaItem item, LibraryItem? stored, long? size)
    {
        var text = new StringBuilder();

        void Line(string name, string value)
        {
            if (value.Length > 0)
                text.Append(name).Append(": ").AppendLine(value);
        }

        var culture = CultureInfo.CurrentCulture;
        var seconds = stored is { DurationSeconds: > 0 } ? stored.DurationSeconds : item.Duration.TotalSeconds;
        Line("Title", item.GetAttribute("title"));
        Line("Artist", item.GetAttribute("author"));
        Line("Album", item.GetAttribute("album"));
        Line("Genre", item.GetAttribute("genre"));
        Line("Year", item.GetAttribute("year"));
        Line("Track",
            stored is { TrackNumber: > 0 } ? stored.TrackNumber.ToString(culture) : item.GetAttribute("tracknumber"));
        Line("Length", seconds > 0 ? MediaPlayer.FormatTime(seconds) : string.Empty);
        Line("Format", Path.GetExtension(item.Source).TrimStart('.').ToUpperInvariant());

        if (size is { } bytes and > 0)
        {
            Line("Size",
                bytes < 1024 * 1024
                    ? $"{Math.Max(1, bytes / 1024)} KB"
                    : (bytes / 1048576.0).ToString("0.0", culture) + " MB");
            // Over the whole file, so tags and a cover picture are counted too.
            if (seconds >= 1)
                Line("Average bit rate", $"{Math.Round(bytes * 8 / seconds / 1000)} kbit/s");
        }

        if (stored is not null)
        {
            Line("Rating", stored.Rating > 0 ? $"{stored.Rating} of 5" : "Unrated");
            Line("Played", stored.PlayCount == 1 ? "once" : $"{stored.PlayCount} times");
            Line("Last played",
                stored.LastPlayed > DateTime.MinValue
                    ? stored.LastPlayed.ToLocalTime().ToString("g", culture)
                    : string.Empty);
        }

        Line("Location", item.Source);

        return text.ToString().TrimEnd();
    }

}