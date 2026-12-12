using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Legal;

namespace Erp.Modules.Core.Services.Legal;

// Consent is null for documents that are accepted; set for consent texts, which are satisfied by an active consent grant.
public sealed record LegalRequirement(LegalDocumentType DocumentType, LegalAudience Audience, ConsentType? Consent, LegalActivity RequiredFor);

public static class LegalRequirements
{
    private static readonly LegalRequirement[] Patient =
    [
        new(LegalDocumentType.TermsOfUse, LegalAudience.Patient, null, LegalActivity.NewActivity),
        new(LegalDocumentType.PrivacyPolicy, LegalAudience.Patient, null, LegalActivity.NewActivity),
        new(LegalDocumentType.HealthDataConsent, LegalAudience.Patient, ConsentType.HealthDataProcessing, LegalActivity.NewActivity),
        new(LegalDocumentType.TelemedicineConsent, LegalAudience.Patient, ConsentType.Telemedicine, LegalActivity.ConsultationRequest)
    ];

    private static readonly LegalRequirement[] TenantAdmin =
    [
        new(LegalDocumentType.TenantSubscriptionAgreement, LegalAudience.Tenant, null, LegalActivity.NewActivity),
        new(LegalDocumentType.AcceptableUsePolicy, LegalAudience.Tenant, null, LegalActivity.NewActivity)
    ];

    private static readonly LegalRequirement[] Staff =
    [
        new(LegalDocumentType.AcceptableUsePolicy, LegalAudience.Staff, null, LegalActivity.NewActivity)
    ];

    private static readonly LegalRequirement[] Consultant =
    [
        new(LegalDocumentType.ConsultantAgreement, LegalAudience.Consultant, null, LegalActivity.NewActivity),
        new(LegalDocumentType.AcceptableUsePolicy, LegalAudience.Consultant, null, LegalActivity.NewActivity)
    ];

    // Pharmacists act as consultants on the platform, so they accept the consultant texts.
    public static IReadOnlyList<LegalRequirement> ForRole(string? role) => role switch
    {
        Roles.Patient => Patient,
        Roles.TenantAdmin => TenantAdmin,
        Roles.Doctor or Roles.Nurse or Roles.Reception => Staff,
        Roles.Consultant or Roles.Pharmacist => Consultant,
        _ => []
    };

    public static IReadOnlyList<LegalAudience> AudiencesForRole(string? role) => role switch
    {
        Roles.Patient => [LegalAudience.Patient],
        Roles.TenantAdmin => [LegalAudience.Tenant, LegalAudience.Staff],
        Roles.Doctor or Roles.Nurse or Roles.Reception => [LegalAudience.Staff],
        Roles.Consultant or Roles.Pharmacist => [LegalAudience.Consultant],
        _ => []
    };

    // Clinical and front-desk work is never blocked by a pending legal text (patient safety); SuperAdmin accepts nothing.
    public static bool IsNeverBlocked(string? role)
        => role is Roles.SuperAdmin or Roles.Doctor or Roles.Nurse or Roles.Reception;

    public static ConsentType? ConsentFor(LegalDocumentType documentType) => documentType switch
    {
        LegalDocumentType.HealthDataConsent => ConsentType.HealthDataProcessing,
        LegalDocumentType.HistorySharingConsent => ConsentType.HistorySharing,
        LegalDocumentType.TelemedicineConsent => ConsentType.Telemedicine,
        _ => null
    };

    public static LegalDocumentType DocumentFor(ConsentType consentType) => consentType switch
    {
        ConsentType.HealthDataProcessing => LegalDocumentType.HealthDataConsent,
        ConsentType.HistorySharing => LegalDocumentType.HistorySharingConsent,
        ConsentType.Telemedicine => LegalDocumentType.TelemedicineConsent,
        _ => throw new ArgumentOutOfRangeException(nameof(consentType))
    };
}
