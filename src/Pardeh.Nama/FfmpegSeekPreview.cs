// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Nama
// 
// > FileName: FfmpegSeekPreview.cs
// 
// ====================================================

using FFmpeg.AutoGen;
using Pardeh.Core.Playback;
using Pardeh.Ffmpeg;

namespace Pardeh.Nama;

/// <summary>
///     The pictures over the seek bar. It reads the file a second time on its own low-priority thread, so playback is not
///     touched. A request is answered first with the key picture before the place (quick), and then, if the pointer stays,
///     with the picture at the place itself.
/// </summary>
internal sealed unsafe class FfmpegSeekPreview : ISeekPreview
{

    /// <summary>The width of a preview picture, in pixels.</summary>
    public const int PictureWidth = 256;

    private const int CacheLimit = 160;

    /// <summary>The pointer must rest this long before the exact picture is looked for.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(120);

    /// <summary>Looking for the exact picture gives up after this long and the key picture stays.</summary>
    private static readonly TimeSpan ExactLimit = TimeSpan.FromSeconds(3);

    private readonly Dictionary<long, (VideoFrame Frame, bool Exact)> _cache = [];

    private readonly Queue<long> _cacheOrder = new();

    private readonly object _gate = new();

    private readonly string _path;

    private readonly Thread _thread;

    private readonly AutoResetEvent _wake = new(false);

    private AVFrame* _bgra;

    private AVCodecContext* _codec;

    private AVFormatContext* _format;

    private AVFrame* _frame;

    private VideoFrame? _latest;

    private AVPacket* _packet;

    private long _sequence;

    private volatile bool _stop;

    private int _stream = -1;

    private SwsContext* _sws;

    private AVRational _timeBase;

    private volatile int _version;

    private long _wanted = -1;

