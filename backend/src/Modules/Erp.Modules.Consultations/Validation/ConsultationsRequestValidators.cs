using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Consultations.Entities;
using Erp.Modules.Consultations.Enums;
using Erp.SharedKernel.Validation;
using FluentValidation;

namespace Erp.Modules.Consultations.Validation;

public sealed class CreateHerbRequestValidator : AbstractValidator<HerbsEndpoints.CreateHerbRequest>
{
    private const string NamesRequired = "Please provide the scientific name, English common name, and Arabic common name.";

    public CreateHerbRequestValidator()
    {
        RuleFor(r => r.ScientificName).Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage(NamesRequired)
            .MaximumLength(512).WithMessage("Scientific name must be at most 512 characters.");
        RuleFor(r => r.EnglishCommonName).Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage(NamesRequired)
            .MaximumLength(256).WithMessage("English common name must be at most 256 characters.");
        RuleFor(r => r.ArabicCommonName).Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage(NamesRequired)
            .MaximumLength(256).WithMessage("Arabic common name must be at most 256 characters.");
        RuleFor(r => r.ActiveIngredients).OptionalText("Active ingredients", 2048);
        RuleFor(r => r.StandardPreparationForms).OptionalText("Standard preparation forms", 512);
        RuleFor(r => r.ContraindicationsJson)
            .Must(CommonRules.IsJsonOrEmpty).WithErrorCode("INVALID_DATA_FORMAT").WithMessage("The submitted data format is invalid.");
    }
}

public sealed class UpsertConsultantProfileRequestValidator : AbstractValidator<ConsultantEndpoints.UpsertConsultantProfileRequest>
{
    // A license number is required only when the profile is first created; the handler enforces that case.
    public UpsertConsultantProfileRequestValidator()
    {
        RuleFor(r => r.SyndicateLicenseNumber).OptionalText("Syndicate license number", 128);
        RuleFor(r => r.LicenseDocumentUrl).OptionalText("License document URL", 2048);
        RuleFor(r => r.Specialization).IsInEnum().WithMessage("Specialization is not valid.");
        RuleFor(r => r.Bio).OptionalText("Bio", 2048);
        RuleFor(r => r.ConsultationFee).GreaterThanOrEqualTo(0).WithErrorCode("INVALID_AMOUNT").WithMessage("Consultation fee cannot be negative.");
    }
}

public sealed class CreateSlotsRequestValidator : AbstractValidator<ConsultantEndpoints.CreateSlotsRequest>
{
    public const int MinSlotMinutes = 5;
    public const int MaxSlotMinutes = 480;
    public const int MaxSlotsPerRequest = 200;

    public CreateSlotsRequestValidator()
    {
        RuleFor(r => r)
            .Must(r => r.StartAtUtc < r.EndAtUtc && r.StartAtUtc > DateTimeOffset.UtcNow)
            .WithMessage("Slots must have a valid future time range.")
            .DependentRules(() =>
            {
                RuleFor(r => r.SlotDurationMinutes)
                    .InclusiveBetween(MinSlotMinutes, MaxSlotMinutes)
                    .WithMessage($"Slot duration must be between {MinSlotMinutes} and {MaxSlotMinutes} minutes.")
                    .DependentRules(() =>
                    {
                        RuleFor(r => r)
                            .Must(r => SlotCount(r) > 0)
                            .WithMessage("Time range is shorter than the specified slot duration.")
                            .Must(r => SlotCount(r) <= MaxSlotsPerRequest)
                            .WithMessage($"Cannot generate more than {MaxSlotsPerRequest} slots per request.")
                            .When(r => r.SlotDurationMinutes.HasValue);
                    })
                    .When(r => r.SlotDurationMinutes.HasValue);
            });
    }

    private static long SlotCount(ConsultantEndpoints.CreateSlotsRequest r)
        => (long)Math.Floor((r.EndAtUtc - r.StartAtUtc).TotalMinutes / r.SlotDurationMinutes!.Value);
}

