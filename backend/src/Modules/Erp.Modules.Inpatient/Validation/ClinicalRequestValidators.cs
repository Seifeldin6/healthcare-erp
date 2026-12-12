using Erp.Modules.Inpatient.Endpoints;
using Erp.Modules.Inpatient.Entities;
using Erp.SharedKernel.Validation;
using FluentValidation;

namespace Erp.Modules.Inpatient.Validation;

// Shape only: plausible physiological ranges catch typing errors (a pulse of 800), not clinical judgment.
public sealed class RecordVitalsRequestValidator : AbstractValidator<RecordVitalsRequest>
{
    public RecordVitalsRequestValidator()
    {
        RuleFor(r => r.RespirationRate).InclusiveBetween(0, 80).When(r => r.RespirationRate.HasValue).WithMessage("respirationRate must be 0 to 80 per minute.");
        RuleFor(r => r.SpO2).InclusiveBetween(40, 100).When(r => r.SpO2.HasValue).WithMessage("spO2 must be 40 to 100 percent.");
        RuleFor(r => r.SpO2Scale).IsInEnum().When(r => r.SpO2Scale.HasValue).WithMessage("spO2Scale is not valid.");
        RuleFor(r => r.OxygenFlowLitresPerMinute).InclusiveBetween(0m, 80m).When(r => r.OxygenFlowLitresPerMinute.HasValue).WithMessage("oxygenFlowLitresPerMinute must be 0 to 80.");
        RuleFor(r => r.OxygenDevice).OptionalText("oxygenDevice", 100);
        RuleFor(r => r.SystolicPressure).InclusiveBetween(30, 300).When(r => r.SystolicPressure.HasValue).WithMessage("systolicPressure must be 30 to 300 mmHg.");
        RuleFor(r => r.DiastolicPressure).InclusiveBetween(10, 200).When(r => r.DiastolicPressure.HasValue).WithMessage("diastolicPressure must be 10 to 200 mmHg.");
        RuleFor(r => r.Pulse).InclusiveBetween(10, 300).When(r => r.Pulse.HasValue).WithMessage("pulse must be 10 to 300 per minute.");
        RuleFor(r => r.Consciousness).IsInEnum().When(r => r.Consciousness.HasValue).WithMessage("consciousness is not valid.");
        RuleFor(r => r.TemperatureCelsius).InclusiveBetween(25m, 45m).When(r => r.TemperatureCelsius.HasValue).WithMessage("temperatureCelsius must be 25 to 45.");
        RuleFor(r => r.PainScore).InclusiveBetween(0, 10).When(r => r.PainScore.HasValue).WithMessage("painScore must be 0 to 10.");
        RuleFor(r => r.BloodGlucose).InclusiveBetween(0m, 2000m).When(r => r.BloodGlucose.HasValue).WithMessage("bloodGlucose must be 0 to 2000 mg/dL.");
        RuleFor(r => r.WeightKg).InclusiveBetween(0.2m, 500m).When(r => r.WeightKg.HasValue).WithMessage("weightKg must be 0.2 to 500.");
        RuleFor(r => r.TakenAtUtc).Must(t => t is null || t <= DateTimeOffset.UtcNow.AddMinutes(10)).WithMessage("takenAtUtc cannot be in the future.");
        RuleFor(r => r).Must(r => r.CorrectionKind == ClinicalCorrectionKind.EnteredInError || HasAnyValue(r))
            .WithName("values").WithMessage("At least one observation is required.");
        RuleFor(r => r.CorrectionKind).NotNull().When(r => r.CorrectsRecordId.HasValue).WithMessage("correctionKind is required with correctsRecordId.");
        RuleFor(r => r.CorrectionReason).Must(v => !string.IsNullOrWhiteSpace(v)).When(r => r.CorrectsRecordId.HasValue).WithMessage("correctionReason is required with correctsRecordId.");
        RuleFor(r => r.CorrectionReason).OptionalText("correctionReason", 1000);
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }

