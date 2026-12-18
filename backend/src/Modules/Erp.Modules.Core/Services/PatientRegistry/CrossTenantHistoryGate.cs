using Erp.Modules.Core.Data;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Services.PatientRegistry;

// Cross-tenant history needs both the platform-wide history-sharing consent and the patient's approval of this tenant
// (owner decision M-02). A file opened at the tenant does not count: a walk-in, a desk registration or a link opens one
// in the same flow, so only the patient's own act in the app (an approval, or a confirmed online booking, recorded as a
// SelfBooked approval row) does. Every source is a row the patient can see and revoke.
public sealed class CrossTenantHistoryGate : ICrossTenantHistoryGate
{
    private readonly CoreDbContext _db;
    private readonly IPatientConsentReader _consents;

    public CrossTenantHistoryGate(CoreDbContext db, IPatientConsentReader consents)
    {
        _db = db;
        _consents = consents;
    }

    public async Task<CrossTenantHistoryDecision> EvaluateAsync(Guid patientId, Guid tenantId, CancellationToken ct = default)
    {
        var historySharing = await _consents.HasActiveConsentAsync(patientId, ConsentType.HistorySharing, ct);
        if (tenantId == Guid.Empty)
            return new CrossTenantHistoryDecision(historySharing, false);

        var approved = await _db.PatientTenantHistoryApprovals.AsNoTracking()
                           .AnyAsync(a => a.PatientId == patientId && a.TenantId == tenantId && a.RevokedAtUtc == null, ct);
        return new CrossTenantHistoryDecision(historySharing, approved);
    }
}
