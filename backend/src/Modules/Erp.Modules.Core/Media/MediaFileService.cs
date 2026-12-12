using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Media;
using Erp.SharedKernel.Pagination;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Media;

public sealed class MediaFileService : IMediaFileService
{
    // Advisory lock namespace for per-partition quota and rate checks ("MEDI").
    private const int PartitionLockNamespace = 0x4D454449;

    internal static readonly MediaFileStatus[] QuotaStatuses =
        [MediaFileStatus.PendingUpload, MediaFileStatus.Queued, MediaFileStatus.Processing, MediaFileStatus.Ready, MediaFileStatus.Failed];

    private readonly CoreDbContext _db;
    private readonly IFileStorageService _storage;
    private readonly MediaOptions _options;
    private readonly ITenantPlanLimitsReader _limits;
    private readonly ILogger<MediaFileService> _logger;

    public MediaFileService(
        CoreDbContext db,
        IFileStorageService storage,
        IOptions<MediaOptions> options,
        ITenantPlanLimitsReader limits,
        ILogger<MediaFileService> logger)
    {
        _db = db;
        _storage = storage;
        _options = options.Value;
        _limits = limits;
        _logger = logger;
    }

    public async Task<MediaResult<MediaUploadTicket>> RequestUploadAsync(MediaUploadRequest request, CancellationToken ct)
    {
        var type = MediaTypeCatalog.Find(request.ContentType);
        if (type is null ||
            (type.Kind == MediaKind.VoiceNote && !_options.VoiceNotesEnabled) ||
            (type.IsHeic && !_options.HeicEnabled))
        {
            return Fail<MediaUploadTicket>(InvalidType());
        }

        var fileName = SanitizeFileName(request.FileName);
        if (fileName is null || !type.Extensions.Contains(Path.GetExtension(fileName), StringComparer.OrdinalIgnoreCase))
            return Fail<MediaUploadTicket>(InvalidType());

        var maxBytes = _options.MaxBytes(type.Kind);
        if (request.SizeBytes > maxBytes)
            return Fail<MediaUploadTicket>(new MediaError("FILE_TOO_LARGE", StatusCodes.Status400BadRequest, $"{type.Kind} files can be at most {maxBytes / (1024 * 1024)} MB."));

        var maxSeconds = _options.MaxSeconds(type.Kind);
        if (maxSeconds.HasValue && request.DurationSeconds > maxSeconds.Value)
            return Fail<MediaUploadTicket>(DurationTooLong(type.Kind, maxSeconds.Value));

        var now = DateTimeOffset.UtcNow;
        var fileId = request.FileId ?? Guid.NewGuid();

        await using var transaction = await _db.Database.BeginTransactionAsync(ct);
        await LockPartitionAsync(request.Partition, ct);

        var limitError = await CheckLimitsAsync(fileId, request.Scope, request.Partition, request.UploadedByUserId, request.SizeBytes, request.ScopeQuotaBytes, now, ct);
        if (limitError is not null)
            return Fail<MediaUploadTicket>(limitError);

        var file = StoredFile.CreatePendingUpload(
            fileId,
            request.Partition,
            request.Scope,
            request.UploadedByUserId,
            type.Kind,
            fileName,
            type.ContentType,
            request.SizeBytes,
            request.DurationSeconds,
            StorageKeys.Quarantine(request.Partition.Kind, request.Partition.Id, fileId),
            now.AddMinutes(_options.UploadLinkMinutes));
        _db.StoredFiles.Add(file);
        await _db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        PresignedRequest link;
        try
        {
            link = await _storage.CreateUploadUrlAsync(file.QuarantineKey, type.ContentType, request.SizeBytes, TimeSpan.FromMinutes(_options.UploadLinkMinutes), ct);
        }
        catch (StorageUnavailableException ex)
        {
            _logger.LogWarning(ex, "Upload link for file {FileId} could not be signed.", file.Id);
            return Fail<MediaUploadTicket>(StorageUnavailable());
        }

        return MediaResult<MediaUploadTicket>.Ok(new MediaUploadTicket(file.Id, link.Url, link.Method, link.Headers, link.ExpiresAtUtc, request.SizeBytes, ToInfo(file), request.SizeBytes));
    }

