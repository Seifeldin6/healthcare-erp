using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Exceptions;

namespace Erp.Modules.Inpatient.Entities;

// A request to admit a patient, from an outpatient booking of the same tenant or direct. The clinical reason and the
// provisional diagnosis are written only by a doctor and shown only to doctors and nurses.
public class AdmissionRequest : BaseEntity
{
    public Guid TenantId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid PatientId { get; private set; }
    public AdmissionSourceType SourceType { get; private set; }
    public Guid? SourceBookingId { get; private set; }
    public Guid RequestedByUserId { get; private set; }
    public string RequestedByRole { get; private set; } = string.Empty;
    public Guid AttendingDoctorUserId { get; private set; }
    public AdmissionType AdmissionType { get; private set; }
    public WardType? RequestedWardType { get; private set; }
    public Guid? RequestedRoomTypeId { get; private set; }
    public DateOnly? ExpectedAdmissionDate { get; private set; }
    public int? ExpectedLengthOfStayDays { get; private set; }
    public Guid? PayerId { get; private set; }
    public string? ClinicalReason { get; private set; }
    public string? ProvisionalDiagnosisCode { get; private set; }
    public AdmissionRequestStatus Status { get; private set; } = AdmissionRequestStatus.Pending;
    public Guid? ReservedBedId { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public Guid? AdmissionId { get; private set; }
    public string? CancelReason { get; private set; }
    public DateTimeOffset? ClosedAtUtc { get; private set; }
    public uint RowVersion { get; private set; }

    private AdmissionRequest() { }

    public static AdmissionRequest Create(
        Guid? id,
        Guid tenantId,
        Guid branchId,
        Guid patientId,
        AdmissionSourceType sourceType,
        Guid? sourceBookingId,
        Guid requestedByUserId,
        string requestedByRole,
        Guid attendingDoctorUserId,
        AdmissionType admissionType,
        WardType? requestedWardType,
        Guid? requestedRoomTypeId,
        DateOnly? expectedAdmissionDate,
        int? expectedLengthOfStayDays,
        Guid? payerId,
        string? clinicalReason,
        string? provisionalDiagnosisCode,
        DateTimeOffset expiresAtUtc,
        DateTimeOffset now)
        => new()
        {
            Id = id ?? Guid.NewGuid(),
            TenantId = tenantId,
            BranchId = branchId,
            PatientId = patientId,
            SourceType = sourceType,
            SourceBookingId = sourceBookingId,
            RequestedByUserId = requestedByUserId,
            RequestedByRole = requestedByRole,
            AttendingDoctorUserId = attendingDoctorUserId,
            AdmissionType = admissionType,
            RequestedWardType = requestedWardType,
            RequestedRoomTypeId = requestedRoomTypeId,
            ExpectedAdmissionDate = expectedAdmissionDate,
            ExpectedLengthOfStayDays = expectedLengthOfStayDays,
            PayerId = payerId,
            ClinicalReason = string.IsNullOrWhiteSpace(clinicalReason) ? null : clinicalReason.Trim(),
            ProvisionalDiagnosisCode = string.IsNullOrWhiteSpace(provisionalDiagnosisCode) ? null : provisionalDiagnosisCode.Trim().ToUpperInvariant(),
            ExpiresAtUtc = expiresAtUtc,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = requestedByUserId.ToString(),
            UpdatedBy = requestedByUserId.ToString()
        };

    public bool IsOpen => Status is AdmissionRequestStatus.Pending or AdmissionRequestStatus.BedReserved;

    public void ReserveBed(Guid bedId, Guid byUserId, DateTimeOffset now)
    {
        if (Status != AdmissionRequestStatus.Pending)
            throw new DomainException("INVALID_STATUS_TRANSITION", "Only a pending request without a reserved bed can reserve one.");
        ReservedBedId = bedId;
        Status = AdmissionRequestStatus.BedReserved;
        Touch(byUserId, now);
    }

    public Guid ReleaseBed(Guid byUserId, DateTimeOffset now)
    {
        if (Status != AdmissionRequestStatus.BedReserved || ReservedBedId is not { } bedId)
            throw new DomainException("INVALID_STATUS_TRANSITION", "The request has no reserved bed.");
        ReservedBedId = null;
        Status = AdmissionRequestStatus.Pending;
        Touch(byUserId, now);
        return bedId;
    }

    public void MarkAdmitted(Guid admissionId, Guid byUserId, DateTimeOffset now)
    {
        if (!IsOpen)
            throw new DomainException("INVALID_STATUS_TRANSITION", "The admission request is no longer open.");
        AdmissionId = admissionId;
        ReservedBedId = null;
        Status = AdmissionRequestStatus.Admitted;
        ClosedAtUtc = now;
        Touch(byUserId, now);
    }

    public void Cancel(Guid byUserId, string reason, DateTimeOffset now)
    {
        if (!IsOpen)
            throw new DomainException("INVALID_STATUS_TRANSITION", "The admission request is no longer open.");
        Status = AdmissionRequestStatus.Cancelled;
        CancelReason = reason.Trim();
        ReservedBedId = null;
        ClosedAtUtc = now;
        Touch(byUserId, now);
    }

    public void Expire(DateTimeOffset now)
    {
        if (Status != AdmissionRequestStatus.Pending)
            throw new DomainException("INVALID_STATUS_TRANSITION", "Only a pending request expires.");
        Status = AdmissionRequestStatus.Expired;
        ClosedAtUtc = now;
        Touch(Guid.Empty, now);
    }

    private void Touch(Guid byUserId, DateTimeOffset now)
    {
        UpdatedBy = byUserId.ToString();
        UpdatedAt = now;
    }
}