public sealed class CreateConsultationRequestValidator : AbstractValidator<ConsultationEndpoints.CreateConsultationRequest>
{
    public CreateConsultationRequestValidator()
    {
        RuleFor(r => r.ConsultantProfileId).NotEmpty().WithMessage("Consultant is required.");
        RuleFor(r => r.DurationHours)
            .InclusiveBetween(ConsultationEndpoints.MinRequestDurationHours, ConsultationEndpoints.MaxRequestDurationHours)
            .WithMessage($"DurationHours must be between {ConsultationEndpoints.MinRequestDurationHours} and {ConsultationEndpoints.MaxRequestDurationHours}.")
            .When(r => r.DurationHours.HasValue);
        RuleFor(r => r.ChiefComplaintAndSymptoms)
            .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("Please describe your main complaint and symptoms.")
            .MaximumLength(4000).WithMessage("The complaint description must be at most 4000 characters.");
        RuleFor(r => r.DependentWeightKg)
            .NotNull().WithMessage("Enter the child's current weight in kilograms.")
            .When(r => r.DependentPatientId.HasValue);
        RuleFor(r => r.DependentWeightKg!.Value)
            .InclusiveBetween(Consultation.MinDependentWeightKg, Consultation.MaxDependentWeightKg)
            .WithName("DependentWeightKg")
            .WithMessage($"The weight must be between {Consultation.MinDependentWeightKg} and {Consultation.MaxDependentWeightKg} kg.")
            .Must(w => decimal.Round(w, 2) == w)
            .WithMessage("The weight can have at most two decimals.")
            .When(r => r.DependentWeightKg.HasValue);
        RuleFor(r => r.DependentWeightKg)
            .Null().WithMessage("A weight is sent only with dependentPatientId.")
            .When(r => !r.DependentPatientId.HasValue);
        RuleFor(r => r.DependentPatientId)
            .NotEqual(Guid.Empty).WithMessage("dependentPatientId must be a valid id.")
            .When(r => r.DependentPatientId.HasValue);
    }
}

public sealed class AcceptConsultationRequestValidator : AbstractValidator<ConsultationEndpoints.AcceptConsultationRequest>
{
    public AcceptConsultationRequestValidator()
    {
        RuleFor(r => r.Fee).GreaterThan(0).WithErrorCode("INVALID_AMOUNT").WithMessage("The consultation fee must be greater than zero.")
            .When(r => r.Fee.HasValue);
    }
}

public sealed class RejectConsultationRequestValidator : AbstractValidator<ConsultationEndpoints.RejectConsultationRequest>
{
    public RejectConsultationRequestValidator()
    {
        RuleFor(r => r.RejectionReason).RequiredReason("Please provide a reason for rejecting the consultation.");
    }
}

public sealed class CancelConsultationRequestValidator : AbstractValidator<ConsultationEndpoints.CancelConsultationRequest>
{
    public CancelConsultationRequestValidator()
    {
        RuleFor(r => r.CancellationReason).RequiredReason("Please provide a cancellation reason.");
    }
}

public sealed class IssuePrescriptionRequestValidator : AbstractValidator<ConsultationEndpoints.IssuePrescriptionRequest>
{
    public IssuePrescriptionRequestValidator()
    {
        RuleFor(r => r.DurationDays).InclusiveBetween(1, 365).WithMessage("Prescription duration must be between 1 and 365 days.");
        RuleFor(r => r.Items)
            .Must(items => items is { Count: > 0 }).WithMessage("Please add at least one item to the prescription.")
            .Must(items => items.Count <= 50).WithMessage("A prescription can include at most 50 items.");
        RuleForEach(r => r.Items).SetValidator(new PrescriptionItemValidator());
        RuleFor(r => r.ClinicalDiagnosisSummary).OptionalText("Clinical diagnosis summary", 4000);
        RuleFor(r => r.InteractionWarnings).OptionalText("Interaction warnings", 4000);
        RuleFor(r => r.DietaryAndLifestyleInstructions).OptionalText("Dietary and lifestyle instructions", 4000);
        RuleFor(r => r.PdfDocumentUrl).OptionalText("PDF document URL", 2048);
    }

