using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Enums;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Consultations.Services;

public sealed class ConsultationConsentReader : IConsultationConsentReader
{
    public static readonly TimeSpan AccessWindowAfterEnd = TimeSpan.FromDays(30);

    private readonly ConsultationsDbContext _db;

    public ConsultationConsentReader(ConsultationsDbContext db)
    {
        _db = db;
    }

    public Task<bool> HasClinicalSummaryConsentAsync(
        Guid patientId,
        Guid consultantUserId,
        CancellationToken ct = default)
    {
        var profileIds = _db.ConsultantProfiles
            .AsNoTracking()
            .Where(p => p.UserId == consultantUserId && !p.IsDeleted)
            .Select(p => p.Id);

        // Access lasts from the request until 30 days after the consultation ends (completed, cancelled, rejected or expired).
        // A request still waiting for acceptance, fee approval or payment is bounded by its ExpiresAtUtc like an expired
        // one, even before the background job marks it.
        var windowStartOffset = DateTimeOffset.UtcNow - AccessWindowAfterEnd;
        var windowStartUtc = windowStartOffset.UtcDateTime;

        return _db.Consultations
            .AsNoTracking()
            .AnyAsync(c => c.PatientId == patientId &&
                           !c.IsDeleted &&
                           c.ClinicalSummaryConsentGranted &&
                           profileIds.Contains(c.ConsultantProfileId) &&
                           (c.Status == ConsultationStatus.Completed
                               ? c.CompletedAtUtc != null && c.CompletedAtUtc >= windowStartUtc
                               : c.Status == ConsultationStatus.Cancelled
                                   ? c.CancelledAtUtc != null && c.CancelledAtUtc >= windowStartOffset
                                   : c.Status == ConsultationStatus.Rejected
                                       ? c.RejectedAtUtc != null && c.RejectedAtUtc >= windowStartOffset
                                       : c.Status == ConsultationStatus.Expired
                                           ? c.ExpiresAtUtc >= windowStartUtc
                                           : c.Status == ConsultationStatus.Pending ||
                                             c.Status == ConsultationStatus.PendingApproval ||
                                             c.Status == ConsultationStatus.AwaitingFeeApproval ||
                                             c.Status == ConsultationStatus.AcceptedAwaitingPayment
                                               ? c.ExpiresAtUtc >= windowStartUtc
                                               : true), ct);
    }
}