    public async Task<MediaResult<MediaFileInfo>> ConfirmUploadAsync(MediaScope scope, Guid fileId, Guid userId, CancellationToken ct)
    {
        var file = await FindAsync(scope, fileId, tracked: true, ct);
        if (file is null)
            return Fail<MediaFileInfo>(FileNotFound());

        // Only the uploader holds the upload link, so only the uploader confirms it.
        if (file.UploadedByUserId != userId)
            return Fail<MediaFileInfo>(new MediaError("FORBIDDEN", StatusCodes.Status403Forbidden, "You do not have permission to perform this action."));

        if (file.Status == MediaFileStatus.Expired)
            return Fail<MediaFileInfo>(UploadExpired());
        if (file.Status != MediaFileStatus.PendingUpload)
            return MediaResult<MediaFileInfo>.Ok(ToInfo(file));

        var now = DateTimeOffset.UtcNow;
        if (!file.IsConfirmable(now, TimeSpan.FromMinutes(_options.ConfirmWindowMinutes)))
        {
            file.Expire(now);
            await _db.SaveChangesAsync(ct);
            return Fail<MediaFileInfo>(UploadExpired());
        }

        StoredObjectInfo? uploaded;
        try
        {
            uploaded = await _storage.GetInfoAsync(file.QuarantineKey, ct);
        }
        catch (StorageUnavailableException ex)
        {
            _logger.LogWarning(ex, "Upload of file {FileId} could not be checked.", file.Id);
            return Fail<MediaFileInfo>(StorageUnavailable());
        }

        if (uploaded is null || uploaded.SizeBytes == 0)
            return Fail<MediaFileInfo>(new MediaError("UPLOAD_NOT_RECEIVED", StatusCodes.Status409Conflict, "The file has not been uploaded yet. Upload it with the signed link, then confirm."));

        // The declared size reserved the quota; a larger object is refused and removed from quarantine.
        if (uploaded.SizeBytes > file.DeclaredSizeBytes || uploaded.SizeBytes > _options.MaxBytes(file.Kind))
        {
            file.Reject(MediaRejectionCodes.FileTooLarge, $"Uploaded {uploaded.SizeBytes} bytes, declared {file.DeclaredSizeBytes}.", now);
            await _db.SaveChangesAsync(ct);
            await TryDeleteAsync(file.QuarantineKey);
            return Fail<MediaFileInfo>(new MediaError("FILE_TOO_LARGE", StatusCodes.Status400BadRequest, "The uploaded file is larger than declared or allowed."));
        }

        file.ConfirmUploaded(uploaded.SizeBytes, now);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A concurrent confirm won; report the stored state.
            _db.ChangeTracker.Clear();
            var current = await FindAsync(scope, fileId, tracked: false, ct);
            return current is null ? Fail<MediaFileInfo>(FileNotFound()) : MediaResult<MediaFileInfo>.Ok(ToInfo(current));
        }

