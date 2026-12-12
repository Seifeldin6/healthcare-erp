using Erp.Modules.Core.Endpoints;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Validation;
using FluentValidation;

namespace Erp.Modules.Core.Validation;

internal static class LegalRules
{
    public const int MaxTitleLength = 300;
    public const int MaxBodyLength = 200_000;
    public const int MaxVersionIdsPerRequest = 20;

    public static bool IsKnownLocale(string? locale)
        => string.IsNullOrWhiteSpace(locale) || locale.Trim().ToLowerInvariant() is "ar" or "en";
}

public sealed class AcceptLegalDocumentsRequestValidator : AbstractValidator<LegalEndpoints.AcceptLegalDocumentsRequest>
{
    public AcceptLegalDocumentsRequestValidator()
    {
        RuleFor(r => r.DocumentVersionIds)
            .NotNull().WithMessage("documentVersionIds is required.")
            .Must(ids => ids is null || ids.Count <= LegalRules.MaxVersionIdsPerRequest).WithMessage($"At most {LegalRules.MaxVersionIdsPerRequest} versions can be accepted at once.")
            .Must(ids => ids is null || ids.All(id => id != Guid.Empty)).WithMessage("Document version ids must not be empty.");
        RuleFor(r => r.Channel).IsInEnum().WithMessage("Channel must be PatientApp, WebPortal or StaffDesk.");
        RuleFor(r => r.Locale).Must(LegalRules.IsKnownLocale).WithMessage("Locale must be ar or en.");
        RuleFor(r => r.ClientInfo).OptionalText("Client info", 200);
    }
}

public sealed class LegalVersionContentRequestValidator : AbstractValidator<LegalEndpoints.LegalVersionContentRequest>
{
    public LegalVersionContentRequestValidator()
    {
        RuleFor(r => r.TitleAr).RequiredText("Arabic title", LegalRules.MaxTitleLength);
        RuleFor(r => r.TitleEn).RequiredText("English title", LegalRules.MaxTitleLength);
        RuleFor(r => r.BodyAr).RequiredText("Arabic text", LegalRules.MaxBodyLength);
        RuleFor(r => r.BodyEn).RequiredText("English text", LegalRules.MaxBodyLength);
    }
}

public sealed class PublishLegalVersionRequestValidator : AbstractValidator<LegalEndpoints.PublishLegalVersionRequest>
{
    public PublishLegalVersionRequestValidator()
    {
        RuleFor(r => r.Reason).RequiredReason("A reason is required to publish a legal document version.");
        RuleFor(r => r.EffectiveAtUtc)
            .Must(at => at is null || at.Value <= DateTimeOffset.UtcNow.AddDays(366)).WithMessage("The effective date must be within a year.");
    }
}

public sealed class GrantConsentRequestValidator : AbstractValidator<ConsentEndpoints.GrantConsentRequest>
{
    public GrantConsentRequestValidator()
    {
        RuleFor(r => r.ConsentType).IsInEnum().WithMessage("Consent type is not valid.");
        RuleFor(r => r.DocumentVersionId).NotEmpty().WithMessage("documentVersionId is required.");
        RuleFor(r => r.Locale).Must(LegalRules.IsKnownLocale).WithMessage("Locale must be ar or en.");
        RuleFor(r => r.ClientInfo).OptionalText("Client info", 200);
    }
}

public sealed class StaffConsentRequestValidator : AbstractValidator<ConsentEndpoints.StaffConsentRequest>
{
    public StaffConsentRequestValidator()
    {
        RuleFor(r => r.ConsentType)
            .IsInEnum().WithMessage("Consent type is not valid.")
            .Must(t => t != ConsentType.Telemedicine).WithMessage("Telemedicine consent is given by the patient in the app.");
        RuleFor(r => r.DocumentVersionId).NotEmpty().WithMessage("documentVersionId is required.");
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
        RuleFor(r => r.PaperReference).OptionalText("Paper reference", 100);
        RuleFor(r => r)
            .Must(r => r.SignedFormFileId is not null || !string.IsNullOrWhiteSpace(r.PaperReference))
            .WithName("signedFormFileId")
            .WithMessage("A signed form scan (signedFormFileId) or a paper reference is required.");
    }
}
