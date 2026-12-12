using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Enums;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Pagination;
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
        var counts = await _db.ConsultantProfiles
            .AsNoTracking()
            .Where(p => !p.IsDeleted)
            .GroupBy(p => p.AccountStatus)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status, x => x.Count, ct);

        var active = counts.GetValueOrDefault(ConsultantAccountStatus.Active);
        var suspended = counts.GetValueOrDefault(ConsultantAccountStatus.Suspended);
        return new ConsultantSubscriptionMetrics(active + suspended, active, 0, suspended, 0, 0);
    }

    public async Task<PagedResult<ConsultantSubscriberRow>> ListConsultantSubscribersAsync(ConsultantSubscriberQuery query, CancellationToken ct = default)
    {
        var profiles = _db.ConsultantProfiles.AsNoTracking();
        if (query.UserIds is not null)
        {
            var userIds = query.UserIds.ToList();
            profiles = profiles.Where(p => userIds.Contains(p.UserId));
        }

        if (query.Status.HasValue)
            profiles = profiles.Where(p => p.AccountStatus == query.Status.Value);

        profiles = query.Descending
            ? profiles.OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id)
            : profiles.OrderBy(p => p.CreatedAt).ThenBy(p => p.Id);

        // The caller bounds the page size (100 for console pages, the export limit for exports).
        var pageNumber = Math.Max(1, query.PageNumber);
        var pageSize = Math.Max(1, query.PageSize);
        var total = await profiles.CountAsync(ct);
        var since = query.Now.AddDays(-30);
        var items = await profiles
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(p => new
            {
                p.Id,
                p.UserId,
                p.TenantId,
                p.Specialization,
                p.VerificationStatus,
                p.AccountStatus,
                p.StatusReason,
                p.StatusChangedAtUtc,
                p.IsAvailableForRequests,
                p.CreatedAt,
                Completed = _db.Consultations.Count(c => c.ConsultantProfileId == p.Id &&
                                                         c.Status == ConsultationStatus.Completed &&
                                                         c.CompletedAtUtc >= since)
            })
            .ToListAsync(ct);

        return PagedResult<ConsultantSubscriberRow>.Create(
            items.Select(p => new ConsultantSubscriberRow(
                p.Id,
                p.UserId,
                p.TenantId,
                p.Specialization.ToString(),
                p.VerificationStatus.ToString(),
                p.AccountStatus.ToString(),
                p.StatusReason,
                p.StatusChangedAtUtc,
                p.IsAvailableForRequests,
                p.CreatedAt,
                p.Completed)).ToList(),
            total,
            pageNumber,
            pageSize);
    }

    public async Task<ConsultantAccountInfo?> GetConsultantAccountAsync(Guid consultantProfileId, CancellationToken ct = default)
    {
        var p = await _db.ConsultantProfiles
            .AsNoTracking()
            .Where(p => p.Id == consultantProfileId && !p.IsDeleted)
            .Select(p => new { p.Id, p.UserId, p.TenantId, p.AccountStatus, p.VerificationStatus })
            .FirstOrDefaultAsync(ct);
        return p is null ? null : new ConsultantAccountInfo(p.Id, p.UserId, p.TenantId, p.AccountStatus.ToString(), p.VerificationStatus.ToString());
    }

    public async Task<ConsultationPaymentTarget?> GetConsultationPaymentTargetAsync(Guid consultationId, CancellationToken ct = default)
    {
        var row = await (
            from c in _db.Consultations.AsNoTracking()
            join p in _db.ConsultantProfiles.AsNoTracking() on c.ConsultantProfileId equals p.Id
            where c.Id == consultationId && !c.IsDeleted && !p.IsDeleted
            select new
            {
                ProfileId = p.Id,
                p.UserId,
                p.TenantId,
                c.PatientId,
                c.AgreedFeeAmount,
                c.Status,
                c.AvailabilitySlotId,
                c.ExpiresAtUtc,
                c.ActingGuardianPatientId
            }).FirstOrDefaultAsync(ct);

        if (row is null)
            return null;

        var hasValidSlotHold = true;
        if (row.AvailabilitySlotId.HasValue)
        {
            var slotId = row.AvailabilitySlotId.Value;
            hasValidSlotHold = await _db.AvailabilitySlots
                .AsNoTracking()
                .AnyAsync(s => s.Id == slotId && !s.IsDeleted && s.Status == SlotStatus.Held && s.ConsultationId == consultationId, ct);
        }

        return new ConsultationPaymentTarget(
            row.ProfileId,
            row.UserId,
            row.TenantId,
            row.PatientId,
            row.AgreedFeeAmount,
            row.Status.ToString(),
            row.Status == ConsultationStatus.AcceptedAwaitingPayment,
            hasValidSlotHold,
            row.Status == ConsultationStatus.AwaitingFeeApproval,
            row.Status == ConsultationStatus.Cancelled,
            row.Status == ConsultationStatus.Expired || row.ExpiresAtUtc <= DateTimeOffset.UtcNow,
            row.ActingGuardianPatientId);
    }
}
