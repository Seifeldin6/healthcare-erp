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

// The child's record keeps the latest weight a guardian entered or confirmed on a consultation request, with the time and
// the guardian. The audit entry carries no tenant: consultations are not tenant-bound and the guardian acts outside any tenant.
public sealed class DependentWeightRecordedHandler : INotificationHandler<DependentWeightRecordedIntegrationEvent>
{
    private readonly CoreDbContext _db;

    public DependentWeightRecordedHandler(CoreDbContext db)
    {
        _db = db;
    }

    public Task Handle(DependentWeightRecordedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(DependentWeightRecordedHandler), token => RecordAsync(notification, token), ct);

    private async Task RecordAsync(DependentWeightRecordedIntegrationEvent notification, CancellationToken ct)
    {
        var patient = await _db.Patients.FirstOrDefaultAsync(p => p.Id == notification.DependentPatientId && !p.IsDeleted, ct);
        if (patient is null)
            return;

        var previous = new { patient.WeightKg, patient.WeightRecordedAtUtc };
        if (!patient.RecordWeight(notification.WeightKg, notification.RecordedAtUtc, notification.GuardianUserId))
            return;

        _db.AuditLogs.Add(AuditLog.Create(
            notification.GuardianUserId,
            null,
            ModuleNames.Core,
            nameof(Patient),
            patient.Id.ToString(),
            AuditActionType.RecordDependentWeight,
            JsonSerializer.Serialize(previous),
            JsonSerializer.Serialize(new
            {
                patient.WeightKg,
                patient.WeightRecordedAtUtc,
                notification.GuardianPatientId,
                notification.ConsultationId
            }),
            null));

        await _db.SaveChangesAsync(ct);
    }
}
