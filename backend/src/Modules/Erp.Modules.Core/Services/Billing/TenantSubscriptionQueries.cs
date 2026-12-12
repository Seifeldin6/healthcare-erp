using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Enums;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Services.Billing;

// A member-init class (not a positional record) so EF Core can filter and group on its properties in SQL.
public sealed class TenantSubscriptionSummaryRow
{
    public Guid TenantId { get; init; }
    public string PlanCode { get; init; } = default!;
    public string Status { get; init; } = default!;
    public DateTimeOffset? ExpiresAtUtc { get; init; }
}

public static class TenantSubscriptionQueries
{
    // The single status that replaced the old tenant fields, computed in SQL with the same rules as
    // TenantSubscription.SummaryStatus: Suspended, Active (a module is usable), Expired (was active once), Pending.
    public static IQueryable<TenantSubscriptionSummaryRow> Summaries(CoreDbContext db, DateTimeOffset now, int graceDays)
    {
        var endOfGrace = now.AddDays(-graceDays);
        var active = nameof(SubscriptionStatus.Active);
        var expired = nameof(SubscriptionStatus.Expired);
        var pending = nameof(SubscriptionStatus.Pending);
        var suspended = nameof(SubscriptionStatus.Suspended);

        return from s in db.TenantSubscriptions.AsNoTracking()
               join p in db.TenantPlans.AsNoTracking() on s.PlanId equals p.Id
               select new TenantSubscriptionSummaryRow
               {
                   TenantId = s.TenantId,
                   PlanCode = p.Code,
                   Status = s.IsSuspended
                       ? suspended
                       : db.TenantSubscriptionModules.Any(m => m.TenantSubscriptionId == s.Id &&
                                                               (m.State == SubscriptionModuleState.Active || m.State == SubscriptionModuleState.PastDue) &&
                                                               ((m.PaidThroughUtc == null && m.IsLegacyOpenEnded) || m.PaidThroughUtc > endOfGrace))
                           ? active
                           : db.TenantSubscriptionModules.Any(m => m.TenantSubscriptionId == s.Id &&
                                                                   m.State != SubscriptionModuleState.Removed &&
                                                                   m.ActivatedAtUtc != null)
                               ? expired
                               : pending,
                   ExpiresAtUtc = db.TenantSubscriptionModules
                       .Where(m => m.TenantSubscriptionId == s.Id &&
                                   (m.State == SubscriptionModuleState.Active || m.State == SubscriptionModuleState.PastDue))
                       .Min(m => m.PaidThroughUtc)
               };
    }

    public static Task<TenantSubscription?> LoadTrackedAsync(CoreDbContext db, Guid tenantId, CancellationToken ct)
        => db.TenantSubscriptions.Include(s => s.Modules).FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
}
