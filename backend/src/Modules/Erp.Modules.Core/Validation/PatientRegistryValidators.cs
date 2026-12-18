using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Services.PatientRegistry;
using Erp.SharedKernel.Validation;
using FluentValidation;

namespace Erp.Modules.Core.Validation;

public sealed class DeskConsentInputValidator : AbstractValidator<PatientRegistryEndpoints.DeskConsentInput>
{
    public DeskConsentInputValidator()
    {
        RuleFor(c => c.DocumentVersionId).NotEmpty().WithMessage("documentVersionId is required.");
        RuleFor(c => c.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
        RuleFor(c => c.PaperReference).OptionalText("Paper reference", 100);
        RuleFor(c => c)
            .Must(c => c.SignedFormFileId is not null || !string.IsNullOrWhiteSpace(c.PaperReference))
            .WithName("signedFormFileId")
            .WithMessage("A signed form scan (signedFormFileId) or a paper reference is required.");
    }
}

public sealed class RegisterDeskPatientRequestValidator : AbstractValidator<PatientRegistryEndpoints.RegisterDeskPatientRequest>
{
    public RegisterDeskPatientRequestValidator()
    {
        RuleFor(r => r.FullName).RequiredText("Full name");
        RuleFor(r => r.PhoneNumber).ValidPhone();
        RuleFor(r => r).SetValidator(new IdentityDocumentRules<PatientRegistryEndpoints.RegisterDeskPatientRequest>(r => r.NationalId, r => r.PassportNumber, r => r.Nationality));
        RuleFor(r => r.DateOfBirth)
            .Must(d => d <= DateOnly.FromDateTime(DateTime.UtcNow) && d.Year >= 1900).WithMessage("Date of birth must be a past date after 1900.");
        RuleFor(r => r.Gender).IsInEnum().WithMessage("Gender must be Male or Female.");
        RuleFor(r => r.Email!).ValidEmail().When(r => !string.IsNullOrWhiteSpace(r.Email));
        RuleFor(r => r.EmergencyContactName).OptionalText("Emergency contact name", 256);
        RuleFor(r => r.EmergencyContactPhone).OptionalText("Emergency contact phone", 32);
        RuleFor(r => r.PreferredLocale).Must(l => l is null or "ar" or "en").WithMessage("Preferred locale must be ar or en.");
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
        RuleFor(r => r.HealthDataConsent).NotNull().WithMessage("The health-data processing consent signed at the desk is required.")
            .SetValidator(new DeskConsentInputValidator());
        RuleFor(r => r.HistorySharingConsent!).SetValidator(new DeskConsentInputValidator()).When(r => r.HistorySharingConsent is not null);
    }
}

// At most one identity document: an Egyptian national ID (14 digits, checked against the date of birth by the handler), or
// a passport number with its nationality. Whether a document is required (adults) is decided by the handler.
public sealed class IdentityDocumentRules<T> : AbstractValidator<T>
{
    public IdentityDocumentRules(Func<T, string?> nationalId, Func<T, string?> passportNumber, Func<T, string?> nationality)
    {
        RuleFor(r => nationalId(r))
            .Matches(@"^\d{14}$").WithMessage("National id must be 14 digits.")
            .When(r => !string.IsNullOrWhiteSpace(nationalId(r)))
            .OverridePropertyName("nationalId");
        RuleFor(r => r)
            .Must(r => string.IsNullOrWhiteSpace(nationalId(r)) || (string.IsNullOrWhiteSpace(passportNumber(r)) && string.IsNullOrWhiteSpace(nationality(r))))
            .WithMessage("Send either a national ID, or a passport number with its nationality, not both.")
            .OverridePropertyName("nationalId");
        RuleFor(r => passportNumber(r))
            .Must(p => PatientIdentityProtector.IsValidPassportNumber(PatientIdentityProtector.Normalize(p)))
            .When(r => !string.IsNullOrWhiteSpace(passportNumber(r)) || !string.IsNullOrWhiteSpace(nationality(r)))
            .WithMessage("Passport number must have 5 to 20 letters and digits.")
            .OverridePropertyName("passportNumber");
        RuleFor(r => nationality(r))
            .Must(n => PatientIdentityProtector.IsForeignNationality(PatientIdentityProtector.NormalizeNationality(n)))
            .When(r => !string.IsNullOrWhiteSpace(passportNumber(r)) || !string.IsNullOrWhiteSpace(nationality(r)))
            .WithMessage("Nationality must be an ISO 3166-1 two-letter country code other than EG (Egyptians register with the national ID).")
            .OverridePropertyName("nationality");
    }
}

public sealed class NewDependentInputValidator : AbstractValidator<PatientRegistryEndpoints.NewDependentInput>
{
    public NewDependentInputValidator()
    {
        RuleFor(r => r.FullName).RequiredText("Full name");
        RuleFor(r => r).SetValidator(new IdentityDocumentRules<PatientRegistryEndpoints.NewDependentInput>(r => r.NationalId, r => r.PassportNumber, r => r.Nationality));
        RuleFor(r => r.DateOfBirth)
            .Must(d => d <= DateOnly.FromDateTime(DateTime.UtcNow) && d.Year >= 1900).WithMessage("Date of birth must be a past date after 1900.");
        RuleFor(r => r.Gender).IsInEnum().WithMessage("Gender must be Male or Female.");
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
        RuleFor(r => r.HealthDataConsent).NotNull().WithMessage("The health-data processing consent the guardian signed at the desk is required.")
            .SetValidator(new DeskConsentInputValidator());
        RuleFor(r => r.HistorySharingConsent!).SetValidator(new DeskConsentInputValidator()).When(r => r.HistorySharingConsent is not null);
    }
}

public sealed class LinkDependentRequestValidator : AbstractValidator<PatientRegistryEndpoints.LinkDependentRequest>
{
    public LinkDependentRequestValidator()
    {
        RuleFor(r => r.Relationship).IsInEnum().WithMessage("Relationship must be Parent or LegalGuardian.");
        RuleFor(r => r)
            .Must(r => (r.DependentPatientId is { } id && id != Guid.Empty) != (r.NewDependent is not null))
            .WithMessage("Send either dependentPatientId (a patient this tenant has a file for) or newDependent, not both.")
            .OverridePropertyName("dependentPatientId");
        RuleFor(r => r.NewDependent!).SetValidator(new NewDependentInputValidator()).When(r => r.NewDependent is not null);
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }
}

public sealed class AddMyDependentRequestValidator : AbstractValidator<PatientRegistryEndpoints.AddMyDependentRequest>
{
    public AddMyDependentRequestValidator()
    {
        RuleFor(r => r.FullName).RequiredText("Full name");
        RuleFor(r => r).SetValidator(new IdentityDocumentRules<PatientRegistryEndpoints.AddMyDependentRequest>(r => r.NationalId, r => r.PassportNumber, r => r.Nationality));
        RuleFor(r => r.DateOfBirth)
            .Must(d => d <= DateOnly.FromDateTime(DateTime.UtcNow) && d.Year >= 1900).WithMessage("Date of birth must be a past date after 1900.");
        RuleFor(r => r.Gender).IsInEnum().WithMessage("Gender must be Male or Female.");
        RuleFor(r => r.Relationship).IsInEnum().WithMessage("Relationship must be Parent or LegalGuardian.");
        RuleFor(r => r.HealthDataConsentVersionId).NotEmpty().WithMessage("The health-data processing consent version the guardian accepted is required.");
        RuleFor(r => r.HistorySharingConsentVersionId).Must(id => id is null || id != Guid.Empty).WithMessage("historySharingConsentVersionId must not be empty when provided.");
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
        RuleFor(r => r.LinkId).Must(id => id is null || id != Guid.Empty).WithMessage("linkId must not be empty when provided.");
        RuleFor(r => r.Locale).Must(l => l is null or "ar" or "en").WithMessage("Locale must be ar or en.");
        RuleFor(r => r.ClientInfo).OptionalText("Client info", 256);
    }
}

public sealed class EndDependentLinkRequestValidator: AbstractValidator<PatientRegistryEndpoints.EndDependentLinkRequest>
{
    public EndDependentLinkRequestValidator()
    {
        RuleFor(r => r.Reason).RequiredReason("A reason is required to end a family link.");
    }
}

public sealed class MergePatientsRequestValidator : AbstractValidator<PatientRegistryEndpoints.MergePatientsRequest>
{
    public MergePatientsRequestValidator()
    {
        RuleFor(r => r.SourcePatientId).NotEmpty().WithMessage("sourcePatientId is required.");
        RuleFor(r => r.Reason).RequiredReason("A reason is required to merge patients.");
    }
}

public sealed class UndoPatientMergeRequestValidator : AbstractValidator<PatientRegistryEndpoints.UndoPatientMergeRequest>
{
    public UndoPatientMergeRequestValidator()
    {
        RuleFor(r => r.Reason).RequiredReason("A reason is required to undo a merge.");
    }
}

public sealed class UpdateTenantBrandingRequestValidator : AbstractValidator<TenantBrandingEndpoints.UpdateTenantBrandingRequest>
{
    public UpdateTenantBrandingRequestValidator()
    {
        RuleFor(r => r.DisplayName).OptionalText("Display name", 200);
        RuleFor(r => r.LegalName).OptionalText("Legal name", 200);
        RuleFor(r => r.Address).OptionalText("Address", 500);
        RuleFor(r => r.Phone).OptionalText("Phone", 64);
        RuleFor(r => r.Email!).ValidEmail().When(r => !string.IsNullOrWhiteSpace(r.Email));
        RuleFor(r => r.TaxRegistrationNumber).OptionalText("Tax registration number", 64);
        RuleFor(r => r.CommercialRegistrationNumber).OptionalText("Commercial registration number", 64);
        RuleFor(r => r.FooterText).OptionalText("Footer text", 500);
    }
}

public sealed class ImageUploadRequestValidator : AbstractValidator<ProfileEndpoints.ImageUploadRequest>
{
    public ImageUploadRequestValidator()
    {
        RuleFor(r => r.FileName).RequiredText("File name", 200);
        RuleFor(r => r.ContentType)
            .NotEmpty().WithMessage("Content type is required.")
            .Must(t => t is not null && t.StartsWith("image/", StringComparison.OrdinalIgnoreCase)).WithMessage("Only images can be uploaded here.");
        RuleFor(r => r.SizeBytes).GreaterThan(0).WithMessage("Size must be greater than zero.");
    }
}
