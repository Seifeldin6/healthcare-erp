using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Entities;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Patients;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Consultations.Handlers;

// Applies a patient merge decided in Core: the source patient's consultations with an independent consultant or at the
// merging tenant, and their prescriptions, move to the target patient. Consultations at another tenant never move. A
// mergeable source never signed in to the app, so these are consultations a guardian requested for a desk-registered
// child. Every moved row is recorded, so an undo moves exactly those rows back.
public sealed class PatientMergeHandlers :
    INotificationHandler<PatientsMergedIntegrationEvent>,
    INotificationHandler<PatientMergeUndoneIntegrationEvent>
{
    private static readonly Type[] MovedTypes = [typeof(Consultation), typeof(Prescription)];

    private readonly ConsultationsDbContext _db;

    public PatientMergeHandlers(ConsultationsDbContext db)
    {
        _db = db;
    }

    public Task Handle(PatientsMergedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(PatientMergeHandlers), async token =>
        {
            var now = DateTimeOffset.UtcNow;
            var (source, target) = (notification.SourcePatientId, notification.TargetPatientId);
            if (!await PatientRecordMoves.MayApplyMergeAsync(_db, notification.MergeId, token))
                return;

            var consultationIds = await _db.Consultations.IgnoreQueryFilters()
                .Where(c => c.PatientId == source && (c.TenantId == null || c.TenantId == notification.TenantId))
                .Select(c => c.Id).ToArrayAsync(token);

            await PatientRecordMoves.MoveAsync<Consultation>(_db, notification.MergeId, source, target, "Id", consultationIds, now, token);
            await PatientRecordMoves.MoveAsync<Prescription>(_db, notification.MergeId, source, target, "ConsultationId", consultationIds, now, token);
        }, ct);

    public Task Handle(PatientMergeUndoneIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(PatientMergeHandlers),
            token => PatientRecordMoves.RevertAsync(_db, notification.MergeId, notification.SourcePatientId, notification.TargetPatientId, MovedTypes, DateTimeOffset.UtcNow, token), ct);
}
