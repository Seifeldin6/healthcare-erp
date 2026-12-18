using System.Globalization;
using System.Text.Json;

namespace Erp.MediaWorker.Processing;

public sealed record MediaProbeResult(double? DurationSeconds, string FormatName, bool HasVideo, bool HasAudio, int? Width, int? Height);

public interface IMediaTools
{
    // Null when ffprobe cannot read the file as media.
    Task<MediaProbeResult?> ProbeAsync(string path, CancellationToken ct);

    // Copies the streams into a new container without global or stream metadata (GPS position, device, dates).
    Task<bool> RemuxWithoutMetadataAsync(string input, string output, string muxer, bool audioOnly, CancellationToken ct);

    Task<bool> ExtractFrameAsync(string input, string outputJpeg, CancellationToken ct);
}

public sealed class FfmpegMediaTools : IMediaTools
{
    private readonly string _ffprobe;
    private readonly string _ffmpeg;
    private readonly TimeSpan _timeout;

    public FfmpegMediaTools(string ffprobe, string ffmpeg, TimeSpan timeout)
    {
        _ffprobe = ffprobe;
        _ffmpeg = ffmpeg;
        _timeout = timeout;
    }

    public async Task<MediaProbeResult?> ProbeAsync(string path, CancellationToken ct)
    {
        var result = await ExternalTool.RunAsync(_ffprobe, ["-v", "error", "-print_format", "json", "-show_format", "-show_streams", path], _timeout, ct);
        if (result.ExitCode != 0 || string.IsNullOrWhiteSpace(result.StandardOutput))
            return null;

        try
        {
            using var document = JsonDocument.Parse(result.StandardOutput);
            var root = document.RootElement;
            if (!root.TryGetProperty("format", out var format))
                return null;

            double? duration = format.TryGetProperty("duration", out var durationText) &&
                               double.TryParse(durationText.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                ? parsed
                : null;
            var formatName = format.TryGetProperty("format_name", out var name) ? name.GetString() ?? string.Empty : string.Empty;

            bool hasVideo = false, hasAudio = false;
            int? width = null, height = null;
            if (root.TryGetProperty("streams", out var streams))
            {
                foreach (var stream in streams.EnumerateArray())
                {
                    var type = stream.TryGetProperty("codec_type", out var codecType) ? codecType.GetString() : null;
                    // Cover art in audio files is an attached picture, not a video track.
                    var attachedPicture = stream.TryGetProperty("disposition", out var disposition) &&
                                          disposition.TryGetProperty("attached_pic", out var pic) && pic.GetInt32() == 1;
                    if (type == "video" && !attachedPicture)
                    {
                        hasVideo = true;
                        width ??= stream.TryGetProperty("width", out var w) ? w.GetInt32() : null;
                        height ??= stream.TryGetProperty("height", out var h) ? h.GetInt32() : null;
                    }
                    else if (type == "audio")
                    {
                        hasAudio = true;
                    }
                }
            }

            return new MediaProbeResult(duration, formatName, hasVideo, hasAudio, width, height);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task<bool> RemuxWithoutMetadataAsync(string input, string output, string muxer, bool audioOnly, CancellationToken ct)
    {
        List<string> arguments = ["-v", "error", "-y", "-i", input];
        arguments.AddRange(audioOnly
            ? ["-vn", "-map", "0:a:0"]
            : ["-map", "0:v:0", "-map", "0:a?"]);
        arguments.AddRange(["-map_metadata", "-1", "-map_chapters", "-1", "-c", "copy", "-fflags", "+bitexact"]);
        if (muxer is "mp4" or "mov")
            arguments.AddRange(["-movflags", "+faststart"]);
        arguments.AddRange(["-f", muxer, output]);

        var result = await ExternalTool.RunAsync(_ffmpeg, arguments, _timeout, ct);
        return result.ExitCode == 0 && File.Exists(output) && new FileInfo(output).Length > 0;
    }

    public async Task<bool> ExtractFrameAsync(string input, string outputJpeg, CancellationToken ct)
    {
        var result = await ExternalTool.RunAsync(_ffmpeg, ["-v", "error", "-y", "-ss", "0", "-i", input, "-frames:v", "1", "-f", "image2", outputJpeg], _timeout, ct);
        return result.ExitCode == 0 && File.Exists(outputJpeg) && new FileInfo(outputJpeg).Length > 0;
    }
}

public interface IHeicConverter
{
    Task<bool> ConvertToJpegAsync(string input, string outputJpeg, CancellationToken ct);
}

// libheif's heif-convert (with the libde265 decoder) turns iPhone HEIC photos into JPEG; orientation is applied by the tool.
public sealed class HeifConvertConverter : IHeicConverter
{
    private readonly string _tool;
    private readonly TimeSpan _timeout;

    public HeifConvertConverter(string tool, TimeSpan timeout)
    {
        _tool = tool;
        _timeout = timeout;
    }

    public async Task<bool> ConvertToJpegAsync(string input, string outputJpeg, CancellationToken ct)
    {
        var result = await ExternalTool.RunAsync(_tool, ["-q", "92", input, outputJpeg], _timeout, ct);
        return result.ExitCode == 0 && File.Exists(outputJpeg) && new FileInfo(outputJpeg).Length > 0;
    }
}

public interface IPdfPreviewer
{
    Task<bool> RenderFirstPageAsync(string pdf, string outputJpeg, int maxPixels, CancellationToken ct);
}

public sealed class PdftoppmPreviewer : IPdfPreviewer
{
    private readonly string _tool;
    private readonly TimeSpan _timeout;

    public PdftoppmPreviewer(string tool, TimeSpan timeout)
    {
        _tool = tool;
        _timeout = timeout;
    }

    public async Task<bool> RenderFirstPageAsync(string pdf, string outputJpeg, int maxPixels, CancellationToken ct)
    {
        var prefix = Path.Combine(Path.GetDirectoryName(outputJpeg)!, Path.GetFileNameWithoutExtension(outputJpeg));
        var result = await ExternalTool.RunAsync(
            _tool,
            ["-f", "1", "-l", "1", "-singlefile", "-jpeg", "-scale-to", maxPixels.ToString(CultureInfo.InvariantCulture), pdf, prefix],
            _timeout,
            ct);
        return result.ExitCode == 0 && File.Exists(outputJpeg) && new FileInfo(outputJpeg).Length > 0;
    }
}