    private sealed class PrescriptionItemValidator : AbstractValidator<ConsultationEndpoints.CreatePrescriptionItemRequest>
    {
        public PrescriptionItemValidator()
        {
            RuleFor(i => i.ItemType)
                .Must(t => Enum.TryParse<PrescriptionItemType>(t, true, out var parsed) && Enum.IsDefined(parsed))
                .WithMessage("Item type must be Herb or Medication.");
            RuleFor(i => i.Name).Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("Each prescription item must include a name and dosage.")
                .MaximumLength(256).WithMessage("Item name must be at most 256 characters.");
            RuleFor(i => i.Dosage).Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("Each prescription item must include a name and dosage.")
                .MaximumLength(256).WithMessage("Dosage must be at most 256 characters.");
            RuleFor(i => i.Frequency).OptionalText("Frequency", 256);
            RuleFor(i => i.Duration).OptionalText("Duration", 128);
            RuleFor(i => i.Instructions).OptionalText("Instructions", 1024);
        }
    }
}

public sealed class ProvisionConsultantRequestValidator : AbstractValidator<AdminConsultantEndpoints.ProvisionConsultantRequest>
{
    public ProvisionConsultantRequestValidator()
    {
        RuleFor(r => r.Email).ValidEmail();
        RuleFor(r => r.PhoneNumber).ValidPhone();
        RuleFor(r => r.Password).StrongPassword();
        RuleFor(r => r.FullName).RequiredText("Full name");
        RuleFor(r => r.SyndicateLicenseNumber).RequiredText("Syndicate license number", 128);
        RuleFor(r => r.Specialization).IsInEnum().WithMessage("Specialization is not valid.");
        RuleFor(r => r.ConsultationFee).GreaterThanOrEqualTo(0).WithErrorCode("INVALID_AMOUNT").WithMessage("Consultation fee cannot be negative.");
        RuleFor(r => r.SubscriptionStatus).IsInEnum().WithMessage("Subscription status is not valid.");
        RuleFor(r => r.AccountStatus).IsInEnum().When(r => r.AccountStatus.HasValue).WithMessage("Account status must be Active or Suspended.");
        RuleFor(r => r.CommissionPercent)
            .NotNull().WithMessage("A commission percent (0 to 100) is required: consultants have no default commission rate.")
            .InclusiveBetween(0m, 100m).WithMessage("Commission percent must be between 0 and 100.")
            .Must(p => p is null || decimal.Round(p.Value, 2) == p.Value).WithMessage("Commission percent has at most two decimals.");
        RuleFor(r => r.Bio).OptionalText("Bio", 2048);
        RuleFor(r => r.LicenseDocumentUrl).OptionalText("License document URL", 2048);
        RuleFor(r => r.Reason).OptionalReason();
    }
}

public sealed class UpdateConsultantStatusRequestValidator : AbstractValidator<AdminConsultantEndpoints.UpdateConsultantStatusRequest>
{
    public UpdateConsultantStatusRequestValidator()
    {
        RuleFor(r => r.Status).IsInEnum().WithMessage("Status must be Active or Suspended.");
        RuleFor(r => r.Reason).RequiredReason("A reason is required for consultant status changes.");
    }
}

public sealed class VerifyConsultantRequestValidator : AbstractValidator<AdminConsultantEndpoints.VerifyConsultantRequest>
{
    public VerifyConsultantRequestValidator()
    {
        RuleFor(r => r.Reason).RequiredReason("A reason is required for consultant verification decisions.");
    }
}

public sealed class UpdateConsultantSubscriptionRequestValidator : AbstractValidator<AdminConsultantEndpoints.UpdateConsultantSubscriptionRequest>
{
    public UpdateConsultantSubscriptionRequestValidator()
    {
        RuleFor(r => r.SubscriptionStatus).IsInEnum().WithMessage("Subscription status is not valid.");
        RuleFor(r => r.Reason).RequiredReason("A reason is required for subscription updates.");
    }
}
