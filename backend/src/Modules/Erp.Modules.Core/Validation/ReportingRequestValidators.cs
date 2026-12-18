using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.Reporting;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Validation;
using FluentValidation;

namespace Erp.Modules.Core.Validation;

// Shape only: whether a dimension, measure or filter exists for the report, and the caller's access, are checked by the
// report engine.
public sealed class ReportQueryInputValidator : AbstractValidator<ReportQueryInput>
{
    public ReportQueryInputValidator()
    {
        RuleFor(q => q.RelativePeriod).IsInEnum().When(q => q.RelativePeriod.HasValue).WithMessage("relativePeriod is not a known period.");
        RuleFor(q => q).Must(q => q.RelativePeriod is null || (q.From is null && q.To is null))
            .WithMessage("Give either from and to, or a relativePeriod, not both.");
        RuleFor(q => q.CompareTo).IsInEnum().When(q => q.CompareTo.HasValue).WithMessage("compareTo must be PreviousPeriod or SamePeriodLastYear.");
        RuleFor(q => q.GroupBy).Must(g => g is null || (g.Count <= 5 && g.All(k => !string.IsNullOrWhiteSpace(k) && k.Length <= 64)))
            .WithMessage("groupBy takes at most 5 dimension keys.");
        RuleFor(q => q.Measures).Must(m => m is null || (m.Count <= 20 && m.All(k => !string.IsNullOrWhiteSpace(k) && k.Length <= 64)))
            .WithMessage("measures takes at most 20 measure keys.");
        RuleFor(q => q.Filters).Must(f => f is null || (f.Count <= 20 && f.All(p => p.Key.Length <= 64 && (p.Value?.Length ?? 0) <= 200)))
            .WithMessage("filters takes at most 20 entries of at most 200 characters.");
        RuleFor(q => q.SortBy).OptionalText("sortBy", 64);
    }
}

public sealed class RunReportRequestValidator : AbstractValidator<ReportEndpoints.RunReportRequest>
{
    public RunReportRequestValidator()
    {
        RuleFor(r => r.ToQuery()).SetValidator(new ReportQueryInputValidator()).OverridePropertyName("request");
        RuleFor(r => r.PageNumber).GreaterThanOrEqualTo(1).When(r => r.PageNumber.HasValue).WithMessage("pageNumber must be 1 or more.");
        RuleFor(r => r.PageSize).InclusiveBetween(1, PagedRequest.MaxPageSize).When(r => r.PageSize.HasValue)
            .WithMessage($"pageSize must be between 1 and {PagedRequest.MaxPageSize}.");
    }
}

public sealed class DrillDownRequestValidator : AbstractValidator<ReportEndpoints.DrillDownRequest>
{
    public DrillDownRequestValidator()
    {
        RuleFor(r => r.ToQuery()).SetValidator(new ReportQueryInputValidator()).OverridePropertyName("request");
        RuleFor(r => r.GroupKeys).Must(k => k is null || (k.Count <= 5 && k.All(v => v is null || v.Length <= 200)))
            .WithMessage("groupKeys takes at most 5 keys of at most 200 characters.");
        RuleFor(r => r.PageNumber).GreaterThanOrEqualTo(1).When(r => r.PageNumber.HasValue).WithMessage("pageNumber must be 1 or more.");
        RuleFor(r => r.PageSize).InclusiveBetween(1, PagedRequest.MaxPageSize).When(r => r.PageSize.HasValue)
            .WithMessage($"pageSize must be between 1 and {PagedRequest.MaxPageSize}.");
    }
}

public sealed class CreateReportExportRequestValidator : AbstractValidator<ReportEndpoints.CreateReportExportRequest>
{
    public CreateReportExportRequestValidator()
    {
        RuleFor(r => r.Query).NotNull().WithMessage("query is required.").SetValidator(new ReportQueryInputValidator()!);
        RuleFor(r => r.Format).IsInEnum().WithMessage("format must be Csv, Xlsx or Pdf.");
    }
}

public sealed class SaveReportRequestValidator : AbstractValidator<ReportEndpoints.SaveReportRequest>
{
    public SaveReportRequestValidator()
    {
        RuleFor(r => r.ReportKey).RequiredText("Report key", 100);
        RuleFor(r => r.Name).RequiredText("Name", 120);
        RuleFor(r => r.Query).NotNull().WithMessage("query is required.").SetValidator(new ReportQueryInputValidator());
        RuleFor(r => r.SharedWithRoles)
            .Must(roles => roles is null || (roles.Count <= ReportEndpoints.ShareableRoles.Count && roles.All(role => ReportEndpoints.ShareableRoles.Contains(role))))
            .WithMessage("sharedWithRoles may only name TenantAdmin, Reception, Doctor or Nurse.");
    }
}

public sealed class ReportScheduleRequestValidator : AbstractValidator<ReportEndpoints.ReportScheduleRequest>
{
    public ReportScheduleRequestValidator()
    {
        RuleFor(r => r.SavedReportId).NotEmpty().WithMessage("savedReportId is required.");
        RuleFor(r => r.Frequency).IsInEnum().WithMessage("frequency must be Daily, Weekly or Monthly.");
        RuleFor(r => r.LocalTime).NotEmpty().Matches("^([01][0-9]|2[0-3]):[0-5][0-9]$").WithMessage("localTime must be HH:mm (24 hours).");
        RuleFor(r => r.Format).IsInEnum().WithMessage("format must be Csv, Xlsx or Pdf.");
        RuleFor(r => r.RecipientUserIds)
            .NotNull().WithMessage("recipientUserIds is required.")
            .Must(ids => ids is { Count: >= 1 and <= 20 } && ids.All(id => id != Guid.Empty))
            .WithMessage("recipientUserIds takes 1 to 20 user ids.");
        RuleFor(r => r.DayOfWeek)
            .NotNull().InclusiveBetween(0, 6).When(r => r.Frequency == ReportFrequency.Weekly)
            .WithMessage("A weekly schedule needs dayOfWeek from 0 (Sunday) to 6 (Saturday).");
        RuleFor(r => r.DayOfMonth)
            .NotNull().InclusiveBetween(1, 28).When(r => r.Frequency == ReportFrequency.Monthly)
            .WithMessage("A monthly schedule needs dayOfMonth from 1 to 28.");
        RuleFor(r => r).Must(r => (r.Frequency == ReportFrequency.Weekly || r.DayOfWeek is null) && (r.Frequency == ReportFrequency.Monthly || r.DayOfMonth is null))
            .WithMessage("dayOfWeek is only for weekly schedules and dayOfMonth only for monthly ones.");
    }
}
