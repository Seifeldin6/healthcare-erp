using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services;
using Erp.Modules.Core.Services.PatientRegistry;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Validation;
using FluentValidation;

namespace Erp.Modules.Core.Validation;

public sealed class RegisterPatientRequestValidator : AbstractValidator<AuthEndpoints.RegisterPatientRequest>
{
    public RegisterPatientRequestValidator()
    {
        RuleFor(r => r.Email).ValidEmail();
        RuleFor(r => r.PhoneNumber).ValidPhone();
        RuleFor(r => r.Password).StrongPassword();
        RuleFor(r => r.FullName).RequiredText("Full name");
        RuleFor(r => r.NationalId).OptionalText("National ID", 64);
        RuleFor(r => r)
            .Must(r => string.IsNullOrWhiteSpace(r.NationalId) != (string.IsNullOrWhiteSpace(r.PassportNumber) && string.IsNullOrWhiteSpace(r.Nationality)))
            .WithName("nationalId")
            .WithMessage("Send either a national ID, or a passport number with its nationality.");
        RuleFor(r => r.PassportNumber)
            .Must(p => PatientIdentityProtector.IsValidPassportNumber(PatientIdentityProtector.Normalize(p)))
            .When(r => string.IsNullOrWhiteSpace(r.NationalId))
            .WithMessage("Passport number must have 5 to 20 letters and digits.");
        RuleFor(r => r.Nationality)
            .Must(n => PatientIdentityProtector.IsForeignNationality(PatientIdentityProtector.NormalizeNationality(n)))
            .When(r => string.IsNullOrWhiteSpace(r.NationalId))
            .WithMessage("Nationality must be an ISO 3166-1 two-letter country code other than EG (Egyptians register with the national ID).");
        RuleFor(r => r.DateOfBirth)
            .Must(d => d <= DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime)).WithMessage("Date of birth cannot be in the future.")
            .Must(d => d.Year >= 1900).WithMessage("Date of birth is not valid.");
        RuleFor(r => r.Gender).IsInEnum().WithMessage("Gender is not valid.");
        RuleFor(r => r.BloodType).IsInEnum().WithMessage("Blood type is not valid.");
        RuleFor(r => r.WeightKg).InclusiveBetween(0.5m, 500m).WithMessage("Weight must be between 0.5 and 500 kg.");
        RuleFor(r => r.HeightCm).InclusiveBetween(20m, 300m).WithMessage("Height must be between 20 and 300 cm.");
        RuleFor(r => r.EmergencyContactName).OptionalText("Emergency contact name", CommonRules.MaxNameLength);
        RuleFor(r => r.EmergencyContactPhone!).ValidPhone().When(r => !string.IsNullOrWhiteSpace(r.EmergencyContactPhone));
        RuleFor(r => r.AcceptedDocumentVersionIds)
            .Must(ids => ids is null || (ids.Count <= LegalRules.MaxVersionIdsPerRequest && ids.All(id => id != Guid.Empty)))
            .WithMessage($"acceptedDocumentVersionIds must hold at most {LegalRules.MaxVersionIdsPerRequest} non-empty ids.");
        RuleFor(r => r.Locale).Must(LegalRules.IsKnownLocale).WithMessage("Locale must be ar or en.");
    }
}

public sealed class LoginRequestValidator : AbstractValidator<AuthEndpoints.LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(r => r.EmailOrPhone).RequiredText("Email or phone number", CommonRules.MaxEmailLength);
        RuleFor(r => r.Password)
            .Must(v => !string.IsNullOrEmpty(v)).WithMessage("Password is required.")
            .MaximumLength(CommonRules.MaxPasswordLength).WithMessage($"Password must be at most {CommonRules.MaxPasswordLength} characters.");
        RuleFor(r => r.DeviceKey).OptionalText("Device key", 200);
    }
}

public sealed class RefreshRequestValidator : AbstractValidator<AuthEndpoints.RefreshRequest>
{
    // A missing token is answered like any invalid token (401 INVALID_REFRESH_TOKEN) by the handler; only size is checked.
    public RefreshRequestValidator()
    {
        RuleFor(r => r.RefreshToken).OptionalText("Refresh token", 512);
    }
}

public sealed class LogoutRequestValidator : AbstractValidator<AuthEndpoints.LogoutRequest>
{
    public LogoutRequestValidator()
    {
        RuleFor(r => r.RefreshToken).OptionalText("Refresh token", 512);
        RuleFor(r => r.PushToken).OptionalText("Push token", 1024);
    }
}

public sealed class RegisterStaffRequestValidator : AbstractValidator<AuthEndpoints.RegisterStaffRequest>
{
    public RegisterStaffRequestValidator()
    {
        RuleFor(r => r.Email).ValidEmail();
        RuleFor(r => r.PhoneNumber).ValidPhone();
        RuleFor(r => r.Password).StrongPassword();
        RuleFor(r => r.FullName).RequiredText("Full name");
        RuleFor(r => r.Role)
            .Must(role => Enum.TryParse<UserRole>(role, true, out var parsed) && StaffRoles.IsTenantStaff(parsed))
            .WithMessage("Staff role must be TenantAdmin, Reception, Doctor, or Nurse.");
    }
}

