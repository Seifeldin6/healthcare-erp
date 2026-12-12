using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Entities;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Validation;
using FluentValidation;

namespace Erp.Modules.Core.Validation;

public sealed class SetCommissionRateRequestValidator : AbstractValidator<ConsultantPayoutEndpoints.SetCommissionRateRequest>
{
    public SetCommissionRateRequestValidator()
    {
        RuleFor(r => r.Percent)
            .InclusiveBetween(0m, 100m).WithMessage("Commission percent must be between 0 and 100.")
            .Must(p => decimal.Round(p, 2) == p).WithMessage("Commission percent has at most two decimals.");
        RuleFor(r => r.Reason).RequiredReason("A reason is required for commission rate changes.");
    }
}

public sealed class PayoutHoldRequestValidator : AbstractValidator<ConsultantPayoutEndpoints.PayoutHoldRequest>
{
    public PayoutHoldRequestValidator()
    {
        RuleFor(r => r.Reason).RequiredReason("A reason is required to place a payout hold.");
    }
}

public sealed class LedgerAdjustmentRequestValidator : AbstractValidator<ConsultantPayoutEndpoints.LedgerAdjustmentRequest>
{
    public LedgerAdjustmentRequestValidator()
    {
        RuleFor(r => r.Amount)
            .NotEqual(0m).WithErrorCode("INVALID_AMOUNT").WithMessage("An adjustment must not be zero.")
            .InclusiveBetween(-1_000_000m, 1_000_000m).WithErrorCode("INVALID_AMOUNT").WithMessage("An adjustment must be between -1,000,000 and 1,000,000.")
            .Must(a => decimal.Round(a, 2) == a).WithErrorCode("INVALID_AMOUNT").WithMessage("An adjustment has at most two decimals.");
        RuleFor(r => r.Reason).RequiredReason("A reason is required for ledger adjustments.");
    }
}

public sealed class ResolvePayoutRequestValidator : AbstractValidator<ConsultantPayoutEndpoints.ResolvePayoutRequest>
{
    public ResolvePayoutRequestValidator()
    {
        RuleFor(r => r.Outcome).IsInEnum().WithMessage("Outcome must be Paid or Failed.");
        RuleFor(r => r.GatewayReference).OptionalText("Gateway reference", 256);
        RuleFor(r => r.Reason).RequiredReason("A reason is required to resolve a payout.");
    }
}

public sealed class PayoutListQueryValidator : AbstractValidator<ConsultantPayoutEndpoints.PayoutListQuery>
{
    public PayoutListQueryValidator()
    {
        RuleFor(q => q.PageNumber).GreaterThanOrEqualTo(1).When(q => q.PageNumber.HasValue).WithMessage("pageNumber must be at least 1.");
        RuleFor(q => q.PageSize).InclusiveBetween(1, PagedRequest.MaxPageSize).When(q => q.PageSize.HasValue)
            .WithMessage($"pageSize must be between 1 and {PagedRequest.MaxPageSize}.");
        RuleFor(q => q).Must(q => q.From is null || q.To is null || q.To > q.From).WithName("to").WithMessage("to must be after from.");
    }
}

public sealed class SetPayoutAccountRequestValidator : AbstractValidator<ConsultantPayoutEndpoints.SetPayoutAccountRequest>
{
    public SetPayoutAccountRequestValidator()
    {
        RuleFor(r => r.Method).IsInEnum().WithMessage("Method must be BankAccount or MobileWallet.");
        RuleFor(r => r.HolderName).RequiredText("Account holder name", ConsultantPayoutAccount.MaxHolderNameLength);
        RuleFor(r => r.BankName).OptionalText("Bank name", ConsultantPayoutAccount.MaxBankNameLength);
        RuleFor(r => r.BankName)
            .Must(b => !string.IsNullOrWhiteSpace(b))
            .When(r => r.Method == PayoutMethod.BankAccount)
            .WithMessage("Bank name is required for a bank account.");
        RuleFor(r => r.AccountNumber)
            .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("Account number is required.")
            .Must(v => v is null || Compact(v).Length is >= 6 and <= ConsultantPayoutAccount.MaxDetailsLength)
            .WithMessage($"Account number must be 6 to {ConsultantPayoutAccount.MaxDetailsLength} characters.")
            .Must(v => v is null || Compact(v).All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '+'))
            .WithMessage("Account number may contain only letters, digits, '-' and '+'.");
        RuleFor(r => r.AccountNumber)
            .Must(v => v is null || System.Text.RegularExpressions.Regex.IsMatch(Compact(v), @"^\+?[0-9]{7,15}$"))
            .When(r => r.Method == PayoutMethod.MobileWallet)
            .WithMessage("A mobile wallet number must contain 7 to 15 digits, optionally starting with +.");
    }

    private static string Compact(string value) => new(value.Where(c => !char.IsWhiteSpace(c)).ToArray());
}
