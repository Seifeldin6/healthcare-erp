using Erp.Modules.Consultations.Enums;
using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Exceptions;

namespace Erp.Modules.Consultations.Entities;

public class ConsultantProfile : BaseEntity
{
    public const int MaxStatusReasonLength = 1000;

    public Guid UserId { get; private set; }
    public Guid? TenantId { get; private set; }
    public string SyndicateLicenseNumber { get; private set; } = string.Empty;
    public string? LicenseDocumentUrl { get; private set; }
    public VerificationStatus VerificationStatus { get; private set; } = VerificationStatus.PendingReview;
    public ConsultationSpecialization Specialization { get; private set; }
    public ConsultantAccountStatus AccountStatus { get; private set; } = ConsultantAccountStatus.Active;
    public string? StatusReason { get; private set; }
    public DateTimeOffset? StatusChangedAtUtc { get; private set; }
    public Guid? StatusChangedByUserId { get; private set; }
    public string? Bio { get; private set; }
    public decimal ConsultationFee { get; private set; }
    public bool IsAvailableForRequests { get; private set; }
    public DateTimeOffset? VerifiedAtUtc { get; private set; }

    private ConsultantProfile() { }

    public static ConsultantProfile Create(
        Guid userId,
        Guid? tenantId,
        string syndicateLicenseNumber,
        string? licenseDocumentUrl,
        ConsultationSpecialization specialization,
        string? bio,
        decimal consultationFee)
    {
        return new ConsultantProfile
        {
            UserId = userId,
            TenantId = tenantId,
            SyndicateLicenseNumber = syndicateLicenseNumber,
            LicenseDocumentUrl = licenseDocumentUrl,
            Specialization = specialization,
            Bio = bio,
            ConsultationFee = consultationFee
        };
    }

    public static ConsultantProfile Create(
        Guid id,
        Guid userId,
        Guid? tenantId,
        string syndicateLicenseNumber,
        string? licenseDocumentUrl,
        ConsultationSpecialization specialization,
        string? bio,
        decimal consultationFee)
    {
        var profile = Create(userId, tenantId, syndicateLicenseNumber, licenseDocumentUrl, specialization, bio, consultationFee);
        profile.Id = id;
        return profile;
    }

    public void Approve()
    {
        VerificationStatus = VerificationStatus.Approved;
        VerifiedAtUtc = DateTimeOffset.UtcNow;
    }

    public void Reject() => VerificationStatus = VerificationStatus.Rejected;

    public void SetAvailability(bool isAvailable) => IsAvailableForRequests = isAvailable;

    // Returns false when the account already has this status (nothing changes, nothing is announced).
    public bool ChangeAccountStatus(ConsultantAccountStatus status, string? reason, Guid? changedByUserId, DateTimeOffset now)
    {
        if (!Enum.IsDefined(status))
            throw new DomainException("VALIDATION_ERROR", "Account status is not valid.", 400);
        if (status == AccountStatus)
            return false;

        AccountStatus = status;
        var trimmed = reason?.Trim();
        if (trimmed?.Length > MaxStatusReasonLength)
            throw new DomainException("VALIDATION_ERROR", $"Reason must be at most {MaxStatusReasonLength} characters.", 400);
        StatusReason = string.IsNullOrEmpty(trimmed) ? null : trimmed;
        StatusChangedAtUtc = now;
        StatusChangedByUserId = changedByUserId;
        UpdatedAt = now;
        return true;
    }

    public bool IsSuspended => AccountStatus == ConsultantAccountStatus.Suspended;

    public bool IsVerified => VerificationStatus == VerificationStatus.Approved;

    // Publishing slots, receiving requests and accepting them need a verified, active account (tenant-affiliated
    // consultants additionally need their tenant's Consultations module, checked by the callers).
    public bool CanTakeRequests => IsVerified && !IsSuspended;

    public bool IsBookableByPatients => CanTakeRequests && IsAvailableForRequests;

    public void UpdateDetails(
        string? bio,
        decimal consultationFee,
        ConsultationSpecialization specialization,
        string? licenseDocumentUrl = null)
    {
        Bio = bio;
        ConsultationFee = consultationFee;
        Specialization = specialization;
        if (!string.IsNullOrEmpty(licenseDocumentUrl))
            LicenseDocumentUrl = licenseDocumentUrl;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}
