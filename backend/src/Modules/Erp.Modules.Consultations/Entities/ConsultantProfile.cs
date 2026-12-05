using Erp.Modules.Consultations.Enums;
using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Enums;

namespace Erp.Modules.Consultations.Entities;

public class ConsultantProfile : BaseEntity
{
    public Guid UserId { get; private set; }
    public Guid? TenantId { get; private set; }
    public string SyndicateLicenseNumber { get; private set; } = string.Empty;
    public string? LicenseDocumentUrl { get; private set; }
    public VerificationStatus VerificationStatus { get; private set; } = VerificationStatus.PendingReview;
    public ConsultationSpecialization Specialization { get; private set; }
    public SubscriptionStatus SubscriptionStatus { get; private set; } = SubscriptionStatus.Pending;
    public DateTimeOffset? SubscriptionExpiresAtUtc { get; private set; }
    public string? Bio { get; private set; }
    public decimal ConsultationFee { get; private set; }
    public bool IsAvailableForRequests { get; private set; }
    public DateTime? VerifiedAtUtc { get; private set; }

    private ConsultantProfile() { }

    public static ConsultantProfile Create(
        Guid userId,
        Guid? tenantId,
        string syndicateLicenseNumber,
        string? licenseDocumentUrl,
        ConsultationSpecialization specialization,
        string? bio,
        decimal consultationFee,
        SubscriptionStatus subscriptionStatus = SubscriptionStatus.Pending,
        DateTimeOffset? subscriptionExpiresAtUtc = null)
    {
        return new ConsultantProfile
        {
            UserId = userId,
            TenantId = tenantId,
            SyndicateLicenseNumber = syndicateLicenseNumber,
            LicenseDocumentUrl = licenseDocumentUrl,
            Specialization = specialization,
            SubscriptionStatus = subscriptionStatus,
            SubscriptionExpiresAtUtc = subscriptionExpiresAtUtc,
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
        decimal consultationFee,
        SubscriptionStatus subscriptionStatus = SubscriptionStatus.Pending,
        DateTimeOffset? subscriptionExpiresAtUtc = null)
    {
        var profile = Create(
            userId,
            tenantId,
            syndicateLicenseNumber,
            licenseDocumentUrl,
            specialization,
            bio,
            consultationFee,
            subscriptionStatus,
            subscriptionExpiresAtUtc);
        profile.Id = id;
        return profile;
    }

    public void Approve()
    {
        VerificationStatus = VerificationStatus.Approved;
        VerifiedAtUtc = DateTime.UtcNow;
    }

    public void Reject() => VerificationStatus = VerificationStatus.Rejected;

    public void Suspend() => VerificationStatus = VerificationStatus.Suspended;

    public void SetAvailability(bool isAvailable) => IsAvailableForRequests = isAvailable;

    public void UpdateSubscription(SubscriptionStatus status, DateTimeOffset? expiresAtUtc)
    {
        SubscriptionStatus = status;
        SubscriptionExpiresAtUtc = expiresAtUtc;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public bool HasActiveSubscription(DateTimeOffset utcNow)
        => SubscriptionStatus == SubscriptionStatus.Active &&
           (!SubscriptionExpiresAtUtc.HasValue || SubscriptionExpiresAtUtc.Value > utcNow);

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