    private static bool HasAnyValue(RecordVitalsRequest r)
        => r.RespirationRate.HasValue || r.SpO2.HasValue || r.OnOxygen.HasValue || r.SystolicPressure.HasValue || r.DiastolicPressure.HasValue ||
           r.Pulse.HasValue || r.Consciousness.HasValue || r.TemperatureCelsius.HasValue || r.PainScore.HasValue || r.BloodGlucose.HasValue || r.WeightKg.HasValue;
}

public sealed class AcknowledgeAlertRequestValidator : AbstractValidator<AcknowledgeAlertRequest>
{
    public AcknowledgeAlertRequestValidator()
    {
        RuleFor(r => r.ResponseNote).OptionalText("responseNote", 2000);
    }
}

public sealed class EarlyWarningExclusionRequestValidator : AbstractValidator<EarlyWarningExclusionRequest>
{
    public EarlyWarningExclusionRequestValidator()
    {
        RuleFor(r => r.Reason).OptionalText("reason", 1000);
    }
}

public sealed class CreateMedicationOrderRequestValidator : AbstractValidator<CreateMedicationOrderRequest>
{
    public CreateMedicationOrderRequestValidator()
    {
        RuleFor(r => r.DrugName).RequiredText("drugName");
        RuleFor(r => r.DrugCatalogCode).OptionalText("drugCatalogCode", 64);
        RuleFor(r => r.DoseAmount).GreaterThan(0m).LessThanOrEqualTo(1_000_000m).WithMessage("doseAmount must be positive.");
        RuleFor(r => r.DoseUnit).RequiredText("doseUnit", 20);
        RuleFor(r => r.Route).IsInEnum().WithMessage("route is not valid.");
        RuleFor(r => r.ScheduleType).IsInEnum().WithMessage("scheduleType is not valid.");
        RuleFor(r => r.TimesOfDay).Must(t => t is not null && t.Count is > 0 and <= 24 && t.All(InpatientRules.IsLocalTime))
            .When(r => r.ScheduleType == MedicationScheduleType.Scheduled && r.IntervalHours is null)
            .WithMessage("A scheduled order needs timesOfDay (1 to 24 local times, HH:mm) or intervalHours.");
        RuleFor(r => r.TimesOfDay).Must(t => t is null || t.Count == 0)
            .When(r => r.ScheduleType != MedicationScheduleType.Scheduled || r.IntervalHours is not null)
            .WithMessage("timesOfDay is used only by a scheduled order without intervalHours.");
        RuleFor(r => r.IntervalHours).InclusiveBetween(1, 168).When(r => r.IntervalHours.HasValue).WithMessage("intervalHours must be 1 to 168.");
        RuleFor(r => r.IntervalHours).Null().When(r => r.ScheduleType != MedicationScheduleType.Scheduled).WithMessage("intervalHours is used only by a scheduled order.");
        RuleFor(r => r.PrnMinIntervalMinutes).NotNull().InclusiveBetween(1, 10080).When(r => r.ScheduleType == MedicationScheduleType.Prn)
            .WithMessage("A PRN order needs prnMinIntervalMinutes (1 to 10080).");
        RuleFor(r => r.PrnMaxDosesPer24Hours).NotNull().InclusiveBetween(1, 48).When(r => r.ScheduleType == MedicationScheduleType.Prn)
            .WithMessage("A PRN order needs prnMaxDosesPer24Hours (1 to 48).");
        RuleFor(r => r.EndAtUtc).Must((r, end) => end is null || end > (r.StartAtUtc ?? DateTimeOffset.UtcNow)).WithMessage("endAtUtc must be after the start.");
        RuleFor(r => r.Instructions).OptionalText("instructions", 2000);
        RuleFor(r => r.PriceListCode).Matches(InpatientRules.CodePattern).When(r => !string.IsNullOrWhiteSpace(r.PriceListCode))
            .WithMessage("priceListCode must be 1 to 50 letters, digits, '_', '.' or '-'.");
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }
}

public sealed class DiscontinueOrderRequestValidator : AbstractValidator<DiscontinueOrderRequest>
{
    public DiscontinueOrderRequestValidator()
    {
        RuleFor(r => r.Reason).RequiredReason("A reason is required.");
    }
}

