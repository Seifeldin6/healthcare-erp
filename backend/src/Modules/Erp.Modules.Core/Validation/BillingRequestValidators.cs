using Erp.Modules.Core.Endpoints;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Validation;
using FluentValidation;

namespace Erp.Modules.Core.Validation;

internal static class BillingRules
{
    public const decimal MaxAmount = 100_000_000m;
    public const int MaxPeriodsPerLine = 36;
    public const int MaxLinesPerPayment = 10;

    public static bool HasAtMostTwoDecimals(decimal value) => decimal.Round(value, 2) == value;
}

public sealed class SetModulePriceRequestValidator : AbstractValidator<BillingEndpoints.SetModulePriceRequest>
{
    public SetModulePriceRequestValidator()
    {
        RuleFor(r => r.Module).Must(ModuleCatalog.IsSellable).WithMessage("Module must be one of the sellable modules (Core is never priced).");
        RuleFor(r => r.BillingPeriod).IsInEnum().WithMessage("Billing period must be Monthly or Yearly.");
        RuleFor(r => r.Amount)
            .GreaterThan(0).WithMessage("Price must be greater than zero.")
            .LessThanOrEqualTo(BillingRules.MaxAmount).WithMessage("Price is too large.")
            .Must(BillingRules.HasAtMostTwoDecimals).WithMessage("Price can have at most two decimals.");
        RuleFor(r => r.Reason).RequiredReason("A reason is required to change a module price.");
    }
}

public sealed class CreateTenantPlanRequestValidator : AbstractValidator<BillingEndpoints.CreateTenantPlanRequest>
{
    public CreateTenantPlanRequestValidator()
    {
        RuleFor(r => r.Code)
            .Must(c => !string.IsNullOrWhiteSpace(c)).WithMessage("Plan code is required.")
            .Matches("^[A-Za-z0-9_-]{2,40}$").WithMessage("Plan code must be 2 to 40 letters, digits, '_' or '-'.");
        RuleFor(r => r.Name).RequiredText("Plan name", 100);
        RuleFor(r => r.StorageQuotaBytes).GreaterThan(0).When(r => r.StorageQuotaBytes.HasValue).WithMessage("Storage quota must be greater than zero.");
        RuleFor(r => r.UploadsPerMinutePerTenant).InclusiveBetween(1, 100_000).When(r => r.UploadsPerMinutePerTenant.HasValue).WithMessage("Uploads per minute per tenant must be between 1 and 100000.");
        RuleFor(r => r.UploadsPerMinutePerUser).InclusiveBetween(1, 100_000).When(r => r.UploadsPerMinutePerUser.HasValue).WithMessage("Uploads per minute per user must be between 1 and 100000.");
        RuleFor(r => r.MaxBranches).GreaterThanOrEqualTo(0).When(r => r.MaxBranches.HasValue).WithMessage("Max branches cannot be negative.");
        RuleFor(r => r.MaxActiveStaff).GreaterThanOrEqualTo(0).When(r => r.MaxActiveStaff.HasValue).WithMessage("Max active staff cannot be negative.");
        RuleFor(r => r.MaxBeds).GreaterThanOrEqualTo(0).When(r => r.MaxBeds.HasValue).WithMessage("Max beds cannot be negative.");
        RuleFor(r => r.ApiRequestsPerMinute).InclusiveBetween(1, 1_000_000).When(r => r.ApiRequestsPerMinute.HasValue).WithMessage("API requests per minute must be between 1 and 1000000.");
        RuleFor(r => r.Reason).OptionalReason();
    }
}

public sealed class UpdateTenantPlanRequestValidator : AbstractValidator<BillingEndpoints.UpdateTenantPlanRequest>
{
    public UpdateTenantPlanRequestValidator()
    {
        RuleFor(r => r.Name).RequiredText("Plan name", 100);
        RuleFor(r => r.StorageQuotaBytes).GreaterThan(0).When(r => r.StorageQuotaBytes.HasValue).WithMessage("Storage quota must be greater than zero.");
        RuleFor(r => r.UploadsPerMinutePerTenant).InclusiveBetween(1, 100_000).When(r => r.UploadsPerMinutePerTenant.HasValue).WithMessage("Uploads per minute per tenant must be between 1 and 100000.");
        RuleFor(r => r.UploadsPerMinutePerUser).InclusiveBetween(1, 100_000).When(r => r.UploadsPerMinutePerUser.HasValue).WithMessage("Uploads per minute per user must be between 1 and 100000.");
        RuleFor(r => r.MaxBranches).GreaterThanOrEqualTo(0).When(r => r.MaxBranches.HasValue).WithMessage("Max branches cannot be negative.");
        RuleFor(r => r.MaxActiveStaff).GreaterThanOrEqualTo(0).When(r => r.MaxActiveStaff.HasValue).WithMessage("Max active staff cannot be negative.");
        RuleFor(r => r.MaxBeds).GreaterThanOrEqualTo(0).When(r => r.MaxBeds.HasValue).WithMessage("Max beds cannot be negative.");
        RuleFor(r => r.ApiRequestsPerMinute).InclusiveBetween(1, 1_000_000).When(r => r.ApiRequestsPerMinute.HasValue).WithMessage("API requests per minute must be between 1 and 1000000.");
        RuleFor(r => r.Reason).OptionalReason();
    }
}

