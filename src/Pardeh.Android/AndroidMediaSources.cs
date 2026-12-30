// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Android
// 
// > FileName: AndroidMediaSources.cs
// 
// ====================================================

using Android.Content;
using Android.Provider;
using Android.Systems;
using Java.Lang;
using Microsoft.Win32.SafeHandles;
using Pardeh.Core.Duplicates;
using Pardeh.Core.Library;
using Pardeh.Core.LyricsKit;
using AndroidUri = Android.Net.Uri;
using Exception = System.Exception;

namespace Pardeh.Android;

/// <summary>
///     Content URIs and the media store for the shared player: a picked file or folder is a content URI. FFmpeg reads it
///     through a
///     custom AVIOContext over a seekable stream (ParcelFileDescriptor), TagLib through the same kind of stream. "Device
///     music"
///     lists the MediaStore with real file paths (READ_MEDIA_AUDIO / READ_MEDIA_VIDEO), and a picked folder tree is walked
///     with
///     DocumentsContract.
/// </summary>
internal sealed class AndroidMediaSources : ILibrarySourceProvider
{

    private static readonly (string Alias, string Real)[] PathAliases =
    [
        ("/sdcard/", "/storage/emulated/0/"), ("/storage/self/primary/", "/storage/emulated/0/"),
        ("/mnt/sdcard/", "/storage/emulated/0/"),
        ("/data/media/0/", "/storage/emulated/0/"), ("/data/data/", "/data/user/0/")
    ];

    private static Context AppContext => Application.Context;

    public bool Handles(string folder)
    {
        return folder.StartsWith("mediastore:", StringComparison.Ordinal) || MediaSources.IsContent(folder);
    }

    public IEnumerable<SourceFile> Enumerate(string folder, CancellationToken cancel)
    {
        if (folder.StartsWith("mediastore:", StringComparison.Ordinal))
            return QueryStore(folder == MediaSources.DeviceVideo
                ? MediaStore.Video.Media.ExternalContentUri!
                : MediaStore.Audio.Media.ExternalContentUri!, cancel);

        return WalkTree(folder, cancel);
    }

    public static void Install()
    {
        MediaSources.Provider = new AndroidMediaSources();
        MediaSources.ContentOpener = OpenStream;
        MediaSources.NameResolver = QueryName;
        MediaSources.PersistAccess = Persist;
        MediaSources.IdentityKey = IdentityKey;
        MediaSources.SiblingResolver = Siblings;
        MediaSources.ContentSidecarWriter = SaveSidecar;
        PhysicalFiles.PlatformId = FileId;
    }

    /// <summary>
    ///     The device and file numbers behind a source, which are the same by every route to one file. A document of the
    ///     phone's own storage is asked about by its real path, so that it compares with "Device music"; a document of any
    ///     other
    ///     provider (a cloud, another app) may be anything, so it is unknown and never removed as a copy.
    /// </summary>
    private static string? FileId(string source)
    {
        if (IdentityKey(source) is not { } path || MediaSources.IsContent(path))
            return null;

        try
        {
            return Os.Stat(path) is { StIno: not 0 } about ? $"{about.StDev:x}:{about.StIno:x}" : null;
        }
        catch (ErrnoException)
        {
            return null;
        }
    }

    /// <summary>
    ///     The files in the same folder as a document of a picked tree whose name is the same apart from the extension (lyrics
    ///     .lrc / .txt
    ///     next to a song). Only a document reached through a folder tree can be asked; anything else (a single picked file,
    ///     another
    ///     provider's URI) has no siblings. Not verified on a device.
    /// </summary>
    private static IReadOnlyList<string> Siblings(string source, IReadOnlyList<string> extensions)
    {
        try
        {
            var uri = AndroidUri.Parse(source)!;

            if (uri.PathSegments is not { } segments || !segments.Contains("tree"))
                return [];
            var documentId = DocumentsContract.GetDocumentId(uri);

            if (documentId is null)
                return [];
            var slash = documentId.LastIndexOf('/');
            var colon = documentId.IndexOf(':');
            var parentId = slash >= 0 ? documentId[..slash] : colon >= 0 ? documentId[..(colon + 1)] : null;

            if (parentId is null || QueryName(source) is not { Length: > 0 } name)
                return [];
            var stem = Path.GetFileNameWithoutExtension(name);

            var children = DocumentsContract.BuildChildDocumentsUriUsingTree(uri, parentId)!;
            var found = new List<(int Rank, string Uri)>();
            using var cursor = AppContext.ContentResolver?.Query(children,
                [DocumentsContract.Document.ColumnDocumentId, DocumentsContract.Document.ColumnDisplayName], null, null,
                null);

            while (cursor is not null && cursor.MoveToNext())
            {
                var childName = cursor.GetString(1) ?? string.Empty;

                if (!Path.GetFileNameWithoutExtension(childName).Equals(stem, StringComparison.OrdinalIgnoreCase))
                    continue;
                var rank = -1;
                for (var i = 0; i < extensions.Count; i++)
                    if (extensions[i].Equals(Path.GetExtension(childName), StringComparison.OrdinalIgnoreCase))
                        rank = i;
                if (rank >= 0)
                    found.Add((rank,
                        DocumentsContract.BuildDocumentUriUsingTree(uri, cursor.GetString(0)!)!.ToString()!));
            }

            return found.OrderBy(f => f.Rank).Select(f => f.Uri).ToList();
        }
        catch (Exception)
        {
            return [];
        }
    }

