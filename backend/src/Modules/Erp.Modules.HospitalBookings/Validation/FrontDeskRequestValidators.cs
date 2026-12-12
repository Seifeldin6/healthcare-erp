using Erp.Modules.HospitalBookings.Endpoints;
using Erp.Modules.HospitalBookings.Entities;
using Erp.SharedKernel.Validation;
using FluentValidation;

namespace Erp.Modules.HospitalBookings.Validation;

public sealed class SetWorkingHoursRequestValidator : AbstractValidator<SetWorkingHoursRequest>
{
    public SetWorkingHoursRequestValidator()
    {
        RuleFor(r => r.HospitalCenterId).NotEmpty().WithMessage("hospitalCenterId is required.");
        RuleFor(r => r.Days).NotNull().WithMessage("days is required (an empty list removes the restriction).")
            .Must(d => d is null || d.Count <= 28).WithMessage("At most 28 intervals per week.");
        RuleForEach(r => r.Days).ChildRules(day =>
        {
            day.RuleFor(d => d.DayOfWeek).IsInEnum().WithMessage("Day of week is not valid.");
            day.RuleFor(d => d).Must(d => d.End > d.Start).WithName("end").WithMessage("Working hours must end after they start.");
        });
        RuleFor(r => r.Days)
            .Must(days => days is null || !days.GroupBy(d => d.DayOfWeek).Any(g => g.OrderBy(d => d.Start).Zip(g.OrderBy(d => d.Start).Skip(1)).Any(p => p.Second.Start < p.First.End)))
            .WithMessage("Working hours of the same day must not overlap.");
    }
}

public sealed class SetFollowUpPolicyRequestValidator : AbstractValidator<SetFollowUpPolicyRequest>
{
    public SetFollowUpPolicyRequestValidator()
    {
        RuleFor(r => r.FreeFollowUpDays).InclusiveBetween(0, 90).WithMessage("The free follow-up window must be between 0 and 90 days.");
    }
}

public sealed class CreateScheduleBlockRequestValidator : AbstractValidator<CreateScheduleBlockRequest>
{
    public CreateScheduleBlockRequestValidator()
    {
        RuleFor(r => r.Kind).IsInEnum().WithMessage("Kind must be Vacation or Holiday.");
        RuleFor(r => r.Reason).RequiredReason("A reason is required for a vacation or holiday.");
        RuleFor(r => r).Must(r => r.EndUtc > r.StartUtc).WithName("endUtc").WithMessage("The end must be after the start.");
        RuleFor(r => r).Must(r => r.EndUtc - r.StartUtc <= TimeSpan.FromDays(366)).WithName("endUtc").WithMessage("A block can last at most 366 days.");
        RuleFor(r => r.DoctorUserId).NotNull().When(r => r.Kind == ScheduleBlockKind.Vacation).WithMessage("A vacation needs doctorUserId.");
        RuleFor(r => r.DoctorUserId).Null().When(r => r.Kind == ScheduleBlockKind.Holiday).WithMessage("A holiday applies to a branch or the whole tenant, not to one doctor.");
    }
}

public sealed class OpenCashDrawerShiftRequestValidator : AbstractValidator<OpenCashDrawerShiftRequest>
{
    public OpenCashDrawerShiftRequestValidator()
    {
        RuleFor(r => r.HospitalCenterId).NotEmpty().WithMessage("hospitalCenterId is required.");
        RuleFor(r => r.OpeningBalance).GreaterThanOrEqualTo(0).WithErrorCode("INVALID_AMOUNT").WithMessage("The opening balance cannot be negative.")
            .LessThan(100_000_000).WithErrorCode("INVALID_AMOUNT").WithMessage("The opening balance is too large.");
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }
}

public sealed class CloseCashDrawerShiftRequestValidator : AbstractValidator<CloseCashDrawerShiftRequest>
{
    public CloseCashDrawerShiftRequestValidator()
    {
        RuleFor(r => r.CountedCash).GreaterThanOrEqualTo(0).WithErrorCode("INVALID_AMOUNT").WithMessage("The counted cash cannot be negative.")
            .LessThan(100_000_000).WithErrorCode("INVALID_AMOUNT").WithMessage("The counted cash is too large.");
        RuleFor(r => r.Notes).OptionalText("Notes", 1000);
    }
}

public sealed class QrCheckInRequestValidator : AbstractValidator<QrCheckInRequest>
{
    public QrCheckInRequestValidator()
    {
        RuleFor(r => r.Token).NotEmpty().WithMessage("token is required.").MaximumLength(1024).WithMessage("token is too long.");
    }
}

public sealed class BookingLinkRequestValidator : AbstractValidator<BookingLinkRequest>
{
    public BookingLinkRequestValidator()
    {
        RuleFor(r => r.Token).NotEmpty().WithMessage("token is required.").MaximumLength(1024).WithMessage("token is too long.");
        RuleFor(r => r.Reason).OptionalText("Reason", 500);
    }
}

public sealed class JoinWaitlistRequestValidator : AbstractValidator<JoinWaitlistRequest>
{
    public JoinWaitlistRequestValidator()
    {
        RuleFor(r => r.HospitalCenterId).NotEmpty().WithMessage("hospitalCenterId is required.");
        RuleFor(r => r.DoctorUserId).NotEmpty().WithMessage("doctorUserId is required.");
        RuleFor(r => r.Date)
            .Must(d => d >= DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)) && d <= DateOnly.FromDateTime(DateTime.UtcNow.AddDays(180)))
            .WithMessage("The date must be today or within the next 180 days.");
    }
}

public sealed class SubmitFeedbackRequestValidator : AbstractValidator<SubmitFeedbackRequest>
{
    public SubmitFeedbackRequestValidator()
    {
        RuleFor(r => r.Rating).InclusiveBetween(1, 5).WithMessage("The rating must be between 1 and 5.");
        RuleFor(r => r.Comment).OptionalText("Comment", 1000);
    }
}
