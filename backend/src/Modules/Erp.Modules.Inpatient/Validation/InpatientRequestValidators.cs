using System.Globalization;
using Erp.Modules.Inpatient.Endpoints;
using Erp.SharedKernel.Validation;
using FluentValidation;

namespace Erp.Modules.Inpatient.Validation;

public static class InpatientRules
{
    public const string CodePattern = "^[A-Za-z0-9][A-Za-z0-9_.-]{0,49}$";
    public const string IcdPattern = "^[A-Za-z][0-9][0-9A-Za-z](\\.[0-9A-Za-z]{1,4})?$";
    public const decimal MaxAmount = 10_000_000m;

    public static bool IsLocalTime(string? value)
        => TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
}

public sealed class CreateRoomTypeRequestValidator : AbstractValidator<CreateRoomTypeRequest>
{
    public CreateRoomTypeRequestValidator()
    {
        RuleFor(r => r.Code).Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("Code is required.")
            .Matches(InpatientRules.CodePattern).WithMessage("Code must be 1 to 50 letters, digits, '_', '.' or '-'.");
        RuleFor(r => r.Name).RequiredText("Name");
        RuleFor(r => r.ElectiveDepositAmount).InclusiveBetween(0.01m, InpatientRules.MaxAmount).When(r => r.ElectiveDepositAmount.HasValue)
            .WithErrorCode("INVALID_AMOUNT").WithMessage("The elective deposit must be positive.");
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }
}

public sealed class UpdateRoomTypeRequestValidator : AbstractValidator<UpdateRoomTypeRequest>
{
    public UpdateRoomTypeRequestValidator()
    {
        RuleFor(r => r.Name).RequiredText("Name");
        RuleFor(r => r.ElectiveDepositAmount).InclusiveBetween(0.01m, InpatientRules.MaxAmount).When(r => r.ElectiveDepositAmount.HasValue)
            .WithErrorCode("INVALID_AMOUNT").WithMessage("The elective deposit must be positive.");
    }
}

public sealed class CreateWardRequestValidator : AbstractValidator<CreateWardRequest>
{
    public CreateWardRequestValidator()
    {
        RuleFor(r => r.BranchId).NotEmpty().WithMessage("branchId is required.");
        RuleFor(r => r.Code).Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("Code is required.")
            .Matches(InpatientRules.CodePattern).WithMessage("Code must be 1 to 50 letters, digits, '_', '.' or '-'.");
        RuleFor(r => r.Name).RequiredText("Name");
        RuleFor(r => r.WardType).IsInEnum().WithMessage("Ward type is not valid.");
        RuleFor(r => r.GenderPolicy).IsInEnum().WithMessage("Gender policy is not valid.");
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }
}

public sealed class UpdateWardRequestValidator : AbstractValidator<UpdateWardRequest>
{
    public UpdateWardRequestValidator()
    {
        RuleFor(r => r.Name).RequiredText("Name");
        RuleFor(r => r.WardType).IsInEnum().WithMessage("Ward type is not valid.");
        RuleFor(r => r.GenderPolicy).IsInEnum().WithMessage("Gender policy is not valid.");
    }
}

public sealed class CreateRoomRequestValidator : AbstractValidator<CreateRoomRequest>
{
    public CreateRoomRequestValidator()
    {
        RuleFor(r => r.Code).Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("Code is required.")
            .Matches(InpatientRules.CodePattern).WithMessage("Code must be 1 to 50 letters, digits, '_', '.' or '-'.");
        RuleFor(r => r.RoomTypeId).NotEmpty().WithMessage("roomTypeId is required.");
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }
}

public sealed class CreateBedRequestValidator : AbstractValidator<CreateBedRequest>
{
    public CreateBedRequestValidator()
    {
        RuleFor(r => r.Label).RequiredText("Label", 50);
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }
}

public sealed class UpdateBedRequestValidator : AbstractValidator<UpdateBedRequest>
{
    public UpdateBedRequestValidator()
    {
        RuleFor(r => r.Label).RequiredText("Label", 50);
    }
}

public sealed class BedStatusChangeRequestValidator : AbstractValidator<BedStatusChangeRequest>
{
    public BedStatusChangeRequestValidator()
    {
        RuleFor(r => r.Reason).OptionalReason();
    }
}