public sealed class CreateSuperAdminRequestValidator : AbstractValidator<AdminEndpoints.CreateSuperAdminRequest>
{
    public CreateSuperAdminRequestValidator()
    {
        RuleFor(r => r.Email).ValidEmail();
        RuleFor(r => r.PhoneNumber).ValidPhone();
        RuleFor(r => r.Password).StrongPassword();
        RuleFor(r => r.FullName).RequiredText("Full name");
        RuleFor(r => r.Reason).OptionalReason();
    }
}

public sealed class UpdateAccountStatusRequestValidator : AbstractValidator<AdminEndpoints.UpdateAccountStatusRequest>
{
    public UpdateAccountStatusRequestValidator()
    {
        RuleFor(r => r.Reason).OptionalReason();
    }
}

public sealed class CreateTenantRequestValidator : AbstractValidator<AdminEndpoints.CreateTenantRequest>
{
    public CreateTenantRequestValidator()
    {
        RuleFor(r => r.Name).RequiredText("Tenant name");
        RuleFor(r => r.TenantType).IsInEnum().WithMessage("Tenant type is not valid.");
        RuleFor(r => r.SubscriptionPlan).IsInEnum().WithMessage("Subscription plan is not valid.");
        RuleFor(r => r.SubscriptionStatus).IsInEnum().WithMessage("Subscription status is not valid.");
        RuleFor(r => r.AdminEmail).ValidEmail();
        RuleFor(r => r.AdminPhoneNumber).ValidPhone();
        RuleFor(r => r.AdminPassword).StrongPassword();
        RuleFor(r => r.AdminFullName).RequiredText("Admin full name");
        RuleFor(r => r.EnabledModulesJson)
            .Must(json => TenantModules.TryParse(json, out _))
            .WithMessage("Enabled modules must be a JSON array of known module names.")
            .When(r => !string.IsNullOrWhiteSpace(r.EnabledModulesJson));
        // The legacy field follows the module catalog: Inpatient only for hospitals and only with HospitalBookings.
        RuleFor(r => r)
            .Must(r => !TenantModules.TryParse(r.EnabledModulesJson, out var modules) ||
                       !modules.Contains(ModuleNames.Inpatient) ||
                       (r.TenantType == TenantType.Hospital && modules.Contains(ModuleNames.HospitalBookings)))
            .WithMessage("Inpatient is sold to hospitals only and needs HospitalBookings.");
        RuleFor(r => r.Reason).OptionalReason();
    }
}

public sealed class ReprovisionTenantRequestValidator : AbstractValidator<AdminEndpoints.ReprovisionTenantRequest>
{
    public ReprovisionTenantRequestValidator()
    {
        RuleFor(r => r.Reason).RequiredReason("A reason is required to re-provision a tenant.");
    }
}

public sealed class UpdateTenantStatusRequestValidator : AbstractValidator<AdminEndpoints.UpdateTenantStatusRequest>
{
    public UpdateTenantStatusRequestValidator()
    {
        RuleFor(r => r.Reason).RequiredReason("A reason is required to change a tenant's status.");
    }
}

public sealed class UpdateTenantSubscriptionRequestValidator : AbstractValidator<AdminEndpoints.UpdateTenantSubscriptionRequest>
{
    public UpdateTenantSubscriptionRequestValidator()
    {
        RuleFor(r => r.SubscriptionStatus).IsInEnum().WithMessage("Subscription status is not valid.");
        RuleFor(r => r.SubscriptionPlan).IsInEnum().WithMessage("Subscription plan is not valid.");
        RuleFor(r => r.Reason).RequiredReason("A reason is required for subscription updates.");
    }
}

public sealed class CreateStaffUserRequestValidator : AbstractValidator<AdminEndpoints.CreateStaffUserRequest>
{
    public CreateStaffUserRequestValidator()
    {
        RuleFor(r => r.Email).ValidEmail();
        RuleFor(r => r.PhoneNumber).ValidPhone();
        RuleFor(r => r.Password).StrongPassword();
        RuleFor(r => r.FullName).RequiredText("Full name");
        RuleFor(r => r.Role)
            .Must(StaffRoles.IsTenantStaff)
            .WithMessage("Role must be TenantAdmin, Doctor, Reception, or Nurse.");
        RuleFor(r => r.Reason).OptionalReason();
    }
}

public sealed class CreateTenantStaffRequestValidator : AbstractValidator<TenantEndpoints.CreateTenantStaffRequest>
{
    // The allowed roles (Doctor, Reception, Nurse) are an authorization rule answered with 403 by the handler.
    public CreateTenantStaffRequestValidator()
    {
        RuleFor(r => r.Email).ValidEmail();
        RuleFor(r => r.PhoneNumber).ValidPhone();
        RuleFor(r => r.Password).StrongPassword();
        RuleFor(r => r.FullName).RequiredText("Full name");
        RuleFor(r => r.Reason).OptionalReason();
    }
}

