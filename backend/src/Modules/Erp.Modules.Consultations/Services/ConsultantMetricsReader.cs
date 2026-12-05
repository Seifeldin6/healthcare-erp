using Erp.Modules.Consultations.Data;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Consultations.Services;

public sealed class ConsultantMetricsReader : IConsultantMetricsReader
{
    private readonly ConsultationsDbContext _db;

    public ConsultantMetricsReader(ConsultationsDbContext db)
    {
        _db = db;
    }

    public async Task<ConsultantSubscriptionMetrics> GetSubscriptionMetricsAsync(CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var soon = now.AddDays(30);

        var profiles = await _db.ConsultantProfiles
            .AsNoTracking()
            .Where(p => !p.IsDeleted)
            .Select(p => new { p.SubscriptionStatus, p.SubscriptionExpiresAtUtc })
            .ToListAsync(ct);

        return new ConsultantSubscriptionMetrics(
            Total: profiles.Count,
            Active: profiles.Count(p => p.SubscriptionStatus == SubscriptionStatus.Active),
            Pending: profiles.Count(p => p.SubscriptionStatus == SubscriptionStatus.Pending),
            Suspended: profiles.Count(p => p.SubscriptionStatus == SubscriptionStatus.Suspended),
            Expired: profiles.Count(p => p.SubscriptionStatus == SubscriptionStatus.Expired),
            ExpiringWithin30Days: profiles.Count(p =>
                p.SubscriptionStatus == SubscriptionStatus.Active &&
                p.SubscriptionExpiresAtUtc.HasValue &&
                p.SubscriptionExpiresAtUtc.Value > now &&
                p.SubscriptionExpiresAtUtc.Value <= soon));
    }

    public async Task<ConsultationPaymentTarget?> GetConsultationPaymentTargetAsync(Guid consultationId, CancellationToken ct = default)
    {
        return await (
            from c in _db.Consultations.AsNoTracking()
            join p in _db.ConsultantProfiles.AsNoTracking() on c.ConsultantProfileId equals p.Id
            where c.Id == consultationId && !c.IsDeleted && !p.IsDeleted
            select new ConsultationPaymentTarget(p.Id, p.UserId, p.TenantId)
        ).FirstOrDefaultAsync(ct);
    }
}