public sealed class UpdateInpatientSettingsRequestValidator : AbstractValidator<UpdateInpatientSettingsRequest>
{
    public UpdateInpatientSettingsRequestValidator()
    {
        RuleFor(r => r.CensusLocalTime).Must(InpatientRules.IsLocalTime).WithMessage("censusLocalTime must be a local time as HH:mm.");
        RuleFor(r => r.MinimumChargedDays).InclusiveBetween(0, 30).WithMessage("minimumChargedDays must be 0 to 30.");
    }
}

public sealed class CreateAdmissionRequestRequestValidator : AbstractValidator<CreateAdmissionRequestRequest>
{
    public CreateAdmissionRequestRequestValidator()
    {
        RuleFor(r => r.PatientId).NotEmpty().WithMessage("patientId is required.");
        RuleFor(r => r.BranchId).NotEmpty().WithMessage("branchId is required.");
        RuleFor(r => r.AttendingDoctorUserId).NotEmpty().WithMessage("attendingDoctorUserId is required.");
        RuleFor(r => r.AdmissionType).IsInEnum().WithMessage("admissionType must be Elective or Emergency.");
        RuleFor(r => r.RequestedWardType).IsInEnum().When(r => r.RequestedWardType.HasValue).WithMessage("Ward type is not valid.");
        RuleFor(r => r.ExpectedLengthOfStayDays).InclusiveBetween(1, 365).When(r => r.ExpectedLengthOfStayDays.HasValue)
            .WithMessage("expectedLengthOfStayDays must be 1 to 365.");
        RuleFor(r => r.ClinicalReason).OptionalText("Clinical reason", 4000);
        RuleFor(r => r.ProvisionalDiagnosisCode).Matches(InpatientRules.IcdPattern).When(r => !string.IsNullOrWhiteSpace(r.ProvisionalDiagnosisCode))
            .WithMessage("provisionalDiagnosisCode must be an ICD-10 code.");
        RuleFor(r => r.SourceBookingId).Must(id => id is null || id != Guid.Empty).WithMessage("sourceBookingId must not be empty when provided.");
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }
}

public sealed class ReasonRequestValidator : AbstractValidator<ReasonRequest>
{
    public ReasonRequestValidator()
    {
        RuleFor(r => r.Reason).RequiredReason("A reason is required.");
    }
}

public sealed class AdmitPatientRequestValidator : AbstractValidator<AdmitPatientRequest>
{
    public AdmitPatientRequestValidator()
    {
        RuleFor(r => r.BedId).NotEmpty().WithMessage("bedId is required.");
        RuleFor(r => r)
            .Must(r => r.AdmissionRequestId.HasValue || (r.PatientId.HasValue && r.AttendingDoctorUserId.HasValue && r.AdmissionType.HasValue))
            .WithMessage("Send admissionRequestId, or patientId, attendingDoctorUserId and admissionType for a direct admission.");
        RuleFor(r => r.AdmissionType).IsInEnum().When(r => r.AdmissionType.HasValue).WithMessage("admissionType must be Elective or Emergency.");
        RuleFor(r => r.OverrideReason).Must(v => !string.IsNullOrWhiteSpace(v)).When(r => r.OverrideGenderPolicy)
            .WithMessage("A reason is required to override the ward's gender policy.");
        RuleFor(r => r.OverrideReason).OptionalReason();
        RuleFor(r => r.InitialDeposit!.Amount).InclusiveBetween(0.01m, InpatientRules.MaxAmount).When(r => r.InitialDeposit is not null)
            .WithErrorCode("INVALID_AMOUNT").WithMessage("The deposit amount must be positive.");
        RuleFor(r => r.InitialDeposit!.Method).IsInEnum().When(r => r.InitialDeposit is not null).WithMessage("Deposit method is not valid.");
        RuleFor(r => r.InitialDeposit!.ProvisionalReceiptReference).OptionalText("Provisional receipt reference", 64).When(r => r.InitialDeposit is not null);
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }
}

public sealed class TransferPatientRequestValidator : AbstractValidator<TransferPatientRequest>
{
    public TransferPatientRequestValidator()
    {
        RuleFor(r => r.ToBedId).NotEmpty().WithMessage("toBedId is required.");
        RuleFor(r => r.Reason).RequiredReason("A transfer reason is required.");
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }
}