public sealed class RecordAdministrationRequestValidator : AbstractValidator<RecordAdministrationRequest>
{
    public RecordAdministrationRequestValidator()
    {
        RuleFor(r => r.MedicationOrderId).NotEmpty().WithMessage("medicationOrderId is required.");
        RuleFor(r => r.Outcome).IsInEnum().WithMessage("outcome is not valid.");
        RuleFor(r => r.OutcomeReason).Must(v => !string.IsNullOrWhiteSpace(v)).When(r => r.Outcome is AdministrationOutcome.Held or AdministrationOutcome.Refused or AdministrationOutcome.NotAvailable)
            .WithMessage("outcomeReason is required when the dose was not given.");
        RuleFor(r => r.OutcomeReason).OptionalText("outcomeReason", 1000);
        RuleFor(r => r.AmountGiven).GreaterThan(0m).When(r => r.AmountGiven.HasValue).WithMessage("amountGiven must be positive.");
        RuleFor(r => r.Unit).OptionalText("unit", 20);
        RuleFor(r => r.Route).IsInEnum().When(r => r.Route.HasValue).WithMessage("route is not valid.");
        RuleFor(r => r.Site).OptionalText("site", 100);
        RuleFor(r => r.AdministeredAtUtc).Must(t => t is null || t <= DateTimeOffset.UtcNow.AddMinutes(10)).WithMessage("administeredAtUtc cannot be in the future.");
        RuleFor(r => r.DuplicateReason).Must(v => !string.IsNullOrWhiteSpace(v)).When(r => r.AcknowledgeDuplicate).WithMessage("duplicateReason is required with acknowledgeDuplicate.");
        RuleFor(r => r.DuplicateReason).OptionalText("duplicateReason", 1000);
        RuleFor(r => r.CorrectionKind).NotNull().When(r => r.CorrectsRecordId.HasValue).WithMessage("correctionKind is required with correctsRecordId.");
        RuleFor(r => r.CorrectionReason).Must(v => !string.IsNullOrWhiteSpace(v)).When(r => r.CorrectsRecordId.HasValue).WithMessage("correctionReason is required with correctsRecordId.");
        RuleFor(r => r.CorrectionReason).OptionalText("correctionReason", 1000);
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }
}

public sealed class WriteClinicalNoteRequestValidator : AbstractValidator<WriteClinicalNoteRequest>
{
    public WriteClinicalNoteRequestValidator()
    {
        RuleFor(r => r.Kind).IsInEnum().WithMessage("kind is not valid.");
        RuleFor(r => r.Text).RequiredText("text", 8000);
        RuleFor(r => r.CorrectionKind).NotNull().When(r => r.CorrectsRecordId.HasValue).WithMessage("correctionKind is required with correctsRecordId.");
        RuleFor(r => r.CorrectionReason).Must(v => !string.IsNullOrWhiteSpace(v)).When(r => r.CorrectsRecordId.HasValue).WithMessage("correctionReason is required with correctsRecordId.");
        RuleFor(r => r.CorrectionReason).OptionalText("correctionReason", 1000);
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }
}

public sealed class HandoverEntryRequestValidator : AbstractValidator<HandoverEntryRequest>
{
    public HandoverEntryRequestValidator()
    {
        RuleFor(r => r.AdmissionId).NotEmpty().WithMessage("admissionId is required.");
        RuleFor(r => r.Situation).OptionalText("situation", 4000);
        RuleFor(r => r.Background).OptionalText("background", 4000);
        RuleFor(r => r.Assessment).OptionalText("assessment", 4000);
        RuleFor(r => r.Recommendation).OptionalText("recommendation", 4000);
    }
}

public sealed class StartHandoverRequestValidator : AbstractValidator<StartHandoverRequest>
{
    public StartHandoverRequestValidator()
    {
        RuleFor(r => r.WardId).NotEmpty().WithMessage("wardId is required.");
        RuleFor(r => r.ShiftCode).RequiredText("shiftCode", 20);
        RuleFor(r => r.ReceivingNurseUserId).NotEmpty().WithMessage("receivingNurseUserId is required.");
        RuleFor(r => r.Entries).NotNull().Must(e => e is not null && e.Count <= 100 && e.Select(x => x.AdmissionId).Distinct().Count() == e.Count)
            .WithMessage("entries must list each admission at most once (at most 100).");
        RuleForEach(r => r.Entries).SetValidator(new HandoverEntryRequestValidator());
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }
}

