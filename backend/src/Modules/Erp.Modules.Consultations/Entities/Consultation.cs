using Erp.Modules.Consultations.Enums;
using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Exceptions;

namespace Erp.Modules.Consultations.Entities;

public class Consultation : BaseEntity
{
    public Guid PatientId { get; private set; }
    public Guid ConsultantProfileId { get; private set; }
    public Guid? AvailabilitySlotId { get; private set; }
    public Guid? TenantId { get; private set; }
    public decimal AgreedFeeAmount { get; private set; }
    public decimal RequestedFeeAmount { get; private set; }
    public DateTimeOffset? FeeApprovedAtUtc { get; private set; }
    public string ChiefComplaintAndSymptoms { get; private set; } = string.Empty;
    public bool ClinicalSummaryConsentGranted { get; private set; }
    public ConsultationStatus Status { get; private set; } = ConsultationStatus.Pending;
    public string? RejectionReason { get; private set; }
    // The consultant-brief window of a rejected request ends 30 days after this, whatever later writes touch the row.
    public DateTimeOffset? RejectedAtUtc { get; private set; }
    public string? CancellationReason { get; private set; }
    public DateTimeOffset? CancelledAtUtc { get; private set; }
    public Guid? CancelledByUserId { get; private set; }
    public DateTimeOffset? ScheduledStartUtc { get; private set; }
    public DateTimeOffset? ScheduledEndUtc { get; private set; }
    public DateTimeOffset RequestedAtUtc { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? AcceptedAtUtc { get; private set; }
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public DateTimeOffset? RefundedAtUtc { get; private set; }
    public string? RefundReferenceId { get; private set; }
    // Set when a guardian requested the consultation for a dependent child (PatientId is then the child). Only this guardian
    // acts on the patient side: pays, approves a fee change, chats and joins the video call, while the link stays open.
    public Guid? ActingGuardianPatientId { get; private set; }
    public Guid? ActingGuardianUserId { get; private set; }
    public decimal? DependentWeightKg { get; private set; }
    public DateTimeOffset? DependentWeightRecordedAtUtc { get; private set; }
    public uint RowVersion { get; private set; }

    public bool IsForDependent => ActingGuardianPatientId.HasValue;

    private Consultation() { }

    public static Consultation Create(
        Guid patientId,
        Guid consultantProfileId,
        Guid? tenantId,
        decimal agreedFeeAmount,
        string chiefComplaintAndSymptoms,
        bool clinicalSummaryConsentGranted,
        DateTimeOffset expiresAtUtc,
        Guid? availabilitySlotId = null,
        DateTimeOffset? scheduledStartUtc = null,
        DateTimeOffset? scheduledEndUtc = null)
    {
        return new Consultation
        {
            PatientId = patientId,
            ConsultantProfileId = consultantProfileId,
            AvailabilitySlotId = availabilitySlotId,
            TenantId = tenantId,
            AgreedFeeAmount = agreedFeeAmount,
            RequestedFeeAmount = agreedFeeAmount,
            ChiefComplaintAndSymptoms = chiefComplaintAndSymptoms,
            ClinicalSummaryConsentGranted = clinicalSummaryConsentGranted,
            Status = availabilitySlotId.HasValue ? ConsultationStatus.PendingApproval : ConsultationStatus.Pending,
            ScheduledStartUtc = scheduledStartUtc,
            ScheduledEndUtc = scheduledEndUtc,
            ExpiresAtUtc = expiresAtUtc
        };
    }

    public void RequestedByGuardian(Guid guardianPatientId, Guid guardianUserId, decimal weightKg, DateTimeOffset recordedAtUtc)
    {
        if (guardianPatientId == PatientId)
            throw new DomainException("DEPENDENT_NOT_LINKED", "You are not linked to this patient as a guardian.", 403);
        if (weightKg is < MinDependentWeightKg or > MaxDependentWeightKg)
            throw new DomainException("DEPENDENT_WEIGHT_INVALID", "Enter the child's current weight in kilograms.", 400);

        ActingGuardianPatientId = guardianPatientId;
        ActingGuardianUserId = guardianUserId;
        DependentWeightKg = weightKg;
        DependentWeightRecordedAtUtc = recordedAtUtc;
    }

    public const decimal MinDependentWeightKg = 0.3m;
    public const decimal MaxDependentWeightKg = 250m;

    // The patient side of a dependent's consultation is the acting guardian only (never the child's own record or another
    // guardian); the caller still checks that the family link is open.
    public bool IsPatientSide(Guid? callerPatientId)
        => callerPatientId.HasValue && (IsForDependent
            ? ActingGuardianPatientId == callerPatientId.Value
            : PatientId == callerPatientId.Value);

    // A fee different from the one the patient requested waits for the patient's explicit approval before checkout.
    public void Accept(decimal agreedFeeAmount)
    {
        if (Status is not (ConsultationStatus.Pending or ConsultationStatus.PendingApproval))
            throw new DomainException("INVALID_STATUS_TRANSITION", $"Cannot accept a consultation in status '{Status}'.");
        if (agreedFeeAmount <= 0)
            throw new DomainException("INVALID_AMOUNT", "The consultation fee must be greater than zero.", 400);

        AgreedFeeAmount = agreedFeeAmount;
        Status = agreedFeeAmount == RequestedFeeAmount
            ? ConsultationStatus.AcceptedAwaitingPayment
            : ConsultationStatus.AwaitingFeeApproval;
        AcceptedAtUtc = DateTimeOffset.UtcNow;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void ApproveFee()
    {
        if (Status != ConsultationStatus.AwaitingFeeApproval)
            throw new DomainException("INVALID_STATUS_TRANSITION", $"There is no fee change to approve in status '{Status}'.");

        Status = ConsultationStatus.AcceptedAwaitingPayment;
        FeeApprovedAtUtc = DateTimeOffset.UtcNow;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Reject(string reason)
    {
        UpdatedAt = DateTimeOffset.UtcNow;
        Status = ConsultationStatus.Rejected;
        RejectionReason = reason;
        RejectedAtUtc = UpdatedAt;
    }

    public void Expire()
    {
        Status = ConsultationStatus.Expired;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public bool IsChatOpen =>
        Status is ConsultationStatus.Confirmed or ConsultationStatus.ActiveChat or ConsultationStatus.InVideoCall;

    public void Confirm() => Status = ConsultationStatus.Confirmed;

    public void ActivateChat() => Status = ConsultationStatus.ActiveChat;

    // UpdatedAt changes on every start, so the row (and its xmin token) is written even when a call is restarted.
    public void StartVideo()
    {
        if (Status is not (ConsultationStatus.Confirmed or ConsultationStatus.ActiveChat or ConsultationStatus.InVideoCall))
            throw new DomainException("INVALID_STATUS_TRANSITION", $"Cannot start a video call in status '{Status}'.");
        Status = ConsultationStatus.InVideoCall;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void ReturnToChat()
    {
        if (Status != ConsultationStatus.InVideoCall)
            throw new DomainException("INVALID_STATUS_TRANSITION", $"Cannot end a video call in status '{Status}'.");
        Status = ConsultationStatus.ActiveChat;
    }

    public void Complete()
    {
        Status = ConsultationStatus.Completed;
        CompletedAtUtc = DateTimeOffset.UtcNow;
    }

    public void MarkRefunded(string refundReferenceId, DateTimeOffset refundedAtUtc)
    {
        RefundReferenceId = refundReferenceId;
        RefundedAtUtc = refundedAtUtc;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Cancel(string reason, Guid cancelledByUserId)
    {
        if (Status is ConsultationStatus.Cancelled or ConsultationStatus.Completed or ConsultationStatus.Rejected or ConsultationStatus.Expired)
            throw new DomainException("INVALID_STATUS_TRANSITION", $"Cannot cancel a consultation in status '{Status}'.");

        Status = ConsultationStatus.Cancelled;
        CancellationReason = reason;
        CancelledAtUtc = DateTimeOffset.UtcNow;
        CancelledByUserId = cancelledByUserId;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}