public sealed class ChangeTenantPlanRequestValidator : AbstractValidator<BillingEndpoints.ChangeTenantPlanRequest>
{
    public ChangeTenantPlanRequestValidator()
    {
        RuleFor(r => r.PlanId).NotEqual(Guid.Empty).WithMessage("Plan id is required.");
        RuleFor(r => r.Reason).RequiredReason("A reason is required to change a tenant's plan.");
    }
}

public sealed class SubscriptionReasonRequestValidator : AbstractValidator<BillingEndpoints.SubscriptionReasonRequest>
{
    public SubscriptionReasonRequestValidator()
    {
        RuleFor(r => r.Reason).RequiredReason("A reason is required for this subscription change.");
    }
}

public sealed class RecordSubscriptionPaymentRequestValidator : AbstractValidator<BillingEndpoints.RecordSubscriptionPaymentRequest>
{
    public RecordSubscriptionPaymentRequestValidator()
    {
        RuleFor(r => r.Id).NotEqual(Guid.Empty).When(r => r.Id.HasValue).WithMessage("Payment id cannot be empty.");
        RuleFor(r => r.AmountReceived)
            .GreaterThanOrEqualTo(0).WithMessage("Amount received cannot be negative.")
            .LessThanOrEqualTo(BillingRules.MaxAmount).WithMessage("Amount received is too large.")
            .Must(BillingRules.HasAtMostTwoDecimals).WithMessage("Amount received can have at most two decimals.");
        RuleFor(r => r.Method).IsInEnum().WithMessage("Payment method must be Cash, BankTransfer, Cheque or Other.");
        RuleFor(r => r.ReceivedAtUtc)
            .Must(d => d <= DateTimeOffset.UtcNow.AddMinutes(5)).WithMessage("The received date cannot be in the future.")
            .Must(d => d.Year >= 2000).WithMessage("The received date is not valid.");
        RuleFor(r => r.Lines)
            .Must(l => l is { Count: > 0 and <= BillingRules.MaxLinesPerPayment }).WithMessage($"A payment needs 1 to {BillingRules.MaxLinesPerPayment} lines.")
            .Must(l => l is null || l.Select(x => ModuleCatalog.Find(x?.Module)?.Name ?? x?.Module).Distinct(StringComparer.OrdinalIgnoreCase).Count() == l.Count)
            .WithMessage("Each module can appear only once in a payment.");
        RuleForEach(r => r.Lines).ChildRules(line =>
        {
            line.RuleFor(l => l.Module).Must(ModuleCatalog.IsSellable).WithMessage("Module must be one of the sellable modules (Core is never sold).");
            line.RuleFor(l => l.BillingPeriod).IsInEnum().WithMessage("Billing period must be Monthly or Yearly.");
            line.RuleFor(l => l.PeriodsCount).InclusiveBetween(1, BillingRules.MaxPeriodsPerLine).WithMessage($"Periods count must be between 1 and {BillingRules.MaxPeriodsPerLine}.");
            line.RuleFor(l => l.DiscountAmount!.Value)
                .GreaterThanOrEqualTo(0).WithMessage("Discount cannot be negative.")
                .Must(BillingRules.HasAtMostTwoDecimals).WithMessage("Discount can have at most two decimals.")
                .When(l => l.DiscountAmount.HasValue);
            line.RuleFor(l => l.AgreedAmount!.Value)
                .GreaterThanOrEqualTo(0).WithMessage("Agreed amount cannot be negative.")
                .LessThanOrEqualTo(BillingRules.MaxAmount).WithMessage("Agreed amount is too large.")
                .Must(BillingRules.HasAtMostTwoDecimals).WithMessage("Agreed amount can have at most two decimals.")
                .When(l => l.AgreedAmount.HasValue);
        });
        RuleFor(r => r.Reference).OptionalText("Reference", 200);
        RuleFor(r => r.Notes).OptionalText("Notes", 1000);
        RuleFor(r => r.Reason).OptionalReason();
    }
}