    /// <summary>
    ///     The real file path behind a source: a document URI ("primary:Music/a.mp3") becomes /storage/emulated/0/Music/a.mp3
    ///     and
    ///     the aliases of the same storage (/sdcard, /storage/self/primary) are folded together. Null: unknown (a picker URI
    ///     of another provider), the library falls back to comparing tags.
    /// </summary>
    internal static string? IdentityKey(string source)
    {
        if (!MediaSources.IsContent(source))
        {
            foreach (var (alias, real) in PathAliases)
                if (source.StartsWith(alias, StringComparison.Ordinal))
                    return real + source[alias.Length..];

            return source;
        }

        if (!source.Contains("com.android.externalstorage.documents", StringComparison.Ordinal))
            return null;
        var marker = source.LastIndexOf("/document/", StringComparison.Ordinal);

        if (marker < 0)
            return null;
        var id = Uri.UnescapeDataString(source[(marker + "/document/".Length)..]);
        var colon = id.IndexOf(':');

        if (colon <= 0)
            return null;
        var volume = id[..colon];
        var rest = id[(colon + 1)..];

        return volume == "primary" ? "/storage/emulated/0/" + rest : "/storage/" + volume + "/" + rest;
    }

    /// <summary>
    /// Writes a sidecar into the parent folder of a picked document-tree item. Providers that do not expose a writable
    /// tree or cannot create documents fail without changing existing lyrics. Replacement is deliberately not attempted:
    /// SAF providers do not offer a portable atomic replace operation.
    /// </summary>
    private static string? SaveSidecar(string source, Lyrics lyrics, bool overwrite)
    {
        var uri = AndroidUri.Parse(source)!;
        if (uri.PathSegments is not { } segments || !segments.Contains("tree"))
            throw new IOException("Saving lyrics requires a writable folder picked through Android's folder picker.");

        var documentId = DocumentsContract.GetDocumentId(uri);
        if (documentId is null || QueryName(source) is not { Length: > 0 } name)
            throw new IOException("The selected audio document or its parent folder could not be resolved.");

        var slash = documentId.LastIndexOf('/');
        var colon = documentId.IndexOf(':');
        var parentId = slash >= 0 ? documentId[..slash] : colon >= 0 ? documentId[..(colon + 1)] : null;
        if (parentId is null)
            throw new IOException("The selected document has no writable parent folder.");

        if (Siblings(source, [".lrc", ".txt"]).Count > 0)
            throw new IOException(overwrite
                ? "Replacing an existing lyrics document is not supported safely by this document provider. The original file was left unchanged."
                : "A lyrics sidecar already exists for this song. The existing document was left unchanged.");

        var extension = lyrics.Synced ? ".lrc" : ".txt";
        var destinationName = Path.GetFileNameWithoutExtension(name) + extension;
        var parent = DocumentsContract.BuildDocumentUriUsingTree(uri, parentId)!;
        var mime = lyrics.Synced ? "text/plain" : "text/plain";
        AndroidUri? created = null;
        try
        {
            created = DocumentsContract.CreateDocument(AppContext.ContentResolver!, parent, mime, destinationName);
            if (created is null)
                throw new IOException("The document provider refused to create the lyrics sidecar.");

            var bytes = new System.Text.UTF8Encoding(false).GetBytes(lyrics.ToLrc(false));
            if (bytes.Length == 0 || bytes.Length > LyricsLimits.MaxBytes)
                throw new InvalidDataException("The lyrics are empty or exceed the supported size.");

            using (var output = AppContext.ContentResolver!.OpenOutputStream(created, "w")
                                ?? throw new IOException("The document provider did not open the new lyrics file for writing."))
            {
                output.Write(bytes, 0, bytes.Length);
                output.Flush();
            }

            return created.ToString();
        }
        catch
        {
            if (created is not null)
                try { DocumentsContract.DeleteDocument(AppContext.ContentResolver!, created); }
                catch (Exception) { /* Keep the original write failure; the provider may not support cleanup. */ }
            throw;
        }
    }

