using Erp.Modules.Accounting.Endpoints;
using Erp.Modules.Accounting.Entities;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Validation;
using FluentValidation;

namespace Erp.Modules.Accounting.Validation;

public sealed class CreateBillableServiceRequestValidator : AbstractValidator<CreateBillableServiceRequest>
{
    public const string CodePattern = "^[A-Za-z0-9][A-Za-z0-9_.-]{0,49}$";

    public CreateBillableServiceRequestValidator()
    {
        RuleFor(r => r.ServiceType)
            .Must(t => ChargeableServiceTypes.All.Contains(t))
            .WithMessage($"Service type must be one of: {string.Join(", ", ChargeableServiceTypes.All)}.");
        RuleFor(r => r.Code).Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("Code is required.")
            .Matches(CodePattern).WithMessage("Code must be 1 to 50 letters, digits, '_', '.' or '-', starting with a letter or digit.");
        RuleFor(r => r.Name).RequiredText("Name");
        RuleFor(r => r.NameAr).OptionalText("Arabic name", CommonRules.MaxNameLength);
        RuleFor(r => r.TaxCategory).OptionalText("Tax category", 64);
        RuleFor(r => r.Unit).IsInEnum().WithMessage("Unit is not valid.");
        RuleFor(r => r)
            .Must(r => r.ServiceType == ChargeableServiceTypes.OutpatientExamination || (r.DoctorUserId is null && r.DepartmentId is null))
            .WithMessage("Doctor and department qualifiers apply to outpatient examinations only.");
        RuleFor(r => r.DoctorUserId).Must(id => id is null || id != Guid.Empty).WithMessage("doctorUserId must not be empty when provided.");
        RuleFor(r => r.DepartmentId).Must(id => id is null || id != Guid.Empty).WithMessage("departmentId must not be empty when provided.");
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }
}

public sealed class UpdateBillableServiceRequestValidator : AbstractValidator<UpdateBillableServiceRequest>
{
    public UpdateBillableServiceRequestValidator()
    {
        RuleFor(r => r.Name).RequiredText("Name");
        RuleFor(r => r.NameAr).OptionalText("Arabic name", CommonRules.MaxNameLength);
        RuleFor(r => r.TaxCategory).OptionalText("Tax category", 64);
        RuleFor(r => r.Unit).IsInEnum().WithMessage("Unit is not valid.");
    }
}

public sealed class CreatePayerRequestValidator : AbstractValidator<CreatePayerRequest>
{
    public CreatePayerRequestValidator()
    {
        RuleFor(r => r.Name).RequiredText("Payer name");
        RuleFor(r => r.PayerType).IsInEnum().WithMessage("Payer type is not valid.");
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }
}

public sealed class UpdatePayerRequestValidator : AbstractValidator<UpdatePayerRequest>
{
    public UpdatePayerRequestValidator()
    {
        RuleFor(r => r.Name).RequiredText("Payer name");
        RuleFor(r => r.PayerType).IsInEnum().WithMessage("Payer type is not valid.");
    }
}

public sealed class CreatePriceListRequestValidator : AbstractValidator<CreatePriceListRequest>
{
    public CreatePriceListRequestValidator()
    {
        RuleFor(r => r.Name).RequiredText("Price list name");
        RuleFor(r => r.Kind).IsInEnum().WithMessage("Kind must be SelfPay or Payer.");
        RuleFor(r => r)
            .Must(r => r.Kind == PriceListKind.Payer ? r.PayerId is { } p && p != Guid.Empty : r.PayerId is null)
            .WithMessage("A Payer list needs payerId; a SelfPay list has none.");
        RuleFor(r => r.BranchId).Must(id => id is null || id != Guid.Empty).WithMessage("branchId must not be empty when provided.");
        RuleFor(r => r.Id).Must(id => id is null || id != Guid.Empty).WithMessage("id must not be empty when provided.");
    }
}

public sealed class SetPriceRequestValidator : AbstractValidator<SetPriceRequest>
{
    public const decimal MaxUnitPrice = 10_000_000m;

    public SetPriceRequestValidator()
    {
        RuleFor(r => r.UnitPrice)
            .InclusiveBetween(0m, MaxUnitPrice).WithErrorCode("INVALID_AMOUNT").WithMessage($"Unit price must be between 0 and {MaxUnitPrice}.")
            .Must(p => decimal.Round(p, 2) == p).WithErrorCode("INVALID_AMOUNT").WithMessage("Unit price has at most 2 decimals.");
        RuleFor(r => r.Reason).OptionalReason();
    }
}

public sealed class ArchivePriceListRequestValidator : AbstractValidator<ArchivePriceListRequest>
{
    public ArchivePriceListRequestValidator()
    {
        RuleFor(r => r.Reason).RequiredReason("A reason is required to archive a price list.");
    }
}
