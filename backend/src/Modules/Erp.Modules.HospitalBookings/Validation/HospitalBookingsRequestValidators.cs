using System.Text.RegularExpressions;
using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Validation;
using FluentValidation;

namespace Erp.Modules.HospitalBookings.Validation;

public sealed class CreateHospitalCenterRequestValidator : AbstractValidator<CreateHospitalCenterRequest>
{
    // TenantId is required only for a SuperAdmin caller; the handler enforces that role-dependent rule.
    public CreateHospitalCenterRequestValidator()
    {
        RuleFor(r => r.Name).Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("Hospital or center name is required.")
            .MaximumLength(256).WithMessage("Hospital or center name must be at most 256 characters.");
        RuleFor(r => r.CenterType).IsInEnum().WithMessage("Center type is not valid.");
        RuleFor(r => r.Address).OptionalText("Address", 512);
        RuleFor(r => r.Phone!).ValidPhone().When(r => !string.IsNullOrWhiteSpace(r.Phone));
    }
}

public sealed class UpdateHospitalSettingsRequestValidator : AbstractValidator<UpdateHospitalSettingsRequest>
{
    public UpdateHospitalSettingsRequestValidator()
    {
        RuleFor(r => r.Reason).OptionalReason();
    }
}

public sealed class UpdateTenantSettingsRequestValidator : AbstractValidator<UpdateTenantSettingsRequest>
{
    public UpdateTenantSettingsRequestValidator()
    {
        RuleFor(r => r.Reason).OptionalReason();
    }
}

public sealed class CreateDepartmentRequestValidator : AbstractValidator<CreateDepartmentRequest>
{
    private const string Required = "Department name and specialty are required.";

    public CreateDepartmentRequestValidator()
    {
        RuleFor(r => r.Name).Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage(Required)
            .MaximumLength(256).WithMessage("Department name must be at most 256 characters.");
        RuleFor(r => r.Specialty).Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage(Required)
            .MaximumLength(128).WithMessage("Specialty must be at most 128 characters.");
        RuleFor(r => r.RoomNumber).OptionalText("Room number", 64);
    }
}

public sealed class CreateScheduleSlotsRequestValidator : AbstractValidator<CreateScheduleSlotsRequest>
{
    public const int MinSlotMinutes = 5;
    public const int MaxSlotMinutes = 480;
    public const int MaxSlotsPerRequest = 200;
    private const string DoctorRequired = "Doctor user ID, doctor name, and specialty are required.";

    public CreateScheduleSlotsRequestValidator()
    {
        RuleFor(r => r.HospitalCenterId).NotEmpty().WithMessage("Hospital center is required.");
        RuleFor(r => r.DepartmentId).NotEmpty().WithMessage("Department is required.");
        RuleFor(r => r.DoctorUserId).NotEmpty().WithMessage(DoctorRequired);
        RuleFor(r => r.DoctorName).Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage(DoctorRequired)
            .MaximumLength(256).WithMessage("Doctor name must be at most 256 characters.");
        RuleFor(r => r.Specialty).Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage(DoctorRequired)
            .MaximumLength(128).WithMessage("Specialty must be at most 128 characters.");
        RuleFor(r => r.ConsultationFee).GreaterThanOrEqualTo(0).WithErrorCode("INVALID_AMOUNT").WithMessage("Consultation fee cannot be negative.")
            .When(r => r.ConsultationFee.HasValue);
        RuleFor(r => r)
            .Must(r => r.StartAtUtc < r.EndAtUtc && r.StartAtUtc > DateTimeOffset.UtcNow)
            .WithMessage("Schedule slots must have a valid future time range.")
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

    private static long SlotCount(CreateScheduleSlotsRequest r)
        => (long)Math.Floor((r.EndAtUtc - r.StartAtUtc).TotalMinutes / r.SlotDurationMinutes!.Value);
}

public sealed class AssignCareTeamNurseRequestValidator : AbstractValidator<AssignCareTeamNurseRequest>
{
    public AssignCareTeamNurseRequestValidator()
    {
        RuleFor(r => r.NurseUserId).NotEmpty().WithMessage("nurseUserId is required.");
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }
}

public sealed class CreateOnlineBookingRequestValidator : AbstractValidator<CreateOnlineBookingRequest>
{
    public const int MaxPatientNotesLength = 1000;

