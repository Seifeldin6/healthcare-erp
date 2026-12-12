using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Exceptions;

namespace Erp.Modules.Inpatient.Entities;

public enum WardTaskStatus
{
    Open,
    Done,
    Cancelled
}

// A bedside procedure (service type InpatientProcedure); one chargeable item per record, voided by a correction.
public class ProcedureRecord : ClinicalRecord
{
    public string ServiceCode { get; private set; } = string.Empty;
    public Guid PerformedByUserId { get; private set; }
    public DateTimeOffset PerformedAtUtc { get; private set; }
    public string? Notes { get; private set; }

    private ProcedureRecord() { }

    public static ProcedureRecord Record(
        Guid? id, Admission admission, string serviceCode, Guid performedByUserId, DateTimeOffset performedAtUtc, string? notes, Guid byUserId, string byRole,
        Guid? deviceId, Guid? correctsRecordId, ClinicalCorrectionKind? kind, string? reason, DateTimeOffset now)
    {
        var record = new ProcedureRecord
        {
            ServiceCode = serviceCode.Trim(),
            PerformedByUserId = performedByUserId,
            PerformedAtUtc = performedAtUtc.ToUniversalTime(),
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim()
        };
        record.Stamp(id, admission, byUserId, byRole, deviceId, performedAtUtc, now);
        record.MarkCorrection(correctsRecordId, kind, reason);
        return record;
    }
}

// Consumables used on the patient (service type Consumable), one chargeable item with the quantity. Stock stays out of
// scope until the Pharmacy module.
public class ConsumableUsage : ClinicalRecord
{
    public string ServiceCode { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public Guid? ProcedureRecordId { get; private set; }
    public DateTimeOffset UsedAtUtc { get; private set; }

    private ConsumableUsage() { }

    public static ConsumableUsage Record(
        Guid? id, Admission admission, string serviceCode, decimal quantity, Guid? procedureRecordId, DateTimeOffset usedAtUtc, Guid byUserId, string byRole,
        Guid? deviceId, Guid? correctsRecordId, ClinicalCorrectionKind? kind, string? reason, DateTimeOffset now)
    {
        var record = new ConsumableUsage
        {
            ServiceCode = serviceCode.Trim(),
            Quantity = quantity,
            ProcedureRecordId = procedureRecordId,
            UsedAtUtc = usedAtUtc.ToUniversalTime()
        };
        record.Stamp(id, admission, byUserId, byRole, deviceId, usedAtUtc, now);
        record.MarkCorrection(correctsRecordId, kind, reason);
        return record;
    }
}

// A nursing task of an admission. The only mutable clinical-adjacent record: completion and cancellation are state
// changes with actor and time; a second completion returns the done task (the server wins). Saved with the xmin token.
public class WardTask : BaseEntity
{
    public Guid TenantId { get; private set; }
    public Guid AdmissionId { get; private set; }
    public Guid PatientId { get; private set; }
    public Guid WardId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string? Details { get; private set; }
    public DateTimeOffset? DueAtUtc { get; private set; }
    public string? ShiftCode { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public WardTaskStatus Status { get; private set; } = WardTaskStatus.Open;
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public Guid? CompletedByUserId { get; private set; }
    public DateTimeOffset? CancelledAtUtc { get; private set; }
    public Guid? CancelledByUserId { get; private set; }
    public string? CancelReason { get; private set; }
    public uint RowVersion { get; private set; }

    private WardTask() { }

    public static WardTask Create(Guid? id, Admission admission, string title, string? details, DateTimeOffset? dueAtUtc, string? shiftCode, Guid byUserId, DateTimeOffset now)
        => new()
        {
            Id = id ?? Guid.NewGuid(),
            TenantId = admission.TenantId,
            AdmissionId = admission.Id,
            PatientId = admission.PatientId,
            WardId = admission.CurrentWardId,
            Title = title.Trim(),
            Details = string.IsNullOrWhiteSpace(details) ? null : details.Trim(),
            DueAtUtc = dueAtUtc?.ToUniversalTime(),
            ShiftCode = string.IsNullOrWhiteSpace(shiftCode) ? null : shiftCode.Trim(),
            CreatedByUserId = byUserId,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = byUserId.ToString(),
            UpdatedBy = byUserId.ToString()
        };

    public void Complete(Guid byUserId, DateTimeOffset now)
    {
        if (Status == WardTaskStatus.Done)
            return;
        if (Status == WardTaskStatus.Cancelled)
            throw new DomainException("INVALID_STATUS_TRANSITION", "The task was cancelled.", 409);
        Status = WardTaskStatus.Done;
        CompletedAtUtc = now;
        CompletedByUserId = byUserId;
        UpdatedAt = now;
        UpdatedBy = byUserId.ToString();
    }

    public void Cancel(Guid? byUserId, string reason, DateTimeOffset now)
    {
        if (Status != WardTaskStatus.Open)
            throw new DomainException("INVALID_STATUS_TRANSITION", "Only an open task can be cancelled.", 409);
        Status = WardTaskStatus.Cancelled;
        CancelledAtUtc = now;
        CancelledByUserId = byUserId;
        CancelReason = reason.Trim();
        UpdatedAt = now;
        UpdatedBy = (byUserId ?? Erp.SharedKernel.Constants.SystemActor.UserId).ToString();
    }
}
