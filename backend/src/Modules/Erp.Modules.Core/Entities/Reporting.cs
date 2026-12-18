using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Exceptions;

namespace Erp.Modules.Core.Entities;

// A report query saved by its owner. Sharing names tenant roles; a saved report never grants access by itself: every run
// re-checks that the caller's role may run the report and applies the caller's own scope.
public class SavedReport : BaseEntity
{
    public Guid OwnerUserId { get; private set; }
    public Guid? TenantId { get; private set; }
    public string ReportKey { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string QueryJson { get; private set; } = "{}";
    public string[] SharedWithRoles { get; private set; } = [];

    private SavedReport() { }

    public static SavedReport Create(Guid ownerUserId, Guid? tenantId, string reportKey, string name, string queryJson, IEnumerable<string> sharedWithRoles, DateTimeOffset now)
        => new()
        {
            OwnerUserId = ownerUserId,
            TenantId = tenantId,
            ReportKey = reportKey,
            Name = name.Trim(),
            QueryJson = queryJson,
            SharedWithRoles = sharedWithRoles.Distinct(StringComparer.Ordinal).ToArray(),
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = ownerUserId.ToString()
        };

    public void Update(string name, string queryJson, IEnumerable<string> sharedWithRoles, DateTimeOffset now)
    {
        Name = name.Trim();
        QueryJson = queryJson;
        SharedWithRoles = sharedWithRoles.Distinct(StringComparer.Ordinal).ToArray();
        UpdatedAt = now;
        UpdatedBy = OwnerUserId.ToString();
    }
}

// Delivers a saved report on a calendar in Reporting:TimeZone. Recipients are platform users of the owner's tenant (or
// platform users for a platform report); each one gets an export computed with their own access, and only a link.
public class ReportSchedule : BaseEntity
{
    public Guid SavedReportId { get; private set; }
    public Guid OwnerUserId { get; private set; }
    public Guid? TenantId { get; private set; }
    public ReportFrequency Frequency { get; private set; }
    public TimeOnly LocalTime { get; private set; }
    public int? DayOfWeek { get; private set; }
    public int? DayOfMonth { get; private set; }
    public ReportFormat Format { get; private set; }
    public Guid[] RecipientUserIds { get; private set; } = [];
    public DateTimeOffset NextRunAtUtc { get; private set; }
    public DateTimeOffset? LastRunAtUtc { get; private set; }
    public bool IsActive { get; private set; } = true;
    public string? DeactivationReason { get; private set; }

    private ReportSchedule() { }

    public static ReportSchedule Create(
        Guid savedReportId,
        Guid ownerUserId,
        Guid? tenantId,
        ReportFrequency frequency,
        TimeOnly localTime,
        int? dayOfWeek,
        int? dayOfMonth,
        ReportFormat format,
        IEnumerable<Guid> recipients,
        DateTimeOffset nextRunAtUtc,
        DateTimeOffset now)
        => new()
        {
            SavedReportId = savedReportId,
            OwnerUserId = ownerUserId,
            TenantId = tenantId,
            Frequency = frequency,
            LocalTime = localTime,
            DayOfWeek = dayOfWeek,
            DayOfMonth = dayOfMonth,
            Format = format,
            RecipientUserIds = recipients.Distinct().ToArray(),
            NextRunAtUtc = nextRunAtUtc,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = ownerUserId.ToString()
        };

    public void Update(
        ReportFrequency frequency,
        TimeOnly localTime,
        int? dayOfWeek,
        int? dayOfMonth,
        ReportFormat format,
        IEnumerable<Guid> recipients,
        bool isActive,
        DateTimeOffset nextRunAtUtc,
        DateTimeOffset now)
    {
        Frequency = frequency;
        LocalTime = localTime;
        DayOfWeek = dayOfWeek;
        DayOfMonth = dayOfMonth;
        Format = format;
        RecipientUserIds = recipients.Distinct().ToArray();
        IsActive = isActive;
        DeactivationReason = isActive ? null : DeactivationReason;
        NextRunAtUtc = nextRunAtUtc;
        UpdatedAt = now;
    }

    public void MarkRun(DateTimeOffset now, DateTimeOffset nextRunAtUtc)
    {
        LastRunAtUtc = now;
        NextRunAtUtc = nextRunAtUtc;
        UpdatedAt = now;
    }

    public void Deactivate(string reason, DateTimeOffset now)
    {
        IsActive = false;
        DeactivationReason = reason;
        UpdatedAt = now;
    }
}

// An asynchronous export job. The worker claims it atomically (Queued, or Running with an expired lease, becomes Running),
// writes the file to object storage under the tenant's prefix, and the requester downloads it through a short-lived link
// until ExpiresAtUtc, when the purge job deletes the object.
public class ReportExport : BaseEntity
{
    public Guid RequestedByUserId { get; private set; }
    public Guid? TenantId { get; private set; }
    public string ReportKey { get; private set; } = string.Empty;
    public string QueryJson { get; private set; } = "{}";
    public ReportFormat Format { get; private set; }
    public ReportExportStatus Status { get; private set; } = ReportExportStatus.Queued;
    public Guid? ScheduleId { get; private set; }
    public string? ObjectKey { get; private set; }
    public string? FileName { get; private set; }
    public string? ContentType { get; private set; }
    public long? SizeBytes { get; private set; }
    public int? RowCount { get; private set; }
    public int Attempts { get; private set; }
    public DateTimeOffset? LockedUntilUtc { get; private set; }
    public DateTimeOffset? StartedAtUtc { get; private set; }
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public string? FailureCode { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }

    private ReportExport() { }

    public static ReportExport Queue(
        Guid requestedByUserId, Guid? tenantId, string reportKey, string queryJson, ReportFormat format, Guid? scheduleId, DateTimeOffset now, DateTimeOffset expiresAtUtc)
        => new()
        {
            RequestedByUserId = requestedByUserId,
            TenantId = tenantId,
            ReportKey = reportKey,
            QueryJson = queryJson,
            Format = format,
            ScheduleId = scheduleId,
            Status = ReportExportStatus.Queued,
            ExpiresAtUtc = expiresAtUtc,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = requestedByUserId.ToString()
        };

    public void MarkReady(string objectKey, string fileName, string contentType, long sizeBytes, int rowCount, DateTimeOffset now)
    {
        EnsureRunning();
        Status = ReportExportStatus.Ready;
        ObjectKey = objectKey;
        FileName = fileName;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        RowCount = rowCount;
        CompletedAtUtc = now;
        LockedUntilUtc = null;
        FailureCode = null;
        UpdatedAt = now;
    }

    public void MarkFailed(string code, DateTimeOffset now)
    {
        EnsureRunning();
        Status = ReportExportStatus.Failed;
        FailureCode = code;
        CompletedAtUtc = now;
        LockedUntilUtc = null;
        UpdatedAt = now;
    }

    // An unexpected error returns the job to the queue until the attempts run out.
    public void Retry(string code, DateTimeOffset now)
    {
        EnsureRunning();
        Status = ReportExportStatus.Queued;
        FailureCode = code;
        LockedUntilUtc = null;
        UpdatedAt = now;
    }

    public void Expire(DateTimeOffset now)
    {
        Status = ReportExportStatus.Expired;
        ObjectKey = null;
        LockedUntilUtc = null;
        UpdatedAt = now;
    }

    private void EnsureRunning()
    {
        if (Status != ReportExportStatus.Running)
            throw new DomainException("INVALID_STATUS_TRANSITION", $"The export is {Status}, not Running.");
    }
}
