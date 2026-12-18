using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Exceptions;
using Erp.SharedKernel.Media;

namespace Erp.Modules.Core.Entities;

// One uploaded file and its processing lifecycle. The worker's claim (Queued -> Processing) is an atomic SQL update in
// MediaJobQueue; every other transition goes through the methods below.
public class StoredFile : BaseEntity
{
    public StoragePartitionKind PartitionKind { get; private set; }
    public Guid PartitionId { get; private set; }
    public string ScopeType { get; private set; } = default!;
    public Guid ScopeId { get; private set; }
    public Guid UploadedByUserId { get; private set; }
    public MediaKind Kind { get; private set; }
    public string OriginalFileName { get; private set; } = default!;
    public string DeclaredContentType { get; private set; } = default!;
    public long DeclaredSizeBytes { get; private set; }
    public int? DeclaredDurationSeconds { get; private set; }
    public string ContentType { get; private set; } = default!;
    public long? SizeBytes { get; private set; }
    public MediaFileStatus Status { get; private set; }
    public string QuarantineKey { get; private set; } = default!;
    public string? ObjectKey { get; private set; }
    public string? ThumbnailKey { get; private set; }
    public string? PreviewKey { get; private set; }
    public int? DurationSeconds { get; private set; }
    public int? Width { get; private set; }
    public int? Height { get; private set; }
    public string? Sha256 { get; private set; }
    public string? RejectionCode { get; private set; }
    public string? LastError { get; private set; }
    public int Attempts { get; private set; }
    public DateTimeOffset UploadExpiresAtUtc { get; private set; }
    public DateTimeOffset? ConfirmedAtUtc { get; private set; }
    public DateTimeOffset? QueuedAtUtc { get; private set; }
    public DateTimeOffset? NextAttemptAtUtc { get; private set; }
    public DateTimeOffset? LeaseUntilUtc { get; private set; }
    public DateTimeOffset? ReadyAtUtc { get; private set; }
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public Guid? SourceFileId { get; private set; }
    public DateTimeOffset? HiddenAtUtc { get; private set; }
    public DateTimeOffset? PurgedAtUtc { get; private set; }
    public uint RowVersion { get; private set; }

    private StoredFile() { }

    public static StoredFile CreatePendingUpload(
        Guid id,
        StoragePartition partition,
        MediaScope scope,
        Guid uploadedByUserId,
        MediaKind kind,
        string originalFileName,
        string declaredContentType,
        long declaredSizeBytes,
        int? declaredDurationSeconds,
        string quarantineKey,
        DateTimeOffset uploadExpiresAtUtc)
    {
        return new StoredFile
        {
            Id = id,
            PartitionKind = partition.Kind,
            PartitionId = partition.Id,
            ScopeType = scope.Type,
            ScopeId = scope.Id,
            UploadedByUserId = uploadedByUserId,
            Kind = kind,
            OriginalFileName = originalFileName,
            DeclaredContentType = declaredContentType,
            ContentType = declaredContentType,
            DeclaredSizeBytes = declaredSizeBytes,
            DeclaredDurationSeconds = declaredDurationSeconds,
            QuarantineKey = quarantineKey,
            UploadExpiresAtUtc = uploadExpiresAtUtc,
            Status = MediaFileStatus.PendingUpload
        };
    }

    // A server-side copy of an already scanned and cleaned file (no second pass through quarantine).
    public static StoredFile CreateReadyCopy(
        Guid id,
        StoredFile source,
        StoragePartition partition,
        MediaScope scope,
        Guid copiedByUserId,
        string objectKey,
        string? thumbnailKey,
        string? previewKey,
        DateTimeOffset now)
    {
        if (source.Status != MediaFileStatus.Ready)
            throw new DomainException("ATTACHMENT_NOT_READY", "Only a ready file can be copied.");

        return new StoredFile
        {
            Id = id,
            PartitionKind = partition.Kind,
            PartitionId = partition.Id,
            ScopeType = scope.Type,
            ScopeId = scope.Id,
            UploadedByUserId = copiedByUserId,
            Kind = source.Kind,
            OriginalFileName = source.OriginalFileName,
            DeclaredContentType = source.DeclaredContentType,
            DeclaredSizeBytes = source.SizeBytes ?? source.DeclaredSizeBytes,
            ContentType = source.ContentType,
            SizeBytes = source.SizeBytes,
            QuarantineKey = string.Empty,
            ObjectKey = objectKey,
            ThumbnailKey = thumbnailKey,
            PreviewKey = previewKey,
            DurationSeconds = source.DurationSeconds,
            Width = source.Width,
            Height = source.Height,
            Sha256 = source.Sha256,
            UploadExpiresAtUtc = now,
            ConfirmedAtUtc = now,
            ReadyAtUtc = now,
            CompletedAtUtc = now,
            SourceFileId = source.Id,
            Status = MediaFileStatus.Ready
        };
    }

