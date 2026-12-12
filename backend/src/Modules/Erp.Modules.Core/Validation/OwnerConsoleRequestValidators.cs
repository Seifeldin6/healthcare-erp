using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Services.OwnerConsole;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Exports;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Validation;
using FluentValidation;

namespace Erp.Modules.Core.Validation;

public sealed class ConsoleSubscriberQueryValidator : AbstractValidator<OwnerConsoleEndpoints.ConsoleSubscriberQuery>
{
    private static readonly string[] TenantSorts = ["name", "createdat", "expiry", "lastactivity", "lastpayment"];
    private static readonly string[] ConsultantSorts = ["createdat"];

    public ConsoleSubscriberQueryValidator()
    {
        RuleFor(q => q.Type)
            .Must(t => string.IsNullOrWhiteSpace(t) || (Enum.TryParse<SubscriberType>(t, ignoreCase: true, out var type) && Enum.IsDefined(type)))
            .WithMessage("type must be Tenant, Consultant or Pharmacy.");
        RuleFor(q => q.Status)
            .Must(s => string.IsNullOrWhiteSpace(s) || (Enum.TryParse<SubscriptionStatus>(s, ignoreCase: true, out var status) && Enum.IsDefined(status)))
            .When(q => q.SubscriberTypeOrDefault() != SubscriberType.Consultant)
            .WithMessage("status must be Active, Pending, Suspended or Expired.");
        // Consultants have an account status, not a subscription.
        RuleFor(q => q.Status)
            .Must(s => string.IsNullOrWhiteSpace(s) || (Enum.TryParse<ConsultantAccountStatus>(s, ignoreCase: true, out var status) && Enum.IsDefined(status)))
            .When(q => q.SubscriberTypeOrDefault() == SubscriberType.Consultant)
            .WithMessage("status must be Active or Suspended for consultants.");
        RuleFor(q => q.Module)
            .Must(m => string.IsNullOrWhiteSpace(m) || ModuleCatalog.Find(m) is not null)
            .WithMessage("module must be one of the sellable modules.");
        RuleFor(q => q.Plan).MaximumLength(40).WithMessage("plan must be at most 40 characters.");
        RuleFor(q => q.ExpiringWithinDays).InclusiveBetween(1, 366).When(q => q.ExpiringWithinDays.HasValue)
            .WithMessage("expiringWithinDays must be between 1 and 366.");
        RuleFor(q => q.InactiveDays).InclusiveBetween(1, 3650).When(q => q.InactiveDays.HasValue)
            .WithMessage("inactiveDays must be between 1 and 3650.");
        RuleFor(q => q.Search).MaximumLength(100).WithMessage("search must be at most 100 characters.");
        RuleFor(q => q.Format)
            .Must(f => string.IsNullOrWhiteSpace(f) || TabularFormats.TryParse(f, out _))
            .WithMessage("format must be csv or xlsx.");
        RuleFor(q => q.PageNumber).GreaterThanOrEqualTo(1).When(q => q.PageNumber.HasValue).WithMessage("pageNumber must be at least 1.");
        RuleFor(q => q.PageSize).InclusiveBetween(1, PagedRequest.MaxPageSize).When(q => q.PageSize.HasValue)
            .WithMessage($"pageSize must be between 1 and {PagedRequest.MaxPageSize}.");

        RuleFor(q => q.Sort)
            .Must((q, sort) => string.IsNullOrWhiteSpace(sort) ||
                               (q.SubscriberTypeOrDefault() == SubscriberType.Tenant ? TenantSorts : ConsultantSorts)
                               .Contains(OwnerConsoleQueries.ParseSort(sort, string.Empty).Key))
            .WithMessage("sort must be name, createdAt, expiry, lastActivity or lastPayment for tenants and createdAt for other subscribers, optionally prefixed with '-'.");

        // Plans, modules, expiry, overdue modules and health flags exist only for tenants.
        RuleFor(q => q)
            .Must(q => q.SubscriberTypeOrDefault() == SubscriberType.Tenant ||
                       (string.IsNullOrWhiteSpace(q.Module) && string.IsNullOrWhiteSpace(q.Plan) && q.Overdue is null && q.AtRisk is null && q.ExpiringWithinDays is null))
            .WithName("type")
            .WithMessage("module, plan, expiringWithinDays, overdue and atRisk filter tenants only.");
    }
}

public sealed class TenantContactRequestValidator : AbstractValidator<OwnerConsoleEndpoints.TenantContactRequest>
{
    public TenantContactRequestValidator()
    {
        RuleFor(r => r.Name).RequiredText("Contact name", TenantContact.MaxNameLength);
        RuleFor(r => r.Title).OptionalText("Title", TenantContact.MaxTitleLength);
        RuleFor(r => r.Phone!).ValidPhone().When(r => !string.IsNullOrWhiteSpace(r.Phone));
        RuleFor(r => r.Email!).ValidEmail().When(r => !string.IsNullOrWhiteSpace(r.Email));
        RuleFor(r => r.Reason).OptionalReason();
    }
}

public sealed class AddSubscriberNoteRequestValidator : AbstractValidator<OwnerConsoleEndpoints.AddSubscriberNoteRequest>
{
    public AddSubscriberNoteRequestValidator()
    {
        RuleFor(r => r.Body).RequiredText("Note", SubscriberNote.MaxBodyLength);
    }
}
