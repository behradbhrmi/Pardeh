// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Core
// 
// > FileName: DataFiles.cs
// 
// ====================================================

using System.Collections.Concurrent;
using System.Text;
using Pardeh.Core.Changes;

namespace Pardeh.Core.Storage;

/// <summary>
///     Writes the app's own files (the library, the queue, settings) so that after a crash, a power cut or a full disk
///     each is
///     either the old one or the new one. Writing over a file in place leaves it half written then, and a half written
///     library reads as an empty one: the ratings and the play history are gone.
/// </summary>
public static class DataFiles
{

    private static readonly ConcurrentDictionary<string, Lock> Locks = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     Replaces the file with <paramref name="data" />, or throws and leaves it as it was. With <paramref name="toDisk" />
    ///     false the new contents are not waited for to reach the disk: for a small file written again and again during
    ///     playback, where losing the last write to a power cut does no harm.
    /// </summary>
    public static void Write(string path, byte[] data, bool toDisk = true)
    {
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);

        lock (Locks.GetOrAdd(full, static _ => new Lock())) // two writers of one file share one temporary name
        {
            var temp = full + ".tmp";

            try
            {
                if (toDisk)
                {
                    SafeFiles.WriteDurably(full, data);

                    return;
                }

                File.WriteAllBytes(temp, data);
                File.Move(temp, full, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                SafeFiles.TryDelete(temp);

                throw;
            }
        }
    }

    public static void Write(string path, string text, bool toDisk = true)
    {
        Write(path, Encoding.UTF8.GetBytes(text), toDisk);
    }

}

/// <summary>
///     Writes one file in the background, for a save that is made on the UI thread and is too big to wait for. Saves made
///     while one is waiting or being written become one: only the latest contents are written.
/// </summary>
public sealed class BackgroundFile(string path, TimeSpan? delay = null)
{

    private readonly TimeSpan _delay = delay ?? TimeSpan.FromMilliseconds(500);

    private readonly Lock _gate = new();

    private readonly Lock _writing = new();

    private Func<byte[]>? _pending;

    private bool _scheduled;

    /// <summary>Asks for the file to be written soon.</summary>
    /// <param name="contents">Runs later, on another thread: it must read nothing that is still being changed.</param>
    public void Save(Func<byte[]> contents)
    {
        lock (_gate)
        {
            _pending = contents;

            if (_scheduled)
                return;
            _scheduled = true;
        }

        _ = Task.Delay(_delay).ContinueWith(_ => Flush(), TaskScheduler.Default);
    }

    /// <summary>
    ///     Writes what is waiting now, and returns once it (or a write already under way) is on disk: for the app closing,
    ///     and for whoever is about to read the file.
    /// </summary>
    public void Flush()
    {
        lock (_writing)
        {
            Func<byte[]>? contents;

            lock (_gate)
            {
                contents = _pending;
                _pending = null;
                _scheduled = false;
            }

            if (contents is null)
                return;

            try
            {
                DataFiles.Write(path, contents());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A file that cannot be written is not worth interrupting playback for; the next save tries again.
            }
        }
    }

}