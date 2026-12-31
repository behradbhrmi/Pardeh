// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: SkinPreview.cs
// 
// ====================================================

using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Avalonia.Threading;
using Pardeh.Core.Playback;
using Pardeh.Core.Storage;
using Pardeh.Skinning.Imaging;
using Pardeh.Skinning.Model;
using Pardeh.Skinning.Runtime;
using Pardeh.Skinning.Runtime.Menus;
using Pardeh.Skinning.Wmp;

namespace Pardeh.UI.Rendering;

/// <summary>
///     Pictures of skins for the Skin Chooser: each skin is loaded into a throwaway session (silent player,
///     no-op host) and drawn offscreen once. Results are cached per path.
/// </summary>
internal sealed class SkinPreview(
    IImageDecoder decoder,
    Func<WmpResources?> resources,
    Action<string> log,
    Func<string, SkinPackage?>? builtIn = null)
{

    private readonly Dictionary<string, SkinBitmap?> _cache = new(StringComparer.OrdinalIgnoreCase);

    private readonly HashSet<string> _pending = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, long> _requestedAt = new(StringComparer.OrdinalIgnoreCase);

    private bool _firstPreviewLogged;

    private readonly Dictionary<string, List<Action<SkinBitmap?>>> _waiters =
        new(StringComparer.OrdinalIgnoreCase);

    // Package creation for built-in looks and offscreen rendering touch Avalonia and must run on the UI thread.
    // Queue one preview at a time at Background priority so a cold chooser load yields to input and animation.
    private readonly Queue<PreviewWork> _renderQueue = [];

    private string? _priorityPath;

    /// <summary>Marks only the currently selected skin urgent at every thumbnail size.</summary>
    public void Prioritize(string path)
    {
        _priorityPath = path;

        if (_renderQueue.Count < 2 || !_renderQueue.Any(work => PathsEqual(work.Path, path)))
            return;

        var queued = _renderQueue.ToArray();
        _renderQueue.Clear();
        foreach (var work in queued.OrderByDescending(work => PathsEqual(work.Path, path)))
            _renderQueue.Enqueue(work);
    }

    private static bool PathsEqual(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private bool _renderScheduled;

    /// <summary>
    ///     Returns a cached preview or schedules its creation. External skin archives are parsed away from the UI
    ///     thread; Avalonia session creation and rasterization remain on the UI thread.
    /// </summary>
    public SkinBitmap? Get(string path, int maxDimension = 360)
    {
        maxDimension = Math.Clamp(maxDimension, 64, 360);
        var key = PreviewKey(path, maxDimension);
        if (_cache.TryGetValue(key, out var preview))
            return preview;
        if (_pending.Add(key))
        {
            _requestedAt[key] = Stopwatch.GetTimestamp();
            _ = LoadOrBuildAsync(path, maxDimension, key);
        }

        return null;
    }

    private static string PreviewKey(string path, int maxDimension) => path + "\0" + maxDimension;

    /// <summary>Delivers the preview when ready; multiple views share one in-flight render.</summary>
    public void Request(string path, Action<SkinBitmap?> completed, int maxDimension = 360)
    {
        maxDimension = Math.Clamp(maxDimension, 64, 360);
        var key = PreviewKey(path, maxDimension);
        if (_cache.TryGetValue(key, out var cached))
        {
            try
            {
                completed(cached);
            }
            catch (Exception ex)
            {
                log($"Skin preview callback failed for {path}: {ex.Message}");
            }

            return;
        }

        if (!_waiters.TryGetValue(key, out var waiters))
            _waiters[key] = waiters = [];
        waiters.Add(completed);
        Get(path, maxDimension);
    }

    private async Task LoadOrBuildAsync(string path, int maxDimension, string key)
    {
        try
        {
            // A small raw-pixel cache avoids both archive parsing and offscreen rendering on later launches.
            var cacheTimer = Stopwatch.StartNew();
            var cached = await Task.Run(() => ReadCache(path, maxDimension));
            log($"Skin preview cache {(cached is null ? "miss" : "hit")} for {Path.GetFileName(path)} in {cacheTimer.Elapsed.TotalMilliseconds:0.0} ms.");
            if (cached is not null)
            {
                Dispatcher.UIThread.Post(() => Finish(key, path, maxDimension, cached), DispatcherPriority.Background);
                return;
            }

            if (SkinLoaders.Find(path) is not null)
            {
                // ZIP decompression, loose-file reads and XML parsing do not touch Avalonia objects.
                var loadTimer = Stopwatch.StartNew();
                var package = await Task.Run(() => SkinLoaders.Load(path));
                log($"Skin preview package loaded for {Path.GetFileName(path)} in {loadTimer.ElapsedMilliseconds} ms.");
                Dispatcher.UIThread.Post(() => EnqueueRender(new PreviewWork(key, path, maxDimension, package, null)),
                    DispatcherPriority.Background);
            }
            else
                Dispatcher.UIThread.Post(
                    () => EnqueueRender(new PreviewWork(key, path, maxDimension, null, () => builtIn?.Invoke(path))),
                    DispatcherPriority.Background);
        }
        catch (Exception ex)
        {
            log($"Skin preview load failed for {path}: {ex.Message}");
            Dispatcher.UIThread.Post(() => Finish(key, path, maxDimension, null), DispatcherPriority.Background);
        }
    }

    private void EnqueueRender(PreviewWork work)
    {
        work = work with { QueuedAt = Stopwatch.GetTimestamp() };
        if (_priorityPath is not null && PathsEqual(work.Path, _priorityPath))
        {
            var queued = _renderQueue.ToArray();
            _renderQueue.Clear();
            _renderQueue.Enqueue(work);
            foreach (var pending in queued)
                _renderQueue.Enqueue(pending);
        }
        else
            _renderQueue.Enqueue(work);
        ScheduleNextRender();
    }

    private void ScheduleNextRender()
    {
        if (_renderScheduled || _renderQueue.Count == 0)
            return;

        _renderScheduled = true;
        Dispatcher.UIThread.Post(ProcessNextRender, DispatcherPriority.Background);
    }

    private void ProcessNextRender()
    {
        _renderScheduled = false;
        if (_renderQueue.Count == 0)
            return;

        var work = _renderQueue.Dequeue();
        log($"Skin preview render queue wait for {Path.GetFileName(work.Path)}: {Stopwatch.GetElapsedTime(work.QueuedAt).TotalMilliseconds:0.0} ms; {_renderQueue.Count} item(s) remain.");
        try
        {
            var package = work.Package ?? work.Build?.Invoke();
            Complete(work.Key, work.Path, work.MaxDimension, package);
        }
        catch (Exception ex)
        {
            log($"Skin preview build failed for {work.Path}: {ex.Message}");
            Finish(work.Key, work.Path, work.MaxDimension, null);
        }

        // Yield back to Avalonia before starting another full offscreen render.
        ScheduleNextRender();
    }

    private void Complete(string key, string path, int maxDimension, SkinPackage? package)
    {
        SkinBitmap? preview = null;
        try
        {
            preview = package is null ? null : Render(path, package, maxDimension);
        }
        catch (Exception ex)
        {
            log($"Skin preview failed for {path}: {ex.Message}");
        }

        Finish(key, path, maxDimension, preview);
    }

    private void Finish(string key, string path, int maxDimension, SkinBitmap? preview)
    {
        // Only successful previews are memoized. A transient failure must be retryable when the
        // chooser is reopened or the same entry is requested again.
        if (preview is not null)
            _cache[key] = preview;
        else
            _cache.Remove(key);
        _pending.Remove(key);
        if (_requestedAt.Remove(key, out var requestedAt))
        {
            var elapsed = Stopwatch.GetElapsedTime(requestedAt).TotalMilliseconds;
            log($"Skin preview ready for {Path.GetFileName(path)} in {elapsed:0.0} ms ({(preview is null ? "unavailable" : "usable")}).");
            if (preview is not null && !_firstPreviewLogged)
            {
                _firstPreviewLogged = true;
                log($"Skin chooser first usable preview available after {elapsed:0.0} ms.");
            }
        }
        if (preview is not null)
            _ = Task.Run(() => WriteCache(path, maxDimension, preview));
        if (_waiters.Remove(key, out var waiters))
            foreach (var waiter in waiters)
                try
                {
                    waiter(preview);
                }
                catch (Exception ex)
                {
                    log($"Skin preview callback failed for {path}: {ex.Message}");
                }
    }

    private static string CacheFile(string path, int maxDimension)
    {
        var identity = new StringBuilder().Append(AppInfo.Version).Append('\n').Append(path)
            .Append('\n').Append(maxDimension);
        try
        {
            if (!path.StartsWith("fullmode:", StringComparison.OrdinalIgnoreCase) && File.Exists(path))
            {
                var info = new FileInfo(path);
                identity.Append('\n').Append(info.Length).Append(':').Append(info.LastWriteTimeUtc.Ticks);
                if (Path.GetExtension(path).Equals(".wms", StringComparison.OrdinalIgnoreCase))
                    identity.Append(':').Append(Directory.GetLastWriteTimeUtc(info.DirectoryName!).Ticks);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            identity.Append(":unstatable");
        }

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity.ToString())));
        return Path.Combine(AppPaths.DataDirectory, "skin-previews", hash + ".bin");
    }

    private static SkinBitmap? ReadCache(string path, int maxDimension)
    {
        try
        {
            var file = CacheFile(path, maxDimension);
            if (!File.Exists(file))
                return null;
            using var stream = File.OpenRead(file);
            using var reader = new BinaryReader(stream);
            var width = reader.ReadInt32();
            var height = reader.ReadInt32();
            if (width is < 1 || width > maxDimension || height is < 1 || height > maxDimension ||
                stream.Length - stream.Position != (long)width * height * 4)
                return null;
            var pixels = reader.ReadBytes(width * height * 4);
            return pixels.Length == width * height * 4 ? new SkinBitmap(width, height, pixels) : null;
        }
        catch (Exception)
        {
            // The cache is optional. A corrupt or inaccessible cache must fall through to normal skin loading.
            return null;
        }
    }

    private static void WriteCache(string path, int maxDimension, SkinBitmap preview)
    {
        try
        {
            using var stream = new MemoryStream(8 + preview.Pixels.Length);
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                writer.Write(preview.Width);
                writer.Write(preview.Height);
                writer.Write(preview.Pixels);
            }
            DataFiles.Write(CacheFile(path, maxDimension), stream.ToArray(), toDisk: false);
        }
        catch (Exception)
        {
            // Preview caching is an optimization; any cache failure must never interrupt skin selection.
        }
    }

    private SkinBitmap? Render(string path, SkinPackage package, int maxDimension)
    {
        try
        {
            var totalTimer = Stopwatch.StartNew();
            var phaseTimer = Stopwatch.StartNew();
            using var player = new MediaPlayer(new SilentEngine(), new NameOnlyReader());
            using var session = new SkinSession(package, player, new PreviewHost(), decoder, new MemoryPreferences())
                { Resources = resources() };
            var view = session.Start();
            for (var i = 0; i < 3; i++)
                session.Tick(TimeSpan.FromMilliseconds(30));
            var sessionMs = phaseTimer.ElapsedMilliseconds;

            // The chooser displays previews at roughly 34x66 or 72x46 DIPs. Rendering the entire
            // skin at its native 1,000-2,000px dimensions wastes most of the UI-thread time and
            // memory bandwidth. Keep the aspect ratio, but cap the rasterized preview to the requested thumbnail size (360px for the desktop preview, 180px for mobile rows).
            // The skin layout and element coordinates remain unchanged; only the offscreen target
            // and its drawing transform are scaled down.
            var width = Math.Clamp((int)view.Root.Width, 1, 2000);
            var height = Math.Clamp((int)view.Root.Height, 1, 2000);
            var scale = Math.Min(1d, (double)maxDimension / Math.Max(width, height));
            var size = new PixelSize(Math.Max(1, (int)Math.Ceiling(width * scale)),
                Math.Max(1, (int)Math.Ceiling(height * scale)));
            phaseTimer.Restart();
            using var target = new RenderTargetBitmap(size, new Vector(96, 96));

            using (var context = target.CreateDrawingContext())
            using (context.PushTransform(Matrix.CreateScale(new Vector(scale, scale))))
            {
                new SkinRenderer().Render(context, view);
            }
            var drawMs = phaseTimer.ElapsedMilliseconds;

            // Copy pixels directly from the render target. Encoding PNG and immediately decoding it
            // again used to allocate a compressed stream plus another full pixel buffer for every skin.
            var pixels = new byte[size.Width * size.Height * 4];
            var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try
            {
                target.CopyPixels(new PixelRect(0, 0, size.Width, size.Height), handle.AddrOfPinnedObject(),
                    pixels.Length, size.Width * 4);
            }
            finally
            {
                handle.Free();
            }
            BitmapBridge.ToBgra(pixels, target.Format);
            var copyMs = phaseTimer.ElapsedMilliseconds - drawMs;

            phaseTimer.Restart();
            var trimmed = Trim(new SkinBitmap(size.Width, size.Height, pixels));
            var trimMs = phaseTimer.ElapsedMilliseconds;
            log($"Skin preview rendered for {Path.GetFileName(path)}: {totalTimer.ElapsedMilliseconds} ms " +
                $"(session {sessionMs}, draw {drawMs}, pixels {copyMs}, trim {trimMs}); " +
                $"{trimmed.Width}x{trimmed.Height}.");

            return trimmed;
        }
        catch (Exception ex)
        {
            log($"Skin preview failed for {path}: {ex.Message}");

            return null;
        }
    }

    /// <summary>Crops away fully transparent margins (shaped skins rarely fill their view).</summary>
    private static SkinBitmap Trim(SkinBitmap bitmap)
    {
        int left = bitmap.Width, top = bitmap.Height, right = -1, bottom = -1;

        for (var y = 0; y < bitmap.Height; y++)
        for (var x = 0; x < bitmap.Width; x++)
        {
            if (bitmap.GetAlpha(x, y) == 0)
                continue;
            left = Math.Min(left, x);
            right = Math.Max(right, x);
            top = Math.Min(top, y);
            bottom = Math.Max(bottom, y);
        }

        if (right < 0 || (left == 0 && top == 0 && right == bitmap.Width - 1 && bottom == bitmap.Height - 1))
            return bitmap;
        int w = right - left + 1, h = bottom - top + 1;
        var pixels = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
            Buffer.BlockCopy(bitmap.Pixels, ((top + y) * bitmap.Width + left) * 4, pixels, y * w * 4, w * 4);

        return new SkinBitmap(w, h, pixels);
    }

    private sealed record PreviewWork(string Key, string Path, int MaxDimension, SkinPackage? Package,
        Func<SkinPackage?>? Build)
    {
        public long QueuedAt { get; init; }
    }

    private sealed class SilentEngine : IPlaybackEngine
    {

        public bool IsOpen => false;

        public TimeSpan Position { get; set; }

        public TimeSpan Duration => TimeSpan.Zero;

        public float Volume { get; set; } = 0.5f;

        public float Balance { get; set; }

        public bool Muted { get; set; }

        public EqualizerSettings Equalizer { get; } = new();
#pragma warning disable CS0067 // never raised: nothing plays
        public event EventHandler? PlaybackEnded;
#pragma warning restore CS0067
        public void Open(string source)
        {
            throw new InvalidOperationException("Previews don't play media.");
        }

        public void Close()
        {
        }

        public void Play()
        {
        }

        public void Pause()
        {
        }

        public void Stop()
        {
        }

        public bool GetSpectrum(Span<float> bins)
        {
            return false;
        }

        public (int Width, int Height) VideoSize => (0, 0);

        public VideoFrame? CurrentVideoFrame => null;

        public void Dispose()
        {
        }

    }

    private sealed class NameOnlyReader : IMediaInfoReader
    {

        public MediaItem Read(string source)
        {
            return new MediaItem(source);
        }

    }

    private sealed class MemoryPreferences : IPreferenceStore
    {

        public string? Load(string themeId, string key)
        {
            return null;
        }

        public void Save(string themeId, string key, string value)
        {
        }

    }

    private sealed class PreviewHost : ISkinHost
    {

        public void ViewChanged(SkinView view)
        {
        }

        public void ResizeView(SkinView view, double width, double height)
        {
        }

        public (double Width, double Height) MaxViewSize => (2000, 2000);

        public void MinimizeView(SkinView view)
        {
        }

        public void BeginResize(SkinView view, string edge)
        {
        }

        public void CloseSkin()
        {
        }

        public void ReturnToFullMode()
        {
        }

        public string? ShowOpenFileDialog(string dialogType, string filter)
        {
            return null;
        }

        public void LaunchUrl(string url)
        {
        }

        public void ShowPopup(SkinView view, IReadOnlyList<string> items, int selectedIndex, Action<int> onSelected)
        {
        }

        public int ShowPopupModal(SkinView view, IReadOnlyList<string> items)
        {
            return -1;
        }

        public void ShowMenu(SkinView view, IReadOnlyList<MenuEntry> entries)
        {
        }

        public void ShowMessage(string text)
        {
        }

        public double MeasureText(string text, string fontFamily, double sizePoints, bool bold)
        {
            return text.Length * sizePoints * 0.6;
        }

        public object? RunCommand(string name, IReadOnlyList<object?> args)
        {
            return null;
        }

        public void Log(string message)
        {
        }

    }

}