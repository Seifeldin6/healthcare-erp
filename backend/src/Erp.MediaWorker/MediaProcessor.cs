using System.Security.Cryptography;
using Erp.MediaWorker.Processing;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Media;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Media;
using Erp.SharedKernel.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Erp.MediaWorker;

// Processes one claimed file: download from quarantine, check the real signature and size, scan for malware, clean the
// content (re-encode images without metadata, convert HEIC, remux video and audio without metadata, check durations),
// build thumbnails and previews, write the clean objects under files/, then mark the file Ready or Rejected. A
// transient failure (storage, scanner or tool unavailable) puts the file back in the queue with a growing delay.
public sealed class MediaProcessor
{
    private readonly CoreDbContext _db;
    private readonly IFileStorageService _storage;
    private readonly IMalwareScanner _scanner;
    private readonly IMediaTools _mediaTools;
    private readonly IImageProcessor _images;
    private readonly IHeicConverter _heic;
    private readonly IPdfPreviewer _pdf;
    private readonly MediaOptions _limits;
    private readonly MediaWorkerOptions _options;
    private readonly ILogger<MediaProcessor> _logger;

    public MediaProcessor(
        CoreDbContext db,
        IFileStorageService storage,
        IMalwareScanner scanner,
        IMediaTools mediaTools,
        IImageProcessor images,
        IHeicConverter heic,
        IPdfPreviewer pdf,
        IOptions<MediaOptions> limits,
        IOptions<MediaWorkerOptions> options,
        ILogger<MediaProcessor> logger)
    {
        _db = db;
        _storage = storage;
        _scanner = scanner;
        _mediaTools = mediaTools;
        _images = images;
        _heic = heic;
        _pdf = pdf;
        _limits = limits.Value;
        _options = options.Value;
        _logger = logger;
    }

    private sealed record CleanOutput(string Path, string ContentType, string Extension, string? ThumbnailPath, string? PreviewPath, int? DurationSeconds, int? Width, int? Height);

    private sealed record Outcome(CleanOutput? Clean, string? RejectionCode, string? Reason)
    {
        public static Outcome Reject(string code, string reason) => new(null, code, reason);
    }

    public async Task<MediaFileStatus?> ProcessAsync(Guid fileId, CancellationToken ct)
    {
        var file = await _db.StoredFiles.FirstOrDefaultAsync(f => f.Id == fileId, ct);
        if (file is null || file.Status != MediaFileStatus.Processing)
            return file?.Status;

        // A job whose lease kept expiring (worker crash, out of memory) stops being retried.
        if (file.Attempts > _options.MaxAttempts)
        {
            file.RecordTransientFailure("Processing did not finish within the lease.", _options.MaxAttempts, TimeSpan.Zero, DateTimeOffset.UtcNow);
            await CompleteAsync(file, ct);
            return file.Status;
        }

        var type = MediaTypeCatalog.Find(file.DeclaredContentType);
        var tempRoot = string.IsNullOrWhiteSpace(_options.TempPath) ? Path.Combine(Path.GetTempPath(), "erp-media-worker") : _options.TempPath;
        var workDirectory = Path.Combine(tempRoot, file.Id.ToString("N"));
        Directory.CreateDirectory(workDirectory);

        try
        {
            Outcome outcome;
            if (type is null)
            {
                outcome = Outcome.Reject(MediaRejectionCodes.InvalidFileType, $"Unknown declared type {file.DeclaredContentType}.");
            }
            else
            {
                var input = Path.Combine(workDirectory, "input");
                var downloaded = await DownloadAsync(file, input, ct);
                outcome = downloaded ?? await ProcessContentAsync(file, type, input, workDirectory, ct);
            }

            if (outcome.Clean is null)
            {
                file.Reject(outcome.RejectionCode!, outcome.Reason, DateTimeOffset.UtcNow);
                _logger.LogInformation("File {FileId} rejected: {Code}.", file.Id, outcome.RejectionCode);
            }
            else
            {
                await StoreCleanAsync(file, outcome.Clean, ct);
            }

            await TryDeleteQuarantineAsync(file);
            await CompleteAsync(file, ct);
        }
        catch (Exception ex) when (ex is StorageUnavailableException or MalwareScannerUnavailableException or ToolMissingException or TimeoutException)
        {
            _logger.LogWarning(ex, "Processing of file {FileId} failed transiently (attempt {Attempt}).", file.Id, file.Attempts);
            file.RecordTransientFailure(ex.Message, _options.MaxAttempts, _options.RetryDelay(file.Attempts), DateTimeOffset.UtcNow);
            await CompleteAsync(file, ct);
        }
        finally
        {
            try
            {
                Directory.Delete(workDirectory, recursive: true);
            }
            catch (IOException ex)
            {
                _logger.LogWarning(ex, "Work directory {Directory} could not be removed.", workDirectory);
            }
        }

        return file.Status;
    }