public sealed class ReplaceHandoverEntriesRequestValidator : AbstractValidator<ReplaceHandoverEntriesRequest>
{
    public ReplaceHandoverEntriesRequestValidator()
    {
        RuleFor(r => r.Entries).NotNull().Must(e => e is not null && e.Count <= 100 && e.Select(x => x.AdmissionId).Distinct().Count() == e.Count)
            .WithMessage("entries must list each admission at most once (at most 100).");
        RuleForEach(r => r.Entries).SetValidator(new HandoverEntryRequestValidator());
    }
}

public sealed class AcknowledgeHandoverRequestValidator : AbstractValidator<AcknowledgeHandoverRequest>
{
    public AcknowledgeHandoverRequestValidator()
    {
        RuleFor(r => r.Note).OptionalText("note", 2000);
    }
}

public sealed class RecordProcedureRequestValidator : AbstractValidator<RecordProcedureRequest>
{
    public RecordProcedureRequestValidator()
    {
        RuleFor(r => r.ServiceCode).Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("serviceCode is required.")
            .Matches(InpatientRules.CodePattern).WithMessage("serviceCode must be 1 to 50 letters, digits, '_', '.' or '-'.");
        RuleFor(r => r.PerformedAtUtc).Must(t => t is null || t <= DateTimeOffset.UtcNow.AddMinutes(10)).WithMessage("performedAtUtc cannot be in the future.");
        RuleFor(r => r.Notes).OptionalText("notes", 4000);
        RuleFor(r => r.CorrectionKind).NotNull().When(r => r.CorrectsRecordId.HasValue).WithMessage("correctionKind is required with correctsRecordId.");
        RuleFor(r => r.CorrectionReason).Must(v => !string.IsNullOrWhiteSpace(v)).When(r => r.CorrectsRecordId.HasValue).WithMessage("correctionReason is required with correctsRecordId.");
        RuleFor(r => r.CorrectionReason).OptionalText("correctionReason", 1000);
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }
}

public sealed class RecordConsumableRequestValidator : AbstractValidator<RecordConsumableRequest>
{
    public RecordConsumableRequestValidator()
    {
        RuleFor(r => r.ServiceCode).Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("serviceCode is required.")
            .Matches(InpatientRules.CodePattern).WithMessage("serviceCode must be 1 to 50 letters, digits, '_', '.' or '-'.");
        RuleFor(r => r.Quantity).GreaterThan(0m).LessThanOrEqualTo(10_000m).WithMessage("quantity must be positive (at most 10000).");
        RuleFor(r => r.UsedAtUtc).Must(t => t is null || t <= DateTimeOffset.UtcNow.AddMinutes(10)).WithMessage("usedAtUtc cannot be in the future.");
        RuleFor(r => r.CorrectionKind).NotNull().When(r => r.CorrectsRecordId.HasValue).WithMessage("correctionKind is required with correctsRecordId.");
        RuleFor(r => r.CorrectionReason).Must(v => !string.IsNullOrWhiteSpace(v)).When(r => r.CorrectsRecordId.HasValue).WithMessage("correctionReason is required with correctsRecordId.");
        RuleFor(r => r.CorrectionReason).OptionalText("correctionReason", 1000);
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }
}

public sealed class CreateWardTaskRequestValidator : AbstractValidator<CreateWardTaskRequest>
{
    public CreateWardTaskRequestValidator()
    {
        RuleFor(r => r.Title).RequiredText("title");
        RuleFor(r => r.Details).OptionalText("details", 2000);
        RuleFor(r => r.ShiftCode).OptionalText("shiftCode", 20);
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }
}

public sealed class CancelWardTaskRequestValidator : AbstractValidator<CancelWardTaskRequest>
{
    public CancelWardTaskRequestValidator()
    {
        RuleFor(r => r.Reason).RequiredReason("A reason is required.");
    }
}

public sealed class ReviewSafetyFlagRequestValidator : AbstractValidator<ReviewSafetyFlagRequest>
{
    public ReviewSafetyFlagRequestValidator()
    {
        RuleFor(r => r.Outcome).RequiredText("outcome", 2000);
    }
}
