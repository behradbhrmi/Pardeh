// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Core
// 
// > FileName: PlaybackText.cs
// 
// ====================================================

using System.Globalization;
using System.Text.RegularExpressions;

namespace Pardeh.Core.Playback;

/// <summary>What the full-screen controls write about the playing item: its title, picture size, chapter and ending time.</summary>
public static partial class PlaybackText
{

    /// <summary>
    ///     "Some.Film.2004.1080p.BluRay.x265" as "Some Film (2004)", and an episode as "Show · S01E02". A name without a year,
    ///     an episode number or a release tag is returned as it is: it is probably a title someone typed.
    /// </summary>
    public static string CleanVideoTitle(string name)
    {
        // Dots and underscores stand for spaces in release names, which have none (or few) of their own.
        var spaced = name.Replace('_', ' ');
        if (spaced.Count(c => c == '.') > spaced.Count(c => c == ' '))
            spaced = spaced.Replace('.', ' ');

        var tag = ReleaseTag().Match(spaced);
        var end = tag.Success ? tag.Index : spaced.Length;

        if (Episode().Match(spaced) is { Success: true } episode && episode.Index < end)
        {
            var show = Tidy(spaced[..episode.Index]);
            var number = string.Create(CultureInfo.InvariantCulture,
                $"S{int.Parse(episode.Groups[1].Value, CultureInfo.InvariantCulture):00}E{int.Parse(episode.Groups[2].Value, CultureInfo.InvariantCulture):00}");

            return show.Length > 0 ? $"{show} · {number}" : name;
        }

        // The year is the last one before the release tags: "2001 A Space Odyssey 1968", "1917 2019".
        var year = Year().Matches(spaced).LastOrDefault(m => m.Index > 0 && m.Index < end);

        if (year is not null)
        {
            var title = Tidy(spaced[..year.Index]);

            if (title.Length > 0)
                return $"{title} ({year.Value})";
        }

        if (!tag.Success)
            return name;
        var before = Tidy(spaced[..end]);

        return before.Length > 0 ? before : name;
    }

    private static string Tidy(string text)
    {
        return Spaces().Replace(text, " ").Trim(' ', '-', '.', '(', '[', '{');
    }

    [GeneratedRegex(
        @"(?<![\p{L}\p{N}])(?:480p|576p|720p|1080[pi]|2160p|4320p|4k|uhd|blu-?ray|bdrip|brrip|web-?dl|webrip|hdrip|hdtv|dvdrip|dvdscr|remux|x26[45]|h\.? ?26[45]|hevc|xvid|10bit|8bit|hdr10?)(?![\p{L}\p{N}])",
        RegexOptions.IgnoreCase)]
    private static partial Regex ReleaseTag();

    [GeneratedRegex(@"(?<![\p{L}\p{N}])s(\d{1,2}) ?e(\d{1,3})(?![\p{N}])", RegexOptions.IgnoreCase)]
    private static partial Regex Episode();

    [GeneratedRegex(@"(?<![\p{N}])(?:19|20)\d\d(?![\p{L}\p{N}])")]
    private static partial Regex Year();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>
    ///     "4K", "1080p", "720p": by width as much as height, because a cinema-shaped film is lower than its class. Null
    ///     without video.
    /// </summary>
    public static string? ResolutionLabel(int width, int height)
    {
        if (width <= 0 || height <= 0)
            return null;
        if (width >= 3800 || height >= 2000)
            return "4K";
        if (width >= 2500 || height >= 1400)
            return "1440p";
        if (width >= 1900 || height >= 1060)
            return "1080p";
        if (width >= 1260 || height >= 700)
            return "720p";

        return string.Create(CultureInfo.InvariantCulture, $"{height}p");
    }

    /// <summary>The chapter a place is in, or -1 when there are none or it lies before the first.</summary>
    public static int ChapterIndex(IReadOnlyList<Chapter> chapters, double seconds)
    {
        for (var i = chapters.Count - 1; i >= 0; i--)
            if (chapters[i].Start.TotalSeconds <= seconds + 0.05)
                return i;

        return -1;
    }

    /// <summary>The chapter's own title, or "Chapter 3".</summary>
    public static string ChapterName(IReadOnlyList<Chapter> chapters, int index)
    {
        return string.IsNullOrWhiteSpace(chapters[index].Title)
            ? string.Create(CultureInfo.InvariantCulture, $"Chapter {index + 1}")
            : chapters[index].Title;
    }

    /// <summary>The seconds of real time left: what remains of the item, played at <paramref name="rate" />.</summary>
    public static double RealSecondsLeft(double position, double duration, double rate)
    {
        return Math.Max(0, duration - position) / Math.Max(0.01, rate);
    }

    /// <summary>
    ///     "Ends at 23:41", and at another speed "Ends at 23:31 · 40:05 at 1.25×". Null when the length is unknown (a
    ///     live stream).
    /// </summary>
    public static string? EndsAt(DateTime now, double position, double duration, double rate)
    {
        if (duration <= 0)
            return null;
        var left = RealSecondsLeft(position, duration, rate);
        var ends = "Ends at " + now.AddSeconds(left).ToString("HH:mm", CultureInfo.InvariantCulture);

        return Math.Abs(rate - 1) < 1e-6
            ? ends
            : string.Create(CultureInfo.InvariantCulture, $"{ends} · {MediaPlayer.FormatTime(left)} at {rate:0.##}×");
    }

}