    private async Task<Outcome?> DownloadAsync(StoredFile file, string target, CancellationToken ct)
    {
        // The size measured at confirm is what the quota counted; an object replaced afterwards with another size (the
        // upload link stays valid for a while) is rejected instead of being stored past the quota.
        var confirmedBytes = file.SizeBytes ?? file.DeclaredSizeBytes;
        var maxBytes = Math.Min(_limits.MaxBytes(file.Kind), confirmedBytes);
        await using var source = await _storage.OpenReadAsync(file.QuarantineKey, ct);
        if (source is null)
            return Outcome.Reject(MediaRejectionCodes.UploadNotReceived, "The quarantined object is missing.");

        await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, ct)) > 0)
        {
            total += read;
            if (total > maxBytes)
                return Outcome.Reject(MediaRejectionCodes.FileTooLarge, $"The object is larger than {maxBytes} bytes.");
            await output.WriteAsync(buffer.AsMemory(0, read), ct);
        }

        if (total == 0)
            return Outcome.Reject(MediaRejectionCodes.UploadNotReceived, "The quarantined object is empty.");
        return total < confirmedBytes
            ? Outcome.Reject(MediaRejectionCodes.UploadNotReceived, $"The object has {total} bytes, but {confirmedBytes} bytes were confirmed.")
            : null;
    }

    private async Task<Outcome> ProcessContentAsync(StoredFile file, MediaTypeInfo type, string input, string work, CancellationToken ct)
    {
        var header = new byte[FileSignatures.HeaderLength];
        int headerLength;
        await using (var stream = File.OpenRead(input))
            headerLength = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, ct);
        if (!FileSignatures.Matches(type.ContentType, header.AsSpan(0, headerLength)))
            return Outcome.Reject(MediaRejectionCodes.InvalidFileType, "The content does not match the declared type.");

        var scan = await _scanner.ScanAsync(input, ct);
        if (scan.IsInfected)
            return Outcome.Reject(MediaRejectionCodes.MalwareDetected, $"Malware signature: {scan.Signature}.");

        return type.Kind switch
        {
            MediaKind.Image => await CleanImageAsync(type, input, work, ct),
            MediaKind.Video => await CleanVideoAsync(type, input, work, ct),
            MediaKind.VoiceNote => await CleanVoiceNoteAsync(type, input, work, ct),
            _ => await CleanPdfAsync(input, work, ct)
        };
    }

    private async Task<Outcome> CleanImageAsync(MediaTypeInfo type, string input, string work, CancellationToken ct)
    {
        var source = input;
        if (type.IsHeic)
        {
            // Owner decision: HEIC is refused unless Media:HeicEnabled is switched on (also for files queued earlier).
            if (!_limits.HeicEnabled)
                return Outcome.Reject(MediaRejectionCodes.InvalidFileType, "HEIC images are not accepted (Media:HeicEnabled is false).");

            source = Path.Combine(work, "converted.jpg");
            if (!await _heic.ConvertToJpegAsync(input, source, ct))
                return Outcome.Reject(MediaRejectionCodes.Unreadable, "The HEIC image could not be converted.");
        }

        var contentType = MediaTypeCatalog.CleanContentType(type);
        var extension = MediaTypeCatalog.CleanExtension(type);
        var clean = Path.Combine(work, "clean" + extension);
        var result = _images.Sanitize(source, clean, contentType, _options.MaxImageMegapixels);
        if (result is null)
            return Outcome.Reject(MediaRejectionCodes.Unreadable, "The image could not be decoded or is too large.");

        var thumbnail = Path.Combine(work, "thumbnail.jpg");
        var hasThumbnail = TryThumbnail(clean, thumbnail);
        return new Outcome(new CleanOutput(clean, contentType, extension, hasThumbnail ? thumbnail : null, null, null, result.Width, result.Height), null, null);
    }

    private async Task<Outcome> CleanVideoAsync(MediaTypeInfo type, string input, string work, CancellationToken ct)
    {
        var probe = await _mediaTools.ProbeAsync(input, ct);
        if (probe is null || !probe.HasVideo || probe.DurationSeconds is null)
            return Outcome.Reject(MediaRejectionCodes.Unreadable, "The video could not be read.");
        if (probe.DurationSeconds.Value > _limits.VideoMaxSeconds + 0.5)
            return Outcome.Reject(MediaRejectionCodes.DurationTooLong, $"The video is {probe.DurationSeconds.Value:0.#} seconds long.");

        var extension = MediaTypeCatalog.CleanExtension(type);
        var clean = Path.Combine(work, "clean" + extension);
        if (!await _mediaTools.RemuxWithoutMetadataAsync(input, clean, type.ContentType == "video/quicktime" ? "mov" : "mp4", audioOnly: false, ct))
            return Outcome.Reject(MediaRejectionCodes.Unreadable, "The video streams could not be copied into a clean container.");

        // The poster frame is a convenience; a video without one is still delivered.
        string? thumbnail = null;
        var frame = Path.Combine(work, "frame.jpg");
        if (await _mediaTools.ExtractFrameAsync(clean, frame, ct))
        {
            var candidate = Path.Combine(work, "thumbnail.jpg");
            if (TryThumbnail(frame, candidate))
                thumbnail = candidate;
        }

        return new Outcome(new CleanOutput(clean, type.ContentType, extension, thumbnail, null, (int)Math.Ceiling(probe.DurationSeconds.Value), probe.Width, probe.Height), null, null);
    }

    private async Task<Outcome> CleanVoiceNoteAsync(MediaTypeInfo type, string input, string work, CancellationToken ct)
    {
        var probe = await _mediaTools.ProbeAsync(input, ct);
        if (probe is null || !probe.HasAudio || probe.HasVideo || probe.DurationSeconds is null)
            return Outcome.Reject(MediaRejectionCodes.Unreadable, "The voice note could not be read as audio.");
        if (probe.DurationSeconds.Value > _limits.VoiceNoteMaxSeconds + 0.5)
            return Outcome.Reject(MediaRejectionCodes.DurationTooLong, $"The voice note is {probe.DurationSeconds.Value:0.#} seconds long.");

        var muxer = type.ContentType switch
        {
            "audio/aac" => "adts",
            "audio/mpeg" => "mp3",
            "audio/ogg" => "ogg",
            "audio/webm" => "webm",
            _ => "mp4"
        };
        var extension = MediaTypeCatalog.CleanExtension(type);
        var clean = Path.Combine(work, "clean" + extension);
        if (!await _mediaTools.RemuxWithoutMetadataAsync(input, clean, muxer, audioOnly: true, ct))
            return Outcome.Reject(MediaRejectionCodes.Unreadable, "The audio stream could not be copied into a clean container.");

        return new Outcome(new CleanOutput(clean, type.ContentType, extension, null, null, (int)Math.Ceiling(probe.DurationSeconds.Value), null, null), null, null);
    }

    private async Task<Outcome> CleanPdfAsync(string input, string work, CancellationToken ct)
    {
        // The first page preview is best effort; a PDF that cannot be rendered is still delivered after the scan.
        string? preview = null, thumbnail = null;
        var previewPath = Path.Combine(work, "preview.jpg");
        try
        {
            if (await _pdf.RenderFirstPageAsync(input, previewPath, _options.PreviewMaxPixels, ct))
            {
                preview = previewPath;
                var thumbnailPath = Path.Combine(work, "thumbnail.jpg");
                if (TryThumbnail(previewPath, thumbnailPath))
                    thumbnail = thumbnailPath;
            }
        }
        catch (Exception ex) when (ex is ToolMissingException or TimeoutException)
        {
            _logger.LogWarning(ex, "PDF preview skipped.");
        }

        return new Outcome(new CleanOutput(input, "application/pdf", ".pdf", thumbnail, preview, null, null, null), null, null);
    }

    private bool TryThumbnail(string source, string target)
    {
        try
        {
            return _images.CreateThumbnail(source, target, _options.ThumbnailMaxPixels);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Thumbnail could not be created.");
            return false;
        }
    }

    private async Task StoreCleanAsync(StoredFile file, CleanOutput clean, CancellationToken ct)
    {
        var objectKey = StorageKeys.Original(file.PartitionKind, file.PartitionId, file.Id, clean.Extension);
        string sha256;
        long size;
        await using (var stream = File.OpenRead(clean.Path))
        {
            size = stream.Length;
            sha256 = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct));
            stream.Position = 0;
            await _storage.WriteAsync(objectKey, stream, clean.ContentType, ct);
        }

        string? thumbnailKey = null, previewKey = null;
        if (clean.ThumbnailPath is not null)
        {
            thumbnailKey = StorageKeys.Thumbnail(file.PartitionKind, file.PartitionId, file.Id);
            await using var stream = File.OpenRead(clean.ThumbnailPath);
            await _storage.WriteAsync(thumbnailKey, stream, "image/jpeg", ct);
        }

        if (clean.PreviewPath is not null)
        {
            previewKey = StorageKeys.Preview(file.PartitionKind, file.PartitionId, file.Id);
            await using var stream = File.OpenRead(clean.PreviewPath);
            await _storage.WriteAsync(previewKey, stream, "image/jpeg", ct);
        }

        file.MarkReady(objectKey, clean.ContentType, size, sha256, thumbnailKey, previewKey, clean.DurationSeconds, clean.Width, clean.Height, DateTimeOffset.UtcNow);
    }

    private async Task CompleteAsync(StoredFile file, CancellationToken ct)
    {
        if (file.Status is MediaFileStatus.Ready or MediaFileStatus.Rejected or MediaFileStatus.Failed)
        {
            _db.AddIntegrationEvent(new StoredFileProcessedIntegrationEvent(
                file.Id, file.ScopeType, file.ScopeId, file.Status.ToString(), file.RejectionCode, DateTimeOffset.UtcNow));
        }

        await _db.SaveChangesAsync(ct);
    }

    private async Task TryDeleteQuarantineAsync(StoredFile file)
    {
        try
        {
            await _storage.DeleteAsync(file.QuarantineKey, CancellationToken.None);
        }
        catch (StorageUnavailableException ex)
        {
            _logger.LogWarning(ex, "Quarantined object of file {FileId} was not deleted; the quarantine lifecycle rule removes it.", file.Id);
        }
    }
}
