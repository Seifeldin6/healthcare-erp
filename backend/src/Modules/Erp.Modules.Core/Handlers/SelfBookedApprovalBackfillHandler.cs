using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Handlers;

// Grandfathered approvals are retired: only an online booking or an approval in the app grants cross-tenant history. A
// tenant the patient booked online keeps its access as a SelfBooked row, whichever runs first, this handler or the Core
// migration that revokes the Grandfathered rows. A tenant the patient (or a guardian) revoked in the app stays revoked. A
// concurrent grant hits the unique active index and the retried message finds the winner.
public sealed class SelfBookedApprovalBackfillHandler : INotificationHandler<SelfBookedApprovalBackfillIntegrationEvent>
{
    private const string GrandfatheredRetiredReason =
        "Grandfathered access retired: only an online booking or an approval in the app grants cross-tenant history.";

    private readonly CoreDbContext _db;

    public SelfBookedApprovalBackfillHandler(CoreDbContext db)
    {
        _db = db;
    }

    public Task Handle(SelfBookedApprovalBackfillIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(SelfBookedApprovalBackfillHandler), async token =>
        {
            var rows = await _db.PatientTenantHistoryApprovals
                .Where(a => a.PatientId == notification.PatientId && a.TenantId == notification.TenantId)
                .ToListAsync(token);
            if (rows.Any(a => a.RevokedByUserId != null))
                return;

            var active = rows.FirstOrDefault(a => a.RevokedAtUtc == null);
            if (active is not null && active.Source != PatientTenantHistoryApproval.SourceGrandfathered)
                return;

            var now = DateTimeOffset.UtcNow;
            if (active is not null)
            {
                // Same audit row as the Core migration writes, so both run orders leave the same trail.
                active.RevokeBySystem(now);
                _db.AuditLogs.Add(AuditLog.Create(
                    null, notification.TenantId, ModuleNames.Core, nameof(PatientTenantHistoryApproval), active.Id.ToString(),
                    AuditActionType.RevokeTenantHistoryAccess, null,
                    JsonSerializer.Serialize(new { notification.PatientId, notification.TenantId, Source = PatientTenantHistoryApproval.SourceGrandfathered }),
                    GrandfatheredRetiredReason));
                await _db.SaveChangesAsync(token);
            }

            var approval = PatientTenantHistoryApproval.GrantBySelfBooking(notification.PatientId, notification.TenantId, null, now);
            _db.PatientTenantHistoryApprovals.Add(approval);
            _db.AuditLogs.Add(AuditLog.Create(
                null, notification.TenantId, ModuleNames.Core, nameof(PatientTenantHistoryApproval), approval.Id.ToString(),
                AuditActionType.GrantTenantHistoryAccess, null,
                JsonSerializer.Serialize(new { notification.PatientId, notification.TenantId, approval.Source }),
                "Online booking at this tenant; grandfathered access retired."));
        }, ct);
}
