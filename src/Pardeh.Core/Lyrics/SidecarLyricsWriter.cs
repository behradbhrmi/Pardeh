// ====================================================
//
// > Solution: Pardeh
//
// > Project: Pardeh.Core
//
// > FileName: SidecarLyricsWriter.cs
//
// ====================================================

using System.Text;
using Pardeh.Core.Library;

namespace Pardeh.Core.LyricsKit;

/// <summary>
/// Saves a lyrics result as a real file beside a local audio file. Unlike
/// <see cref="LyricsStore"/>, this is an export for the user's music folder.
/// Content URIs need a writable platform-specific implementation and are not
/// accepted here.
/// </summary>
public static class SidecarLyricsWriter
{
    /// <summary>
    /// Writes UTF-8 lyrics without a BOM to the matching .lrc or .txt sidecar.
    /// Existing files are never replaced unless <paramref name="overwrite"/> is true.
    /// The temporary file is created in the destination directory so the final move
    /// stays on the same volume.
    /// </summary>
    /// <returns>The full path of the saved sidecar.</returns>
    /// <exception cref="ArgumentException">The audio source is not a local file path.</exception>
    /// <exception cref="FileNotFoundException">The audio file does not exist.</exception>
    /// <exception cref="InvalidDataException">The lyrics are empty or exceed the supported size.</exception>
    /// <exception cref="IOException">The destination already exists or the write failed.</exception>
    public static string Save(string audioPath, Lyrics lyrics, bool overwrite = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(audioPath);
        ArgumentNullException.ThrowIfNull(lyrics);

        if (!lyrics.HasText)
            throw new InvalidDataException("There are no lyrics to save.");

        if (MediaSources.IsContent(audioPath))
            return MediaSources.ContentSidecarWriter?.Invoke(audioPath, lyrics, overwrite)
                   ?? throw new IOException("This Android document provider does not support writing a lyrics sidecar.");

        if (audioPath.Contains("://", StringComparison.Ordinal))
            throw new ArgumentException("Sidecar export requires a writable local audio path.", nameof(audioPath));

        var source = Path.GetFullPath(audioPath);
        if (!File.Exists(source))
            throw new FileNotFoundException("The audio file was not found.", source);
        var destination = Path.ChangeExtension(source, lyrics.Synced ? ".lrc" : ".txt");
        var alternate = Path.ChangeExtension(source, lyrics.Synced ? ".txt" : ".lrc");
        if (File.Exists(alternate))
            throw new IOException(
                $"A lyrics sidecar already exists for this song ({Path.GetFileName(alternate)}). Choose or remove it before exporting another format.");

        var bytes = new UTF8Encoding(false).GetBytes(lyrics.ToLrc(false));
        if (bytes.Length == 0 || bytes.Length > LyricsLimits.MaxBytes)
            throw new InvalidDataException("The lyrics are empty or exceed the supported size.");

        var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, destination, overwrite);
            return destination;
        }
        finally
        {
            try
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
            catch (IOException)
            {
                // A failed cleanup must not hide the original write/move error.
            }
            catch (UnauthorizedAccessException)
            {
                // A failed cleanup must not hide the original write/move error.
            }
        }
    }
}
