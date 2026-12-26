// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Android
// 
// > FileName: AndroidDownloadTarget.cs
// 
// ====================================================

using Android.Content;
using Android.Media;
using Android.Provider;
using Avalonia.Threading;
using Pardeh.Core.Downloads;
using AndroidUri = Android.Net.Uri;
using Environment = Android.OS.Environment;
using Exception = Java.Lang.Exception;
using Stream = System.IO.Stream;

namespace Pardeh.Android;

/// <summary>
///     Downloads go to Music/Pardeh in shared storage. On Android 10 and later an app needs no permission for a media file
///     it
///     makes itself: the media store entry is marked pending while it is written, so no other app lists half a file.
///     Android 7
///     to 9 need the storage permission and take a plain file.
/// </summary>
internal sealed class AndroidDownloadTarget : IDownloadTarget
{

    private const string Folder = "Pardeh";

    private static Context AppContext => Application.Context;

    private static string PlainFolder => Path.Combine(Environment.ExternalStorageDirectory!.AbsolutePath,
        Environment.DirectoryMusic!, Folder);

    public string Description => "Music/Pardeh on this device";

    public async Task<string> PublishAsync(string localFile, string fileName, CancellationToken cancel)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(29))
            return await Task.Run(() => Insert(localFile, fileName, cancel), cancel).ConfigureAwait(false);

        // The question must be asked from the screen's thread.
        var granted = await Dispatcher.UIThread.InvokeAsync(() =>
            MainActivity.Current?.RequestAsync("android.permission.WRITE_EXTERNAL_STORAGE") ?? Task.FromResult(false));

        if (!granted)
            throw new IOException("Permission to save in the Music folder was not given.");
        var path = await new FolderDownloadTarget(PlainFolder).PublishAsync(localFile, fileName, cancel)
            .ConfigureAwait(false);
        MediaScannerConnection.ScanFile(AppContext, [path], null, null);

        return path;
    }

    private static string Insert(string localFile, string fileName, CancellationToken cancel)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(29))
            throw new NotSupportedException();
        var resolver = AppContext.ContentResolver ?? throw new IOException("Android's media store is not there.");
        var values = new ContentValues();
        values.Put(MediaStore.IMediaColumns.DisplayName, fileName);
        values.Put(MediaStore.IMediaColumns.MimeType, AudioSniffer.MimeType(Path.GetExtension(fileName)));
        values.Put(MediaStore.IMediaColumns.RelativePath, Environment.DirectoryMusic + "/" + Folder);
        values.Put(MediaStore.IMediaColumns.IsPending, 1);
        AndroidUri? uri = null;
        var finished = false;

        try
        {
            cancel.ThrowIfCancellationRequested();
            // The store never overwrites: a taken name gets a number.
            uri = resolver.Insert(MediaStore.Audio.Media.GetContentUri(MediaStore.VolumeExternalPrimary)!, values)
                  ?? throw new IOException("Android did not make the new file.");

            using (var from = File.OpenRead(localFile))
            using (var to = resolver.OpenOutputStream(uri) ??
                            throw new IOException("Android did not open the new file."))
            {
                CopyTo(from, to, cancel);
                to.Flush();
            }

            cancel.ThrowIfCancellationRequested();
            var done = new ContentValues();
            done.Put(MediaStore.IMediaColumns.IsPending, 0);

            if (resolver.Update(uri, done, null, null) != 1)
                throw new IOException("Android did not finish the new file.");

#pragma warning disable CA1422 // _data is deprecated but is the only way to give FFmpeg and TagLib a real path
            using var cursor = resolver.Query(uri, ["_data"], null, null, null);
#pragma warning restore CA1422
            var path = cursor is not null && cursor.MoveToFirst() ? cursor.GetString(0) : null;

            if (path is null || !File.Exists(path) || new FileInfo(path).Length != new FileInfo(localFile).Length)
                throw new IOException("The new file can't be read back.");
            finished = true;

            return path;
        }
        catch (Exception ex)
        {
            throw new IOException("Android refused the new file: " + ex.Message, ex);
        }
        finally
        {
            // Half a file is worse than none.
            if (!finished && uri is not null)
                try
                {
                    resolver.Delete(uri, null, null);
                }
                catch (Exception)
                {
                }
        }
    }

    /// <summary>Copies in cancellable chunks so a large publication can be stopped without exposing a partial media item.</summary>
    private static void CopyTo(Stream source, Stream destination, CancellationToken cancel)
    {
        var buffer = new byte[81920];

        while (true)
        {
            cancel.ThrowIfCancellationRequested();
            var read = source.Read(buffer, 0, buffer.Length);

            if (read == 0)
                return;
            destination.Write(buffer, 0, read);
        }
    }

}