// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: FullScreenControls.Preview.cs
// 
// ====================================================

using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Pardeh.Core.Notices;
using Pardeh.Core.Playback;

namespace Pardeh.UI.Rendering;

/// <summary>The bubble over the seek bar: the picture, time, distance and chapter of the place under the pointer.</summary>
internal sealed partial class FullScreenControls
{

    private const double PictureWidth = 220;

    private ISeekPreview? _preview;

    private WriteableBitmap? _previewBitmap;

    private VideoFrame? _previewFrame;

    private MediaItem? _previewMedia;

    private void ClosePreview()
    {
        _preview?.Dispose();
        _preview = null;
        _previewMedia = null;
        _previewFrame = null;
        _previewBitmap?.Dispose();
        _previewBitmap = null;
    }

    /// <summary>The reader of preview pictures for the playing video, opened when the seek bar is first pointed at.</summary>
    private ISeekPreview? PreviewFor(MediaPlayer player)
    {
        if (!ReferenceEquals(_previewMedia, player.CurrentMedia))
        {
            ClosePreview();
            _previewMedia = player.CurrentMedia;
            _preview = player.OpenSeekPreview();
        }

        return _preview;
    }

    private bool DrawSeekPreview(DrawingContext context, Theme theme, Size area, MediaPlayer player)
    {
        if (!ReferenceEquals(_previewMedia, player.CurrentMedia) && _previewMedia is not null)
            ClosePreview();
        var duration = player.Duration;

        if (OpenMenu != PopupKind.None || _pointer is not { } pointer || _seek.Width <= 0 || duration <= 0
            || !(_dragging == "seek" || (_dragging is null && _seek.Inflate(new Thickness(2, 4)).Contains(pointer))))
            return false;

        var seconds = SeekFraction(pointer.X) * duration;
        var preview = Host?.Settings.FullScreenSeekPreview == true && player.HasVideo ? PreviewFor(player) : null;
        preview?.Request(TimeSpan.FromSeconds(seconds));
        var frame = preview?.Picture(TimeSpan.FromSeconds(seconds));

        var time = Format(MediaPlayer.FormatTime(seconds), 16, theme.Ink, true);
        var details = new List<string>();
        var away = seconds - player.CurrentPosition;
        if (_dragging is null && Math.Abs(away) >= 1)
            details.Add(PlayerNotices.Delta(away));
        if (MarkerNear(player, seconds, duration) is { } marker)
            details.Add(Shorten(marker, 30));
        var chapter = PlaybackText.ChapterIndex(player.Chapters, seconds);
        if (chapter >= 0)
            details.Add(Shorten(PlaybackText.ChapterName(player.Chapters, chapter), 32));
        var under = details.Count == 0
            ? null
            : Format(string.Join(" · ", details), 12, theme.Dim, maxWidth: Math.Min(420, area.Width - 40));

        // The picture's box keeps its size while the first picture is on its way.
        var picture = default(Size);

        if (preview is not null)
        {
            var shape = frame ?? player.CurrentVideoFrame;
            var height = shape is { Width: > 0 } ? PictureWidth * shape.Height / shape.Width : PictureWidth * 9 / 16;
            height = Math.Min(height, 170);
            var width = shape is { Width: > 0 }
                ? Math.Min(PictureWidth, height * shape.Width / shape.Height)
                : PictureWidth;
            picture = new Size(width, height);
        }

        var boxWidth = Math.Max(Math.Max(picture.Width + 8, time.Width + 24), (under?.Width ?? 0) + 24);
        var boxHeight = (picture.Height > 0 ? picture.Height + 4 : 0) + 28 + (under is null ? 0 : 18) + 4;
        var x = Math.Clamp(Math.Clamp(pointer.X, _seek.X, _seek.Right) - boxWidth / 2, 6,
            Math.Max(6, area.Width - boxWidth - 6));
        var box = new Rect(x, Math.Max(6, _seek.Y - boxHeight - 8), boxWidth, boxHeight);
        Box(context, theme, box, 7);

        var y = box.Y + 4;

        if (picture.Height > 0)
        {
            var target = new Rect(box.Center.X - picture.Width / 2, y, picture.Width, picture.Height);
            context.FillRectangle(Brushes.Black, target);

            if (frame is not null && BitmapOf(frame) is { } bitmap)
            {
                using var smooth = context.PushRenderOptions(new RenderOptions
                    { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality });
                context.DrawImage(bitmap, new Rect(0, 0, frame.Width, frame.Height), target);
            }

            y += picture.Height + 4;
        }

        TextAt(context, time, box.Center.X - time.Width / 2, y + 12);
        if (under is not null)
            TextAt(context, under, box.Center.X - under.Width / 2, y + 32);

        return true;
    }

    /// <summary>The name of a marker within a few pixels of the place.</summary>
    private string? MarkerNear(MediaPlayer player, double seconds, double duration)
    {
        var markers = player.CurrentMarkers;
        var reach = duration * 5 / Math.Max(1, _seek.Width);

        for (var i = 0; i < markers.Count; i++)
            if (Math.Abs(markers[i].Seconds - seconds) <= reach)
                return MediaPlayer.MarkerLabel(markers[i], i);

        return null;
    }

    private WriteableBitmap BitmapOf(VideoFrame frame)
    {
        if (ReferenceEquals(frame, _previewFrame) && _previewBitmap is not null)
            return _previewBitmap;

        if (_previewBitmap is null || _previewBitmap.PixelSize.Width != frame.Width ||
            _previewBitmap.PixelSize.Height != frame.Height)
        {
            _previewBitmap?.Dispose();
            _previewBitmap = new WriteableBitmap(new PixelSize(frame.Width, frame.Height), new Vector(96, 96),
                PixelFormat.Bgra8888, AlphaFormat.Opaque);
        }

        using (var buffer = _previewBitmap.Lock())
        {
            for (var y = 0; y < frame.Height; y++)
                Marshal.Copy(frame.Pixels, y * frame.Width * 4, buffer.Address + y * buffer.RowBytes, frame.Width * 4);
        }

        _previewFrame = frame;

        return _previewBitmap;
    }

}