    private static Stream? OpenStream(string source)
    {
        try
        {
            var pfd = AppContext.ContentResolver?.OpenFileDescriptor(AndroidUri.Parse(source)!, "r");

            return pfd is null ? null : new FileStream(new SafeFileHandle(pfd.DetachFd(), true), FileAccess.Read);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string? QueryName(string source)
    {
        try
        {
            using var cursor = AppContext.ContentResolver?.Query(AndroidUri.Parse(source)!,
                [IOpenableColumns.DisplayName], null, null, null);

            return cursor is not null && cursor.MoveToFirst() ? cursor.GetString(0) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // Read and write (changing tags, names and removing need write); a source that only grants reading keeps that.
    private static void Persist(string uri)
    {
        try
        {
            AppContext.ContentResolver?.TakePersistableUriPermission(AndroidUri.Parse(uri)!,
                ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission);
        }
        catch (SecurityException)
        {
            AppContext.ContentResolver?.TakePersistableUriPermission(AndroidUri.Parse(uri)!,
                ActivityFlags.GrantReadUriPermission);
        }
    }

    private static IEnumerable<SourceFile> QueryStore(AndroidUri table, CancellationToken cancel)
    {
        var rows = new List<SourceFile>();
        cancel.ThrowIfCancellationRequested();

        try
        {
#pragma warning disable CA1422 // _data is deprecated but is the only way to give FFmpeg and TagLib a real path
            string[] columns = ["_data", "_size", "date_modified", "_display_name"];
            using var cursor = AppContext.ContentResolver?.Query(table, columns, null, null, null);

            if (cursor is null)
                throw new IOException("Android MediaStore did not provide a readable cursor.");

            while (cursor.MoveToNext())
            {
                cancel.ThrowIfCancellationRequested();
                var path = cursor.GetString(0);

                if (string.IsNullOrEmpty(path))
                    continue;
                rows.Add(new SourceFile(path, cursor.GetLong(1),
                    DateTimeOffset.FromUnixTimeSeconds(cursor.GetLong(2)).UtcDateTime,
                    cursor.GetString(3) ?? Path.GetFileName(path)));
            }
#pragma warning restore CA1422
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // A failed query is not an empty library; let the library retain its last complete snapshot.
            throw new IOException("Android MediaStore could not be enumerated.", ex);
        }

        return rows;
    }

    private static IEnumerable<SourceFile> WalkTree(string tree, CancellationToken cancel)
    {
        var treeUri = AndroidUri.Parse(tree)!;
        var rootId = DocumentsContract.GetTreeDocumentId(treeUri)!;
        var pending = new Stack<string>();
        pending.Push(rootId);
        string[] columns =
        [
            DocumentsContract.Document.ColumnDocumentId, DocumentsContract.Document.ColumnDisplayName,
            DocumentsContract.Document.ColumnMimeType,
            DocumentsContract.Document.ColumnSize, DocumentsContract.Document.ColumnLastModified
        ];

        while (pending.Count > 0)
        {
            cancel.ThrowIfCancellationRequested();
            var children = DocumentsContract.BuildChildDocumentsUriUsingTree(treeUri, pending.Pop())!;
            var found = new List<SourceFile>();

            try
            {
                using var cursor = AppContext.ContentResolver?.Query(children, columns, null, null, null);

                if (cursor is null)
                    throw new IOException("The Android document provider did not return a readable folder cursor.");

                while (cursor.MoveToNext())
                {
                    var id = cursor.GetString(0)!;
                    var name = cursor.GetString(1) ?? string.Empty;

                    if (cursor.GetString(2) == DocumentsContract.Document.MimeTypeDir)
                    {
                        pending.Push(id);

                        continue;
                    }

                    var uri = DocumentsContract.BuildDocumentUriUsingTree(treeUri, id)!.ToString()!;
                    found.Add(new SourceFile(uri, cursor.GetLong(3),
                        DateTimeOffset.FromUnixTimeMilliseconds(cursor.GetLong(4)).UtcDateTime, name));
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // A folder that cannot be listed makes this scan incomplete, not an empty result.
                throw new IOException("The Android document provider could not enumerate a folder.", ex);
            }

            foreach (var file in found)
                yield return file;
        }
    }

}