// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Nama
// 
// > FileName: FfmpegMediaDetails.cs
// 
// ====================================================

using System.Globalization;
using System.Runtime.InteropServices;
using FFmpeg.AutoGen;
using Pardeh.Core.Playback;
using Pardeh.Ffmpeg;

namespace Pardeh.Nama;

/// <summary>What a file's streams are, for the "Media information" panel.</summary>
internal static unsafe class FfmpegMediaDetails
{

    public static IReadOnlyList<MediaDetail> Read(string path)
    {
        var details = new List<MediaDetail>();
        AVFormatContext* format = null;

        if (FfmpegIo.Open(&format, path, null) < 0)
            return details;

        try
        {
            if (ffmpeg.avformat_find_stream_info(format, null) < 0)
                return details;
            AVCodec* ignored = null;
            var video = ffmpeg.av_find_best_stream(format, AVMediaType.AVMEDIA_TYPE_VIDEO, -1, -1, &ignored, 0);
            if (video >= 0 && (format->streams[video]->disposition & ffmpeg.AV_DISPOSITION_ATTACHED_PIC) == 0)
                AddVideo(details, format->streams[video]);

            var audio = 0;
            var subtitles = 0;

            for (var i = 0; i < (int)format->nb_streams; i++)
            {
                var parameters = format->streams[i]->codecpar;
                if (parameters->codec_type == AVMediaType.AVMEDIA_TYPE_SUBTITLE)
                    subtitles++;

                if (parameters->codec_type != AVMediaType.AVMEDIA_TYPE_AUDIO)
                    continue;
                audio++;
                if (audio <= 4)
                    details.Add(new MediaDetail(string.Create(CultureInfo.InvariantCulture, $"Audio {audio}"),
                        AudioText(format->streams[i])));
            }

            if (audio > 4)
                details.Add(new MediaDetail("More audio",
                    string.Create(CultureInfo.InvariantCulture, $"{audio - 4} more tracks")));
            if (subtitles > 0)
                details.Add(new MediaDetail("Subtitle tracks", subtitles.ToString(CultureInfo.InvariantCulture)));

            if (Marshal.PtrToStringUTF8((IntPtr)format->iformat->name) is { Length: > 0 } container)
                details.Add(new MediaDetail("Container", ContainerName(container)));
            if (format->bit_rate > 0)
                details.Add(new MediaDetail("Overall bit rate", BitRate(format->bit_rate)));
        }
        finally
        {
            FfmpegIo.Close(&format);
        }

        return details;
    }

    private static void AddVideo(List<MediaDetail> details, AVStream* stream)
    {
        var parameters = stream->codecpar;
        var codec = CodecName(parameters);
        var pixels = ffmpeg.av_pix_fmt_desc_get((AVPixelFormat)parameters->format);

        if (pixels is not null)
        {
            var depth = pixels->comp[0].depth;
            codec += string.Create(CultureInfo.InvariantCulture, $", {depth}-bit");
        }

        details.Add(new MediaDetail("Video", codec));
        details.Add(new MediaDetail("Picture size",
            string.Create(CultureInfo.InvariantCulture, $"{parameters->width} × {parameters->height}")));
        var rate = stream->avg_frame_rate.num > 0 ? stream->avg_frame_rate : stream->r_frame_rate;
        if (rate.num > 0 && rate.den > 0)
            details.Add(new MediaDetail("Frame rate",
                string.Create(CultureInfo.InvariantCulture, $"{(double)rate.num / rate.den:0.###} fps")));
        if (parameters->color_trc is AVColorTransferCharacteristic.AVCOL_TRC_SMPTE2084
            or AVColorTransferCharacteristic.AVCOL_TRC_ARIB_STD_B67)
            details.Add(new MediaDetail("Dynamic range", "HDR"));
        if (parameters->bit_rate > 0)
            details.Add(new MediaDetail("Video bit rate", BitRate(parameters->bit_rate)));
    }

    private static string AudioText(AVStream* stream)
    {
        var parameters = stream->codecpar;
        var parts = new List<string> { CodecName(parameters) };
        var channels = parameters->ch_layout.nb_channels;
        if (channels > 0)
            parts.Add(channels switch
            {
                1 => "mono", 2 => "stereo", 6 => "5.1", 8 => "7.1",
                _ => string.Create(CultureInfo.InvariantCulture, $"{channels} channels")
            });
        if (parameters->sample_rate > 0)
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{parameters->sample_rate / 1000.0:0.#} kHz"));
        var entry = ffmpeg.av_dict_get(stream->metadata, "language", null, 0);
        if (entry is not null && Marshal.PtrToStringUTF8((IntPtr)entry->value) is { Length: > 0 } language &&
            language != "und")
            parts.Add(FfmpegMetadata.LanguageName(language));

        return string.Join(", ", parts);
    }

    private static string CodecName(AVCodecParameters* parameters)
    {
        var name = ffmpeg.avcodec_get_name(parameters->codec_id);

        return name switch
        {
            "h264" => "H.264",
            "hevc" => "HEVC (H.265)",
            "av1" => "AV1",
            "vp9" => "VP9",
            "mpeg4" => "MPEG-4",
            "mpeg2video" => "MPEG-2",
            "aac" => "AAC",
            "ac3" => "Dolby Digital (AC-3)",
            "eac3" => "Dolby Digital Plus (E-AC-3)",
            "dts" => "DTS",
            "truehd" => "Dolby TrueHD",
            "mp3" => "MP3",
            "flac" => "FLAC",
            "opus" => "Opus",
            "vorbis" => "Vorbis",
            _ => name.ToUpperInvariant()
        };
    }

    private static string ContainerName(string name)
    {
        return name switch
        {
            "matroska,webm" => "Matroska / WebM",
            "mov,mp4,m4a,3gp,3g2,mj2" => "MP4 / QuickTime",
            "avi" => "AVI",
            "mpegts" => "MPEG-TS",
            _ => name
        };
    }

    private static string BitRate(long bitsPerSecond)
    {
        return bitsPerSecond >= 1_000_000
            ? string.Create(CultureInfo.InvariantCulture, $"{bitsPerSecond / 1_000_000.0:0.0} Mbit/s")
            : string.Create(CultureInfo.InvariantCulture, $"{bitsPerSecond / 1000.0:0} kbit/s");
    }

}