        return MediaResult<MediaFileInfo>.Ok(ToInfo(file));
    }

    public async Task<MediaFileInfo?> GetAsync(MediaScope scope, Guid fileId, CancellationToken ct)
    {
        var file = await FindAsync(scope, fileId, tracked: false, ct);
        return file is null ? null : ToInfo(file);
    }

    public async Task<IReadOnlyDictionary<Guid, MediaFileInfo>> GetManyAsync(MediaScope scope, IReadOnlyCollection<Guid> fileIds, CancellationToken ct)
    {
        if (fileIds.Count == 0)
            return new Dictionary<Guid, MediaFileInfo>();

        var ids = fileIds.Distinct().ToArray();
        var files = await _db.StoredFiles.AsNoTracking()
            .Where(f => f.ScopeType == scope.Type && f.ScopeId == scope.Id && ids.Contains(f.Id))
            .ToListAsync(ct);
        return files.ToDictionary(f => f.Id, ToInfo);
    }

    public async Task<PagedResult<MediaFileInfo>> ListAsync(MediaScope scope, PagedRequest paging, CancellationToken ct)
    {
        var page = await _db.StoredFiles.AsNoTracking()
            .Where(f => f.ScopeType == scope.Type && f.ScopeId == scope.Id && f.Status != MediaFileStatus.Expired && f.Status != MediaFileStatus.PendingUpload)
            .OrderByDescending(f => f.CreatedAt)
            .ThenByDescending(f => f.Id)
            .ToPagedResultAsync(paging, ct);

        return PagedResult<MediaFileInfo>.Create(page.Items.Select(ToInfo).ToList(), page.TotalCount, page.PageNumber, page.PageSize);
    }

    public async Task<MediaResult<MediaFileLinks>> CreateLinksAsync(MediaScope scope, Guid fileId, CancellationToken ct)
    {
        var file = await FindAsync(scope, fileId, tracked: false, ct);
        if (file is null)
            return Fail<MediaFileLinks>(FileNotFound());
        if (file.Status != MediaFileStatus.Ready || file.ObjectKey is null)
            return Fail<MediaFileLinks>(NotReady());

        var lifetime = TimeSpan.FromMinutes(_options.DownloadLinkMinutes);
        try
        {
            // PDFs download as attachments; images, video and audio play inline (video and audio support range requests).
            var original = await _storage.CreateDownloadUrlAsync(file.ObjectKey, file.ContentType, CleanFileName(file), file.Kind != MediaKind.Pdf, lifetime, ct);
            var thumbnail = file.ThumbnailKey is null ? null : await _storage.CreateDownloadUrlAsync(file.ThumbnailKey, "image/jpeg", "thumbnail.jpg", true, lifetime, ct);
            var preview = file.PreviewKey is null ? null : await _storage.CreateDownloadUrlAsync(file.PreviewKey, "image/jpeg", "preview.jpg", true, lifetime, ct);
            return MediaResult<MediaFileLinks>.Ok(new MediaFileLinks(original.Url, thumbnail?.Url, preview?.Url, original.ExpiresAtUtc));
        }
        catch (StorageUnavailableException ex)
        {
            _logger.LogWarning(ex, "Download links for file {FileId} could not be signed.", file.Id);
            return Fail<MediaFileLinks>(StorageUnavailable());
        }
    }

    public async Task<MediaResult<MediaFileInfo>> CopyAsync(MediaScope sourceScope, Guid sourceFileId, MediaCopyTarget target, CancellationToken ct)
    {
        var result = await CopyManyAsync(sourceScope, sourceFileId, [target], ct);
        return result.Succeeded ? MediaResult<MediaFileInfo>.Ok(result.Value![0]) : Fail<MediaFileInfo>(result.Error!);
    }

    public async Task<MediaResult<IReadOnlyList<MediaFileInfo>>> CopyManyAsync(
        MediaScope sourceScope,
        Guid sourceFileId,
        IReadOnlyList<MediaCopyTarget> targets,
        CancellationToken ct)
    {
        var source = await FindAsync(sourceScope, sourceFileId, tracked: false, ct);
        if (source is null)
            return Fail<IReadOnlyList<MediaFileInfo>>(FileNotFound());
        if (source.Status != MediaFileStatus.Ready || source.ObjectKey is null)
            return Fail<IReadOnlyList<MediaFileInfo>>(NotReady());

        var now = DateTimeOffset.UtcNow;
        var size = source.SizeBytes ?? source.DeclaredSizeBytes;
        var extension = Path.GetExtension(source.ObjectKey);
        var plans = targets.Select(t =>
        {
            var fileId = t.FileId ?? Guid.NewGuid();
            var partition = t.Partition;
            return new CopyPlan(
                t,
                fileId,
                StorageKeys.Original(partition.Kind, partition.Id, fileId, extension),
                source.ThumbnailKey is null ? null : StorageKeys.Thumbnail(partition.Kind, partition.Id, fileId),
                source.PreviewKey is null ? null : StorageKeys.Preview(partition.Kind, partition.Id, fileId));
        }).ToList();
        if (plans.Select(p => p.FileId).Distinct().Count() != plans.Count)
            return Fail<IReadOnlyList<MediaFileInfo>>(new MediaError("DUPLICATE_RESOURCE", StatusCodes.Status409Conflict, "A file with this id already exists."));

        // Joins the caller's transaction when there is one, so a caller can add its own rows to the same commit.
        await using var transaction = _db.Database.CurrentTransaction is null ? await _db.Database.BeginTransactionAsync(ct) : null;

        // Partition locks are taken in one order, so two requests copying into the same partitions cannot deadlock.
        foreach (var lockKey in plans.Select(p => PartitionLockKey(p.Target.Partition)).Distinct().Order())
            await _db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({PartitionLockNamespace}, {lockKey})", ct);

        // Every target is checked before any object is copied, counting the earlier targets of this request as already
        // stored, so a refused target never leaves objects in storage and the request cannot slip past a rate limit.
        for (var i = 0; i < plans.Count; i++)
        {
            var target = plans[i].Target;
            var earlier = plans.Take(i).Select(p => p.Target).ToList();
            var pending = new PendingUsage(
                earlier.Count(t => t.Partition.Id == target.Partition.Id),
                earlier.Count(t => t.CopiedByUserId == target.CopiedByUserId),
                size * earlier.Count(t => t.Scope.Type == target.Scope.Type && t.Scope.Id == target.Scope.Id),
                size * earlier.Count(t => t.Partition.Id == target.Partition.Id));
            var limitError = await CheckLimitsAsync(plans[i].FileId, target.Scope, target.Partition, target.CopiedByUserId, size, target.ScopeQuotaBytes, now, ct, pending);
            if (limitError is not null)
                return Fail<IReadOnlyList<MediaFileInfo>>(limitError);
        }

        var copiedKeys = new List<string>();
        try
        {
            foreach (var plan in plans)
            {
                await _storage.CopyAsync(source.ObjectKey, plan.ObjectKey, ct);
                copiedKeys.Add(plan.ObjectKey);
                if (plan.ThumbnailKey is not null)
                {
                    await _storage.CopyAsync(source.ThumbnailKey!, plan.ThumbnailKey, ct);
                    copiedKeys.Add(plan.ThumbnailKey);
                }

                if (plan.PreviewKey is not null)
                {
                    await _storage.CopyAsync(source.PreviewKey!, plan.PreviewKey, ct);
                    copiedKeys.Add(plan.PreviewKey);
                }
            }
        }
        catch (StorageUnavailableException ex)
        {
            _logger.LogWarning(ex, "Copy of file {FileId} failed.", source.Id);
            await DeleteCopiedObjectsAsync(copiedKeys);
            return Fail<IReadOnlyList<MediaFileInfo>>(StorageUnavailable());
        }

        var copies = plans
            .Select(p => StoredFile.CreateReadyCopy(p.FileId, source, p.Target.Partition, p.Target.Scope, p.Target.CopiedByUserId, p.ObjectKey, p.ThumbnailKey, p.PreviewKey, now))
            .ToList();
        _db.StoredFiles.AddRange(copies);
        await _db.SaveChangesAsync(ct);
        if (transaction is not null)
            await transaction.CommitAsync(ct);

        return MediaResult<IReadOnlyList<MediaFileInfo>>.Ok(copies.Select(ToInfo).ToList());
    }

    private sealed record CopyPlan(MediaCopyTarget Target, Guid FileId, string ObjectKey, string? ThumbnailKey, string? PreviewKey);

    private sealed record PendingUsage(int PartitionFiles, int UserFiles, long ScopeBytes, long PartitionBytes);

    public static MediaFileInfo ToInfo(StoredFile file) => new(
        file.Id,
        file.ScopeType,
        file.ScopeId,
        file.UploadedByUserId,
        file.Kind.ToString(),
        file.Status == MediaFileStatus.Ready ? CleanFileName(file) : file.OriginalFileName,
        file.ContentType,
        file.SizeBytes ?? file.DeclaredSizeBytes,
        file.Status.ToString(),
        file.RejectionCode,
        file.DurationSeconds ?? file.DeclaredDurationSeconds,
        file.Width,
        file.Height,
        file.ThumbnailKey is not null,
        file.PreviewKey is not null,
        file.CreatedAt,
        file.ReadyAtUtc);

    // A converted HEIC photo is served as JPEG, so its name follows the new type.
    private static string CleanFileName(StoredFile file)
    {
        if (file.ObjectKey is null)
            return file.OriginalFileName;

        var extension = Path.GetExtension(file.ObjectKey);
        return string.Equals(Path.GetExtension(file.OriginalFileName), extension, StringComparison.OrdinalIgnoreCase)
            ? file.OriginalFileName
            : Path.GetFileNameWithoutExtension(file.OriginalFileName) + extension;
    }

    private Task<StoredFile?> FindAsync(MediaScope scope, Guid fileId, bool tracked, CancellationToken ct)
    {
        var query = _db.StoredFiles.Where(f => f.Id == fileId && f.ScopeType == scope.Type && f.ScopeId == scope.Id);
        return (tracked ? query : query.AsNoTracking()).FirstOrDefaultAsync(ct);
    }

    private Task LockPartitionAsync(StoragePartition partition, CancellationToken ct)
        => _db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({PartitionLockNamespace}, {PartitionLockKey(partition)})", ct);

    private static int PartitionLockKey(StoragePartition partition) => BitConverter.ToInt32(partition.Id.ToByteArray(), 0);

    // Runs under the partition lock, so concurrent requests of one tenant cannot both pass a quota or rate check.
    private async Task<MediaError?> CheckLimitsAsync(
        Guid fileId,
        MediaScope scope,
        StoragePartition partition,
        Guid userId,
        long sizeBytes,
        long? scopeQuotaBytes,
        DateTimeOffset now,
        CancellationToken ct,
        PendingUsage? pending = null)
    {
        pending ??= new PendingUsage(0, 0, 0, 0);
        if (await _db.StoredFiles.IgnoreQueryFilters().AnyAsync(f => f.Id == fileId, ct))
            return new MediaError("DUPLICATE_RESOURCE", StatusCodes.Status409Conflict, "A file with this id already exists.");

        var limits = await _limits.GetStorageLimitsAsync(partition, ct);
        var windowStart = now.AddMinutes(-1);
        var partitionRecent = pending.PartitionFiles
            + await _db.StoredFiles.AsNoTracking().CountAsync(f => f.PartitionId == partition.Id && f.CreatedAt > windowStart, ct);
        var userRecent = pending.UserFiles
            + await _db.StoredFiles.AsNoTracking().CountAsync(f => f.UploadedByUserId == userId && f.CreatedAt > windowStart, ct);
        if (partitionRecent >= limits.UploadsPerMinutePerPartition || userRecent >= limits.UploadsPerMinutePerUser)
            return new MediaError("UPLOAD_RATE_LIMITED", StatusCodes.Status429TooManyRequests, "Too many uploads in a short time. Please wait a minute and try again.", 60);

        // A hidden patient document stops counting against its document space at once, and against the partition
        // only when it is purged.
        var scopeQuota = scopeQuotaBytes ?? long.MaxValue;
        var scopeUsed = pending.ScopeBytes
            + await UsedBytesAsync(_db.StoredFiles.Where(f => f.ScopeType == scope.Type && f.ScopeId == scope.Id && f.HiddenAtUtc == null), ct);
        if (scopeUsed + sizeBytes > scopeQuota)
        {
            return scope.Type == MediaScopeTypes.Consultation
                ? new MediaError("ATTACHMENT_QUOTA_EXCEEDED", StatusCodes.Status409Conflict, "This consultation reached its attachment storage limit.")
                : new MediaError("STORAGE_QUOTA_EXCEEDED", StatusCodes.Status409Conflict, "The storage limit for these files has been reached.");
        }

        var partitionUsed = pending.PartitionBytes + await UsedBytesAsync(_db.StoredFiles.Where(f => f.PartitionId == partition.Id), ct);
        if (partitionUsed + sizeBytes > limits.QuotaBytes)
            return new MediaError("STORAGE_QUOTA_EXCEEDED", StatusCodes.Status409Conflict, "The storage limit for these files has been reached.");

        return null;
    }

    private static Task<long> UsedBytesAsync(IQueryable<StoredFile> files, CancellationToken ct)
        => files.AsNoTracking()
            .Where(f => QuotaStatuses.Contains(f.Status))
            .SumAsync(f => f.SizeBytes ?? f.DeclaredSizeBytes, ct);

    private async Task TryDeleteAsync(string key)
    {
        try
        {
            await _storage.DeleteAsync(key, CancellationToken.None);
        }
        catch (StorageUnavailableException ex)
        {
            _logger.LogWarning(ex, "Quarantined object {Key} could not be deleted; the quarantine lifecycle rule removes it.", key);
        }
    }

    private async Task DeleteCopiedObjectsAsync(IEnumerable<string> keys)
    {
        foreach (var key in keys)
        {
            try
            {
                await _storage.DeleteAsync(key, CancellationToken.None);
            }
            catch (StorageUnavailableException ex)
            {
                _logger.LogWarning(ex, "Object {Key} of a failed copy could not be deleted and is left without a file record.", key);
            }
        }
    }

    internal static string? SanitizeFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return null;

        var name = Path.GetFileName(fileName.Replace('\\', '/')).Trim();
        name = new string(name.Where(c => !char.IsControl(c)).ToArray());
        if (name.Length == 0 || name.Length > 255 || name.StartsWith('.'))
            return null;
        return name;
    }

    private static MediaResult<T> Fail<T>(MediaError error) => MediaResult<T>.Fail(error);

    private MediaError InvalidType()
        => new(
            "INVALID_FILE_TYPE",
            StatusCodes.Status400BadRequest,
            $"Only {(_options.HeicEnabled ? "JPEG, PNG, WEBP or HEIC" : "JPEG, PNG or WEBP")} images, MP4 or MOV videos, PDF files and voice notes are allowed, and the file extension must match the type.");

    private static MediaError DurationTooLong(MediaKind kind, int maxSeconds)
        => new("MEDIA_DURATION_TOO_LONG", StatusCodes.Status400BadRequest, $"{kind} files can be at most {maxSeconds} seconds long.");

    private static MediaError FileNotFound()
        => new("FILE_NOT_FOUND", StatusCodes.Status404NotFound, "The file could not be found.");

    private static MediaError NotReady()
        => new("ATTACHMENT_NOT_READY", StatusCodes.Status409Conflict, "The file is still being checked or was rejected.");

    private static MediaError UploadExpired()
        => new("UPLOAD_EXPIRED", StatusCodes.Status409Conflict, "The upload was not confirmed in time. Request a new upload link.");

    private static MediaError StorageUnavailable()
        => new("STORAGE_UNAVAILABLE", StatusCodes.Status503ServiceUnavailable, "File storage is temporarily unavailable. Please try again shortly.");
}
