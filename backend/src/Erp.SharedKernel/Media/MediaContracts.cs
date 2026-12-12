using Erp.SharedKernel.Pagination;

namespace Erp.SharedKernel.Media;

public enum MediaKind
{
    Image,
    Video,
    Pdf,
    VoiceNote
}

// PendingUpload -> Queued (upload confirmed, in quarantine) -> Processing (media worker) -> Ready | Rejected.
// A transient worker failure goes back to Queued with a delay; after the last attempt the file is Failed and stays in
// quarantine. An upload that is never confirmed becomes Expired. A patient document the patient hid is Purged (its
// objects deleted) once the retention period has passed; chat files are never purged.
public enum MediaFileStatus
{
    PendingUpload,
    Queued,
    Processing,
    Ready,
    Rejected,
    Failed,
    Expired,
    Purged
}

// The tenant isolation unit for storage: prefix, quota, upload rate and media worker fairness are all per partition.
public enum StoragePartitionKind
{
    Tenant,
    Consultant,
    Patient
}

public sealed record StoragePartition(StoragePartitionKind Kind, Guid Id);

// The resource a file belongs to; the owning module checks who may use files of that scope before calling the service.
public sealed record MediaScope(string Type, Guid Id);

public static class MediaScopeTypes
{
    public const string Consultation = "Consultation";
    public const string PatientDocuments = "PatientDocuments";
}

// Reasons the media worker gives when it refuses a file; shown to clients in the file's rejectionCode.
public static class MediaRejectionCodes
{
    public const string InvalidFileType = "INVALID_FILE_TYPE";
    public const string FileTooLarge = "FILE_TOO_LARGE";
    public const string DurationTooLong = "MEDIA_DURATION_TOO_LONG";
    public const string MalwareDetected = "MALWARE_DETECTED";
    public const string Unreadable = "MEDIA_UNREADABLE";
    public const string UploadNotReceived = "UPLOAD_NOT_RECEIVED";
}

public sealed record MediaUploadRequest(
    Guid? FileId,
    MediaScope Scope,
    StoragePartition Partition,
    Guid UploadedByUserId,
    string FileName,
    string ContentType,
    long SizeBytes,
    int? DurationSeconds,
    long? ScopeQuotaBytes);

public sealed record MediaCopyTarget(
    Guid? FileId,
    MediaScope Scope,
    StoragePartition Partition,
    Guid CopiedByUserId,
    long? ScopeQuotaBytes);

public sealed record MediaFileInfo(
    Guid Id,
    string ScopeType,
    Guid ScopeId,
    Guid UploadedByUserId,
    string Kind,
    string FileName,
    string ContentType,
    long SizeBytes,
    string Status,
    string? RejectionCode,
    int? DurationSeconds,
    int? Width,
    int? Height,
    bool HasThumbnail,
    bool HasPreview,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ReadyAtUtc);

// The upload link signs the declared size: the body sent to UploadUrl must be exactly RequiredSizeBytes long (the storage
// refuses any other length). MaxSizeBytes carries the same value for older clients.
public sealed record MediaUploadTicket(
    Guid FileId,
    string UploadUrl,
    string UploadMethod,
    IReadOnlyDictionary<string, string> UploadHeaders,
    DateTimeOffset UploadExpiresAtUtc,
    long MaxSizeBytes,
    MediaFileInfo File,
    long RequiredSizeBytes);

// Signed links for a ready file; they expire quickly, so clients request them again instead of storing them.
public sealed record MediaFileLinks(
    string Url,
    string? ThumbnailUrl,
    string? PreviewUrl,
    DateTimeOffset ExpiresAtUtc);

public sealed record MediaError(string Code, int StatusCode, string Message, int? RetryAfterSeconds = null);

public sealed record MediaResult<T>(T? Value, MediaError? Error)
{
    public bool Succeeded => Error is null;

    public static MediaResult<T> Ok(T value) => new(value, null);

    public static MediaResult<T> Fail(MediaError error) => new(default, error);
}

// Core owns stored files (one registry, one quarantine and one media worker for every module). Callers check the
// business permission first (participant, patient ownership, open chat); the service enforces type, size, quota and
// upload rate, and scopes every lookup to the given MediaScope so a file id from another scope is never found.
public interface IMediaFileService
{
    Task<MediaResult<MediaUploadTicket>> RequestUploadAsync(MediaUploadRequest request, CancellationToken ct);

    Task<MediaResult<MediaFileInfo>> ConfirmUploadAsync(MediaScope scope, Guid fileId, Guid userId, CancellationToken ct);

    Task<MediaFileInfo?> GetAsync(MediaScope scope, Guid fileId, CancellationToken ct);

    Task<IReadOnlyDictionary<Guid, MediaFileInfo>> GetManyAsync(MediaScope scope, IReadOnlyCollection<Guid> fileIds, CancellationToken ct);

    Task<PagedResult<MediaFileInfo>> ListAsync(MediaScope scope, PagedRequest paging, CancellationToken ct);

    Task<MediaResult<MediaFileLinks>> CreateLinksAsync(MediaScope scope, Guid fileId, CancellationToken ct);

    // Server-side copy of a ready file into another scope (attach a patient document, save a chat file to documents).
    Task<MediaResult<MediaFileInfo>> CopyAsync(MediaScope sourceScope, Guid sourceFileId, MediaCopyTarget target, CancellationToken ct);

    // Copies one ready file into several targets all or nothing: every target's limits are checked before any object is
    // copied, and objects copied before a storage failure are deleted. Joins the caller's transaction when there is one.
    Task<MediaResult<IReadOnlyList<MediaFileInfo>>> CopyManyAsync(MediaScope sourceScope, Guid sourceFileId, IReadOnlyList<MediaCopyTarget> targets, CancellationToken ct);
}