    public CreateOnlineBookingRequestValidator()
    {
        RuleFor(r => r.ScheduleSlotId).NotEmpty().WithMessage("Schedule slot is required.");
        RuleFor(r => r.PatientNotes)
            .Must(v => (v?.Trim().Length ?? 0) <= MaxPatientNotesLength)
            .WithMessage($"Patient notes cannot exceed {MaxPatientNotesLength} characters.");
        RuleFor(r => r.ReferralSourceType).OptionalText("Referral source type", 64);
        RuleFor(r => r.ReferralNotes).OptionalText("Referral notes", 1024);
    }
}

public sealed class CreateWalkInBookingRequestValidator : AbstractValidator<CreateWalkInBookingRequest>
{
    public CreateWalkInBookingRequestValidator()
    {
        RuleFor(r => r.PatientId).NotEmpty().WithMessage("Patient is required.");
        RuleFor(r => r.PaymentMethod)
            .Must(m => m is BookingPaymentMethod.Cash or BookingPaymentMethod.Card or BookingPaymentMethod.POS)
            .WithMessage("Walk-in payment method must be Cash, Card, or POS.");
        RuleFor(r => r.Fee).GreaterThanOrEqualTo(0).WithErrorCode("INVALID_AMOUNT").WithMessage("Walk-in fee cannot be negative.")
            .When(r => r.Fee.HasValue);
        RuleFor(r => r.Priority).IsInEnum().WithMessage("Priority is not valid.");
        RuleFor(r => r)
            .Must(r => r.HospitalCenterId is { } center && center != Guid.Empty &&
                       r.DepartmentId is { } department && department != Guid.Empty &&
                       r.DoctorUserId is { } doctor && doctor != Guid.Empty &&
                       r.ScheduledStartUtc is { } start && r.ScheduledEndUtc is { } end && start < end)
            .WithMessage("HospitalCenterId, DepartmentId, DoctorUserId, and valid ScheduledStartUtc/ScheduledEndUtc are required when ScheduleSlotId is omitted.")
            .When(r => r.ScheduleSlotId is null);
        RuleFor(r => r.DoctorName).OptionalText("Doctor name", 256);
        RuleFor(r => r.Specialty).OptionalText("Specialty", 128);
        RuleFor(r => r.ReferralSourceType).OptionalText("Referral source type", 64);
        RuleFor(r => r.ReferralNotes).OptionalText("Referral notes", 1024);
        RuleFor(r => r.Id).NotEqual(Guid.Empty).WithMessage("A client-generated booking id cannot be empty.");
        RuleFor(r => r.ProvisionalReceiptReference).OptionalText("Provisional receipt reference", 64);
    }
}

public sealed class RescheduleBookingRequestValidator : AbstractValidator<RescheduleBookingRequest>
{
    public RescheduleBookingRequestValidator()
    {
        RuleFor(r => r.NewScheduleSlotId).NotEmpty().WithMessage("New schedule slot is required.");
        RuleFor(r => r.Reason).RequiredReason("A reschedule reason is required.");
    }
}

public sealed class SwapBookingsRequestValidator : AbstractValidator<SwapBookingsRequest>
{
    public SwapBookingsRequestValidator()
    {
        RuleFor(r => r.FirstBookingId).NotEmpty().WithMessage("First booking is required.");
        RuleFor(r => r.SecondBookingId).NotEmpty().WithMessage("Second booking is required.")
            .NotEqual(r => r.FirstBookingId).WithMessage("Cannot swap a booking with itself.");
        RuleFor(r => r.Reason).RequiredReason("A swap reason is required.");
    }
}

public sealed class CancelBookingRequestValidator : AbstractValidator<CancelBookingRequest>
{
    public CancelBookingRequestValidator()
    {
        RuleFor(r => r)
            .Must(r => !string.IsNullOrWhiteSpace(r.CancellationReason) || !string.IsNullOrWhiteSpace(r.Reason))
            .WithMessage("Please provide a cancellation reason.");
        RuleFor(r => r.CancellationReason).OptionalText("Cancellation reason", 1000);
        RuleFor(r => r.Reason).OptionalText("Reason", 1000);
    }
}

public sealed class DeskRefundRequestValidator : AbstractValidator<DeskRefundRequest>
{
    public DeskRefundRequestValidator()
    {
        RuleFor(r => r.ApprovalCode).OptionalText("Approval code", 16);
    }
}

public sealed class CompleteVisitRequestValidator : AbstractValidator<CompleteVisitRequest>
{
    public CompleteVisitRequestValidator()
    {
        RuleFor(r => r.Diagnosis).Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("Diagnosis is required to record a clinical visit.")
            .MaximumLength(1024).WithMessage("Diagnosis must be at most 1024 characters.");
        RuleFor(r => r.DiagnosisCode)
            .Must(code => Icd10.IsValid(code)).WithMessage("Diagnosis code must be a valid ICD-10 code (for example J20.9).")
            .When(r => !string.IsNullOrWhiteSpace(r.DiagnosisCode));
        RuleFor(r => r.ChiefComplaint).OptionalText("Chief complaint", 2048);
        RuleFor(r => r.ClinicalNotes).OptionalText("Clinical notes", 8000);
        RuleFor(r => r.VitalsJson)
            .Must(CommonRules.IsJsonOrEmpty).WithErrorCode("INVALID_DATA_FORMAT").WithMessage("The submitted data format is invalid.");
        RuleFor(r => r.GeneralInstructions).OptionalText("General instructions", 2048);
        RuleFor(r => r.PrescriptionItems)
            .Must(items => items is null || items.Count <= 50).WithMessage("A prescription can include at most 50 items.");
        RuleForEach(r => r.PrescriptionItems)
            .SetValidator(new PrescriptionItemInputValidator("Each prescription item must include medication name and dosage."));
        RuleFor(r => r.PrescriptionItems)
            .Must(items => items!.Where(i => i?.Id is not null).Select(i => i.Id).Distinct().Count() == items!.Count(i => i?.Id is not null))
            .WithMessage("Client-generated prescription item ids must be unique.")
            .When(r => r.PrescriptionItems is not null);
        RuleFor(r => r.VisitId).NotEqual(Guid.Empty).WithMessage("A client-generated visit id cannot be empty.");
    }
}

public sealed class PrescriptionItemInputValidator : AbstractValidator<PrescriptionItemInput>
{
    public PrescriptionItemInputValidator()
        : this("Medication name and dosage are required.")
    {
    }

