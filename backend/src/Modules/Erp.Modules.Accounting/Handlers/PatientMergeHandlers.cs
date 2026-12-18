using Erp.Modules.Accounting.Data;
using Erp.Modules.Accounting.Entities;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Patients;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Accounting.Handlers;

// Applies a patient merge decided in Core to the charge store: the source patient's charge items and account entries
// (deposits, deposit refunds) at the merging tenant move to the target patient, so the running bill is never split
// across two ids. Every moved row is recorded, so an undo moves exactly those rows back.
public sealed class PatientMergeHandlers :
    INotificationHandler<PatientsMergedIntegrationEvent>,
    INotificationHandler<PatientMergeUndoneIntegrationEvent>
{
    private static readonly Type[] MovedTypes = [typeof(ChargeItem), typeof(PatientAccountEntry)];

    private readonly AccountingDbContext _db;

    public PatientMergeHandlers(AccountingDbContext db)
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

            // The source's open admissions that Inpatient keeps on the source (both patients in hospital) keep their charges
            // and deposits there too, so each admission's bill stays on one patient.
            var kept = (notification.KeptSourceAdmissionIds ?? []).ToArray();
            var chargeIds = await _db.ChargeItems
                .Where(c => c.TenantId == notification.TenantId && c.PatientId == source &&
                            !(c.EncounterType == EncounterTypes.Inpatient && kept.Contains(c.EncounterId)))
                .Select(c => c.Id).ToArrayAsync(token);
            var entryIds = await _db.PatientAccountEntries
                .Where(e => e.TenantId == notification.TenantId && e.PatientId == source &&
                            !(e.EncounterType == EncounterTypes.Inpatient && kept.Contains(e.EncounterId)))
                .Select(e => e.Id).ToArrayAsync(token);

            await PatientRecordMoves.MoveAsync<ChargeItem>(_db, notification.MergeId, source, target, "Id", chargeIds, now, token);
            await PatientRecordMoves.MoveAsync<PatientAccountEntry>(_db, notification.MergeId, source, target, "Id", entryIds, now, token);
        }, ct);

    public Task Handle(PatientMergeUndoneIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(PatientMergeHandlers),
            token => PatientRecordMoves.RevertAsync(_db, notification.MergeId, notification.SourcePatientId, notification.TargetPatientId, MovedTypes, DateTimeOffset.UtcNow, token), ct);
}