public sealed class OrderDischargeRequestValidator : AbstractValidator<OrderDischargeRequest>
{
    public OrderDischargeRequestValidator()
    {
        RuleFor(r => r.DischargeType).IsInEnum().WithMessage("Discharge type is not valid.");
        RuleFor(r => r.Summary).NotNull().WithMessage("A discharge summary is required.");
        RuleFor(r => r.Summary.PrimaryDiagnosisCode).Matches(InpatientRules.IcdPattern).When(r => r.Summary is not null)
            .WithMessage("primaryDiagnosisCode must be an ICD-10 code.");
        RuleFor(r => r.Summary.Summary).RequiredText("Summary", 8000).When(r => r.Summary is not null);
        RuleFor(r => r.Summary.FollowUpInstructions).OptionalText("Follow-up instructions", 4000).When(r => r.Summary is not null);
        RuleForEach(r => r.Summary.SecondaryDiagnosisCodes).Matches(InpatientRules.IcdPattern).When(r => r.Summary?.SecondaryDiagnosisCodes is not null)
            .WithMessage("Every secondary diagnosis must be an ICD-10 code.");
        RuleFor(r => r.Summary.DischargeMedications).Must(m => m is null || (m.Count <= 50 && m.All(x => !string.IsNullOrWhiteSpace(x.Name) && x.Name.Length <= 256)))
            .When(r => r.Summary is not null).WithMessage("Each discharge medication needs a name (at most 50 medications).");
    }
}

public sealed class AddCareTeamMemberRequestValidator : AbstractValidator<AddCareTeamMemberRequest>
{
    public AddCareTeamMemberRequestValidator()
    {
        RuleFor(r => r.UserId).NotEmpty().WithMessage("userId is required.");
        RuleFor(r => r.Role).Must(role => role is Entities.CareTeamRole.Consulting or Entities.CareTeamRole.PrimaryNurse)
            .WithMessage("role must be Consulting (a doctor) or PrimaryNurse (a nurse).");
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }
}

public sealed class ChangeAttendingDoctorRequestValidator : AbstractValidator<ChangeAttendingDoctorRequest>
{
    public ChangeAttendingDoctorRequestValidator()
    {
        RuleFor(r => r.DoctorUserId).NotEmpty().WithMessage("doctorUserId is required.");
        RuleFor(r => r.Reason).OptionalReason();
    }
}

public sealed class DischargePatientRequestValidator : AbstractValidator<DischargePatientRequest>
{
    public DischargePatientRequestValidator()
    {
        RuleFor(r => r.DischargeType).IsInEnum().When(r => r.DischargeType.HasValue).WithMessage("Discharge type is not valid.");
    }
}

public sealed class RecordDepositRequestValidator : AbstractValidator<RecordDepositRequest>
{
    public RecordDepositRequestValidator()
    {
        RuleFor(r => r.Amount).InclusiveBetween(0.01m, InpatientRules.MaxAmount).WithErrorCode("INVALID_AMOUNT").WithMessage("The deposit amount must be positive.");
        RuleFor(r => r.Method).IsInEnum().WithMessage("Deposit method is not valid.");
        RuleFor(r => r.ProvisionalReceiptReference).OptionalText("Provisional receipt reference", 64);
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }
}

public sealed class RefundDepositRequestValidator : AbstractValidator<RefundDepositRequest>
{
    public RefundDepositRequestValidator()
    {
        RuleFor(r => r.Amount).InclusiveBetween(0.01m, InpatientRules.MaxAmount).WithErrorCode("INVALID_AMOUNT").WithMessage("The refund amount must be positive.");
        RuleFor(r => r.Method).IsInEnum().WithMessage("Refund method is not valid.");
        RuleFor(r => r.Reason).RequiredReason("A refund reason is required.");
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
        RuleFor(r => r.ApprovalCode).OptionalText("Approval code", 16);
    }
}

public sealed class IssueDepositRefundApprovalCodeRequestValidator : AbstractValidator<IssueDepositRefundApprovalCodeRequest>
{
    public IssueDepositRefundApprovalCodeRequestValidator()
    {
        RuleFor(r => r.Amount).InclusiveBetween(0.01m, InpatientRules.MaxAmount).WithErrorCode("INVALID_AMOUNT").WithMessage("The refund amount must be positive.");
    }
}