    public PrescriptionItemInputValidator(string requiredMessage)
    {
        RuleFor(i => i.MedicationName).Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage(requiredMessage)
            .MaximumLength(256).WithMessage("Medication name must be at most 256 characters.");
        RuleFor(i => i.Dosage).Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage(requiredMessage)
            .MaximumLength(256).WithMessage("Dosage must be at most 256 characters.");
        RuleFor(i => i.Frequency).OptionalText("Frequency", 256);
        RuleFor(i => i.Duration).OptionalText("Duration", 128);
        RuleFor(i => i.Instructions).OptionalText("Instructions", 1024);
        RuleFor(i => i.Id).NotEqual(Guid.Empty).WithMessage("A client-generated item id cannot be empty.");
    }
}

public sealed class ResearchAnalyticsQueryValidator : AbstractValidator<ResearchAnalyticsQuery>
{
    public const int MaxRangeDays = 366;
    private const string RangeCode = "INVALID_DATE_RANGE";

    public ResearchAnalyticsQueryValidator()
    {
        RuleFor(r => r)
            .Must(r => r.From.HasValue && r.To.HasValue).WithErrorCode(RangeCode)
            .WithMessage("Both from and to are required for research analytics.")
            .Must(r => r.From < r.To).WithErrorCode(RangeCode)
            .WithMessage("The from date must be before the to date.")
            .Must(r => r.To!.Value - r.From!.Value <= TimeSpan.FromDays(MaxRangeDays)).WithErrorCode(RangeCode)
            .WithMessage($"The date range cannot exceed {MaxRangeDays} days.");
        RuleFor(r => r)
            .Must(r => r.HospitalCenterId is null && r.Specialty is null && r.BookingType is null)
            .WithMessage("Research analytics no longer take the hospitalCenterId, specialty or bookingType filters; use the hospital.research report.");
    }
}

public static partial class Icd10
{
    // Category letter (U is reserved), two characters, then an optional dot and up to four subcategory characters.
    public static bool IsValid(string? code)
        => code is not null && Pattern().IsMatch(Normalize(code));

    public static string Normalize(string code) => code.Trim().ToUpperInvariant();

    [GeneratedRegex("^[A-TV-Z][0-9][0-9AB](\\.[0-9A-Z]{1,4})?$")]
    private static partial Regex Pattern();
}
