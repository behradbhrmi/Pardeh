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
using System.Runtime.InteropServices;
using Avalonia.Threading;
using Pardeh.Core.Playback;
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

    private readonly Dictionary<string, List<Action<SkinBitmap?>>> _waiters =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     Returns a cached preview or schedules its creation. External skin archives are parsed away from the UI
    ///     thread; Avalonia session creation and rasterization remain on the UI thread.
    /// </summary>
    public SkinBitmap? Get(string path)
    {
        if (_cache.TryGetValue(path, out var preview))
            return preview;
        if (_pending.Add(path))
        {
            if (SkinLoaders.Find(path) is not null)
                _ = LoadExternalAsync(path);
            else
                Dispatcher.UIThread.Post(() => Complete(path, builtIn?.Invoke(path)),
                    DispatcherPriority.Background);
        }

        return null;
    }

    /// <summary>Delivers the preview when ready; multiple views share one in-flight render.</summary>
    public void Request(string path, Action<SkinBitmap?> completed)
    {
        if (_cache.TryGetValue(path, out var cached))
        {
            completed(cached);
            return;
        }

        if (!_waiters.TryGetValue(path, out var waiters))
            _waiters[path] = waiters = [];
        waiters.Add(completed);
        Get(path);
    }

    private async Task LoadExternalAsync(string path)
    {
        SkinPackage? package = null;
        try
        {
            // ZIP decompression, loose-file reads and XML parsing do not touch Avalonia objects.
            package = await Task.Run(() => SkinLoaders.Load(path));
        }
        catch (Exception ex)
        {
            log($"Skin preview load failed for {path}: {ex.Message}");
        }

        Dispatcher.UIThread.Post(() => Complete(path, package), DispatcherPriority.Background);
    }

    private void Complete(string path, SkinPackage? package)
    {
        try
        {
            _cache[path] = package is null ? null : Render(path, package);
        }
        catch (Exception ex)
        {
            log($"Skin preview failed for {path}: {ex.Message}");
            _cache[path] = null;
        }
        finally
        {
            _pending.Remove(path);
            if (_waiters.Remove(path, out var waiters))
                foreach (var waiter in waiters)
                    try
                    {
                        waiter(_cache[path]);
                    }
                    catch (Exception ex)
                    {
                        log($"Skin preview callback failed for {path}: {ex.Message}");
                    }
        }
    }

    private SkinBitmap? Render(string path, SkinPackage package)
    {
        try
        {
            using var player = new MediaPlayer(new SilentEngine(), new NameOnlyReader());
            using var session = new SkinSession(package, player, new PreviewHost(), decoder, new MemoryPreferences())
                { Resources = resources() };
            var view = session.Start();
            for (var i = 0; i < 3; i++)
                session.Tick(TimeSpan.FromMilliseconds(30));

            // The chooser displays previews at roughly 34x66 or 72x46 DIPs. Rendering the entire
            // skin at its native 1,000-2,000px dimensions wastes most of the UI-thread time and
            // memory bandwidth. Keep the aspect ratio, but cap the rasterized preview to 360px.
            // The skin layout and element coordinates remain unchanged; only the offscreen target
            // and its drawing transform are scaled down.
            var width = Math.Clamp((int)view.Root.Width, 1, 2000);
            var height = Math.Clamp((int)view.Root.Height, 1, 2000);
            var scale = Math.Min(1d, 360d / Math.Max(width, height));
            var size = new PixelSize(Math.Max(1, (int)Math.Ceiling(width * scale)),
                Math.Max(1, (int)Math.Ceiling(height * scale)));
            using var target = new RenderTargetBitmap(size, new Vector(96, 96));

            using (var context = target.CreateDrawingContext())
            using (context.PushTransform(Matrix.CreateScale(new Vector(scale, scale))))
            {
                new SkinRenderer().Render(context, view);
            }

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

            return Trim(new SkinBitmap(size.Width, size.Height, pixels));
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