    public bool IsConfirmable(DateTimeOffset now, TimeSpan confirmWindow)
        => Status == MediaFileStatus.PendingUpload && now <= CreatedAt.Add(confirmWindow);

    public void ConfirmUploaded(long actualSizeBytes, DateTimeOffset now)
    {
        if (Status != MediaFileStatus.PendingUpload)
            throw new DomainException("INVALID_STATUS_TRANSITION", "The upload was already confirmed.");

        SizeBytes = actualSizeBytes;
        Status = MediaFileStatus.Queued;
        ConfirmedAtUtc = now;
        QueuedAtUtc = now;
        NextAttemptAtUtc = null;
        UpdatedAt = now;
    }

    public void Expire(DateTimeOffset now)
    {
        if (Status != MediaFileStatus.PendingUpload)
            return;

        Status = MediaFileStatus.Expired;
        CompletedAtUtc = now;
        UpdatedAt = now;
    }

    public void Reject(string rejectionCode, string? internalReason, DateTimeOffset now)
    {
        if (Status is MediaFileStatus.Ready or MediaFileStatus.Rejected or MediaFileStatus.Expired)
            throw new DomainException("INVALID_STATUS_TRANSITION", "The file can no longer be rejected.");

        Status = MediaFileStatus.Rejected;
        RejectionCode = rejectionCode;
        LastError = Truncate(internalReason);
        LeaseUntilUtc = null;
        NextAttemptAtUtc = null;
        CompletedAtUtc = now;
        UpdatedAt = now;
    }

    public void MarkReady(
        string objectKey,
        string contentType,
        long sizeBytes,
        string sha256,
        string? thumbnailKey,
        string? previewKey,
        int? durationSeconds,
        int? width,
        int? height,
        DateTimeOffset now)
    {
        if (Status != MediaFileStatus.Processing)
            throw new DomainException("INVALID_STATUS_TRANSITION", "Only a file in processing can become ready.");

        ObjectKey = objectKey;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        Sha256 = sha256;
        ThumbnailKey = thumbnailKey;
        PreviewKey = previewKey;
        DurationSeconds = durationSeconds;
        Width = width;
        Height = height;
        Status = MediaFileStatus.Ready;
        LeaseUntilUtc = null;
        LastError = null;
        ReadyAtUtc = now;
        CompletedAtUtc = now;
        UpdatedAt = now;
    }

    // A transient failure (storage or scanner unreachable) goes back to the queue with a delay; after the last attempt
    // the file is Failed and stays in quarantine for the operators.
    public void RecordTransientFailure(string error, int maxAttempts, TimeSpan retryDelay, DateTimeOffset now)
    {
        if (Status != MediaFileStatus.Processing)
            return;

        LastError = Truncate(error);
        LeaseUntilUtc = null;
        UpdatedAt = now;

        if (Attempts >= maxAttempts)
        {
            Status = MediaFileStatus.Failed;
            NextAttemptAtUtc = null;
            CompletedAtUtc = now;
            return;
        }

        Status = MediaFileStatus.Queued;
        NextAttemptAtUtc = now.Add(retryDelay);
    }

    // Only files of the patient's own document space are ever hidden; chat files are part of the medical record.
    public void HideAsPatientDocument(DateTimeOffset now)
    {
        if (ScopeType != MediaScopeTypes.PatientDocuments)
            throw new DomainException("FORBIDDEN", "Only patient documents can be hidden.", 403);

        HiddenAtUtc ??= now;
        UpdatedAt = now;
    }

    // The stored objects were deleted after the retention period; the row stays as the record that the file existed.
    public void MarkPurged(DateTimeOffset now)
    {
        if (HiddenAtUtc is null || ScopeType != MediaScopeTypes.PatientDocuments)
            throw new DomainException("INVALID_STATUS_TRANSITION", "Only a hidden patient document can be purged.");

        Status = MediaFileStatus.Purged;
        ObjectKey = null;
        ThumbnailKey = null;
        PreviewKey = null;
        PurgedAtUtc = now;
        UpdatedAt = now;
    }

    private static string? Truncate(string? value)
        => value is null ? null : value.Length <= 1000 ? value : value[..1000];
}
