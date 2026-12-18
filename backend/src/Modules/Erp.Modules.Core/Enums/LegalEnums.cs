namespace Erp.Modules.Core.Enums;

public enum LegalDocumentType
{
    TermsOfUse,
    PrivacyPolicy,
    CookiePolicy,
    HealthDataConsent,
    HistorySharingConsent,
    TelemedicineConsent,
    CancellationRefundPolicy,
    PharmacyOrderingTerms,
    TenantSubscriptionAgreement,
    ConsultantAgreement,
    PharmacyPartnerAgreement,
    AcceptableUsePolicy
}

// Website documents are public texts that nobody accepts.
public enum LegalAudience
{
    Patient,
    Tenant,
    Staff,
    Consultant,
    Pharmacy,
    Website
}

public enum LegalVersionStatus
{
    Draft,
    Published,
    Retired
}

public enum AcceptanceChannel
{
    PatientApp,
    WebPortal,
    StaffDesk
}

public enum ConsentMethod
{
    PatientApp,
    StaffRecordedSigned,
    GuardianApp
}