    public FfmpegSeekPreview(string path)
    {
        _path = path;
        _thread = new Thread(Run)
            { IsBackground = true, Name = "Pardeh seek preview", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    public void Request(TimeSpan at)
    {
        var bucket = Bucket(at);

        lock (_gate)
        {
            if (_stop || bucket == _wanted)
                return;
            _wanted = bucket;
            _version++;
            if (_cache.TryGetValue(bucket, out var cached))
                _latest = cached.Frame;
        }

        _wake.Set();
    }

    public VideoFrame? Picture(TimeSpan at)
    {
        lock (_gate)
        {
            return _cache.TryGetValue(Bucket(at), out var cached) ? cached.Frame : _latest;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_stop)
                return;
            _stop = true;
        }

        // Not joined: a read in progress ends by itself, and the thread then frees everything it owns.
        _wake.Set();
    }

    /// <summary>Places half a second apart share a picture.</summary>
    private static long Bucket(TimeSpan at)
    {
        return (long)Math.Round(Math.Max(0, at.TotalSeconds) * 2);
    }

    private static TimeSpan PlaceOf(long bucket)
    {
        return TimeSpan.FromSeconds(bucket / 2.0);
    }

    private void Run()
    {
        try
        {
            Open();
            var done = -1;

            while (!_stop)
            {
                _wake.WaitOne();

                while (!_stop && done != _version)
                {
                    long bucket;
                    int version;
                    bool have, exact;

                    lock (_gate)
                    {
                        bucket = _wanted;
                        version = _version;
                        have = _cache.TryGetValue(bucket, out var cached);
                        exact = have && cached.Exact;
                    }

                    if (!have)
                        Make(bucket, version, false);

                    // A moving pointer asks for another place before this ends; the exact picture waits for it to rest.
                    // (After a signal the loop reads the request again, so the exact picture is not forgotten.)
                    if (!exact)
                    {
                        if (_wake.WaitOne(Settle))
                            continue;
                        Make(bucket, version, true);
                    }

                    if (_version == version)
                        done = version;
                }
            }
        }
        catch (Exception)
        {
            // A file that can't be read a second time has no previews; the bubble still shows the time.
        }
        finally
        {
            Free();
        }
    }

    private void Open()
    {
        AVFormatContext* format = null;
        FfmpegLibrary.Check(FfmpegIo.Open(&format, _path, null), "Opening the file");
        _format = format;
        FfmpegLibrary.Check(ffmpeg.avformat_find_stream_info(format, null), "Reading stream info");

        AVCodec* decoder = null;
        _stream = ffmpeg.av_find_best_stream(format, AVMediaType.AVMEDIA_TYPE_VIDEO, -1, -1, &decoder, 0);
        FfmpegLibrary.Check(_stream, "Finding a video stream");
        var stream = format->streams[_stream];
        _timeBase = stream->time_base;
        for (var i = 0; i < format->nb_streams; i++)
            if (i != _stream)
                format->streams[i]->discard = AVDiscard.AVDISCARD_ALL;

        _codec = ffmpeg.avcodec_alloc_context3(decoder);
        FfmpegLibrary.Check(ffmpeg.avcodec_parameters_to_context(_codec, stream->codecpar), "Configuring the decoder");
        _codec->thread_count = 2; // leaves the other cores to the picture that is playing
        _codec->skip_loop_filter = AVDiscard.AVDISCARD_ALL; // not seen at this size
        FfmpegLibrary.Check(ffmpeg.avcodec_open2(_codec, decoder, null), "Opening the decoder");
        _packet = ffmpeg.av_packet_alloc();
        _frame = ffmpeg.av_frame_alloc();
    }

    /// <summary>Decodes from the key picture before the place: to the first picture, or (exact) on to the place itself.</summary>
    private void Make(long bucket, int version, bool exact)
    {
        var target = PlaceOf(bucket);
        var timestamp = (long)(target.TotalSeconds / ffmpeg.av_q2d(_timeBase));
        ffmpeg.av_seek_frame(_format, _stream, timestamp, ffmpeg.AVSEEK_FLAG_BACKWARD);
        ffmpeg.avcodec_flush_buffers(_codec);
        _codec->skip_frame = AVDiscard.AVDISCARD_DEFAULT;

        var started = Environment.TickCount64;
        var flushing = false;

        while (!_stop)
        {
            if (exact && (_version != version || Environment.TickCount64 - started > ExactLimit.TotalMilliseconds))
                return;

            var received = ffmpeg.avcodec_receive_frame(_codec, _frame);

            if (received == 0)
            {
                var pts = _frame->best_effort_timestamp;
                var time = pts == ffmpeg.AV_NOPTS_VALUE ? target : TimeSpan.FromSeconds(pts * ffmpeg.av_q2d(_timeBase));

                if (!exact || time >= target - TimeSpan.FromMilliseconds(40))
                {
                    Store(bucket, Convert(time), exact);
                    ffmpeg.av_frame_unref(_frame);

                    return;
                }

                ffmpeg.av_frame_unref(_frame);

                continue;
            }

            if (received != FfmpegLibrary.EAGAIN || flushing)
                return;

            if (ffmpeg.av_read_frame(_format, _packet) < 0)
            {
                flushing = true;
                ffmpeg.avcodec_send_packet(_codec, null);

                continue;
            }

            if (_packet->stream_index == _stream)
                ffmpeg.avcodec_send_packet(_codec, _packet);
            ffmpeg.av_packet_unref(_packet);
        }
    }

    private VideoFrame Convert(TimeSpan time)
    {
        // The picture's shape as it is shown: some files have pixels that are not square.
        var aspect = _frame->sample_aspect_ratio;
        var pixel = aspect.num > 0 && aspect.den > 0 ? (double)aspect.num / aspect.den : 1;
        var width = PictureWidth;
        var height = Math.Clamp((int)Math.Round(width * _frame->height / (_frame->width * pixel)), 16, 512);

        if (_bgra is null)
            _bgra = ffmpeg.av_frame_alloc();

        if (_bgra->width != width || _bgra->height != height || _bgra->data[0] is null)
        {
            ffmpeg.av_frame_unref(_bgra);
            _bgra->format = (int)AVPixelFormat.AV_PIX_FMT_BGRA;
            _bgra->width = width;
            _bgra->height = height;
            FfmpegLibrary.Check(ffmpeg.av_frame_get_buffer(_bgra, 64), "Allocating a preview picture");
        }

        if (_sws is null)
        {
            _sws = ffmpeg.sws_alloc_context();
            ffmpeg.av_opt_set_int(_sws, "sws_flags", 0x2 /* SWS_BILINEAR */, 0);
        }

        FfmpegLibrary.Check(ffmpeg.sws_scale_frame(_sws, _bgra, _frame), "Converting the preview picture");

        var rowBytes = width * 4;
        var pixels = new byte[rowBytes * height];

        fixed (byte* destination = pixels)
        {
            for (var y = 0; y < height; y++)
                Buffer.MemoryCopy(_bgra->data[0] + (long)y * _bgra->linesize[0], destination + (long)y * rowBytes,
                    rowBytes, rowBytes);
        }

        return new VideoFrame(width, height, pixels, ++_sequence) { Time = time };
    }

    private void Store(long bucket, VideoFrame picture, bool exact)
    {
        lock (_gate)
        {
            if (!_cache.ContainsKey(bucket))
            {
                _cacheOrder.Enqueue(bucket);
                while (_cacheOrder.Count > CacheLimit)
                    _cache.Remove(_cacheOrder.Dequeue());
            }

            _cache[bucket] = (picture, exact);
            if (bucket == _wanted)
                _latest = picture;
        }
    }

    private void Free()
    {
        var sws = _sws;
        ffmpeg.sws_free_context(&sws);
        _sws = null;
        var bgra = _bgra;
        ffmpeg.av_frame_free(&bgra);
        _bgra = null;
        var frame = _frame;
        ffmpeg.av_frame_free(&frame);
        _frame = null;
        var packet = _packet;
        ffmpeg.av_packet_free(&packet);
        _packet = null;
        var codec = _codec;
        ffmpeg.avcodec_free_context(&codec);
        _codec = null;
        var format = _format;
        if (format is not null)
            FfmpegIo.Close(&format);
        _format = null;
    }

}