public sealed class UpdateTenantStaffStatusRequestValidator : AbstractValidator<TenantEndpoints.UpdateTenantStaffStatusRequest>
{
    public UpdateTenantStaffStatusRequestValidator()
    {
        RuleFor(r => r.Reason).OptionalReason();
    }
}

public sealed class UpdateClinicalSummaryRequestValidator : AbstractValidator<PatientEndpoints.UpdateClinicalSummaryRequest>
{
    private const int MaxJsonLength = 20_000;
    private const string InvalidFormat = "The submitted data format is invalid.";

    public UpdateClinicalSummaryRequestValidator()
    {
        RuleFor(r => r.AllergiesJson).Must(BeJson).WithErrorCode("INVALID_DATA_FORMAT").WithMessage(InvalidFormat);
        RuleFor(r => r.ChronicConditionsJson).Must(BeJson).WithErrorCode("INVALID_DATA_FORMAT").WithMessage(InvalidFormat);
        RuleFor(r => r.ActiveMedicationsJson).Must(BeJson).WithErrorCode("INVALID_DATA_FORMAT").WithMessage(InvalidFormat);
        RuleFor(r => r.MajorSurgeriesJson).Must(BeJson).WithErrorCode("INVALID_DATA_FORMAT").WithMessage(InvalidFormat);
        RuleFor(r => r.ActiveHerbalPrescriptionsJson).Must(BeJson).WithErrorCode("INVALID_DATA_FORMAT").WithMessage(InvalidFormat);
    }

    private static bool BeJson(string? value) => (value?.Length ?? 0) <= MaxJsonLength && CommonRules.IsJsonOrEmpty(value);
}

public sealed class PaymentCheckoutRequestValidator : AbstractValidator<PaymentEndpoints.PaymentCheckoutRequest>
{
    public PaymentCheckoutRequestValidator()
    {
        RuleFor(r => r.ConsultationId).NotEmpty().WithMessage("Consultation ID is required.");
        RuleFor(r => r.Amount).GreaterThan(0).WithErrorCode("INVALID_AMOUNT").WithMessage("Payment amount must be greater than zero.");
        RuleFor(r => r.Currency).OptionalText("Currency", 8);
    }
}

public sealed class ApproveRefundRequestValidator : AbstractValidator<RefundEndpoints.ApproveRefundRequest>
{
    public ApproveRefundRequestValidator()
    {
        RuleFor(r => r.Reason).OptionalReason();
        RuleFor(r => r.ApprovalCode).OptionalText("Approval code", 16);
    }
}

public sealed class GrantHistoryAccessRequestValidator : AbstractValidator<HistoryAccessEndpoints.GrantHistoryAccessRequest>
{
    public GrantHistoryAccessRequestValidator()
    {
        RuleFor(r => r)
            .Must(r => r.TenantId.HasValue ^ r.HospitalCenterId.HasValue)
            .WithMessage("Give either tenantId or hospitalCenterId.");
        RuleFor(r => r.TenantId).NotEqual(Guid.Empty).When(r => r.TenantId.HasValue);
        RuleFor(r => r.HospitalCenterId).NotEqual(Guid.Empty).When(r => r.HospitalCenterId.HasValue);
    }
}

public sealed class RecordGatewayTransactionRequestValidator : AbstractValidator<RefundEndpoints.RecordGatewayTransactionRequest>
{
    public RecordGatewayTransactionRequestValidator()
    {
        RuleFor(r => r.GatewayTransactionId).RequiredText("Gateway transaction id", 128);
        RuleFor(r => r.Reason).RequiredReason("Please give the reconciliation reference or reason.");
    }
}

public sealed class UpdateRefundSettingsRequestValidator : AbstractValidator<RefundApprovalEndpoints.UpdateRefundSettingsRequest>
{
    public UpdateRefundSettingsRequestValidator()
    {
        RuleFor(r => r.Mode).IsInEnum().WithMessage("Unknown refund approval mode.");
        RuleFor(r => r.Reason).OptionalReason();
    }
}

public sealed class UpdateRefundCodePermissionRequestValidator : AbstractValidator<RefundApprovalEndpoints.UpdateRefundCodePermissionRequest>
{
    public UpdateRefundCodePermissionRequestValidator()
    {
        RuleFor(r => r.Reason).OptionalReason();
    }
}

public sealed class RequeueOutboxMessageRequestValidator : AbstractValidator<AdminOutboxEndpoints.RequeueOutboxMessageRequest>
{
    public RequeueOutboxMessageRequestValidator()
    {
        RuleFor(r => r.Reason).RequiredReason("A reason is required to requeue a message.");
    }
}

internal static class StaffRoles
{
    public static bool IsTenantStaff(UserRole role)
        => role is UserRole.TenantAdmin or UserRole.Reception or UserRole.Doctor or UserRole.Nurse;
}
