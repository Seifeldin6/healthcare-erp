using Erp.Modules.Inpatient.Data;
using Erp.Modules.Inpatient.Entities;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Patients;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Erp.Modules.Inpatient.Handlers;

// Applies a patient merge decided in Core to this module: the source patient's admission requests and admissions at the
// merging tenant, with every record of those admissions (chart, orders, alerts, tasks, handover entries, deposits and
// refunds), move to the target patient. Every moved row is recorded, so an undo moves exactly those rows back.
public sealed class PatientMergeHandlers :
    INotificationHandler<PatientsMergedIntegrationEvent>,
    INotificationHandler<PatientMergeUndoneIntegrationEvent>
{
    private static readonly Type[] MovedTypes =
    [
        typeof(AdmissionRequest), typeof(Admission), typeof(AdmissionDeposit), typeof(AdmissionDepositRefund), typeof(VitalSignsRecord),
        typeof(EarlyWarningAlert), typeof(MedicationOrder), typeof(MedicationAdministration), typeof(MedicationSafetyFlag), typeof(ClinicalNote),
        typeof(HandoverEntry), typeof(ProcedureRecord), typeof(ConsumableUsage), typeof(WardTask)
    ];

    private readonly InpatientDbContext _db;
    private readonly ILogger<PatientMergeHandlers> _logger;

    public PatientMergeHandlers(InpatientDbContext db, ILogger<PatientMergeHandlers> logger)
    {
        _db = db;
        _logger = logger;
    }

    public Task Handle(PatientsMergedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(PatientMergeHandlers), async token =>
        {
            var now = DateTimeOffset.UtcNow;
            var (merge, source, target) = (notification.MergeId, notification.SourcePatientId, notification.TargetPatientId);
            if (!await PatientRecordMoves.MayApplyMergeAsync(_db, merge, token))
                return;

            // One open admission per patient: when both records were in hospital at merge time, the source's open admissions
            // (and their records) stay on the source until the desk discharges or cancels one of them. The set fixed by Core
            // is the one Accounting also keeps; an admission of the target recorded after the merge decision still keeps the
            // source's open admission here, so the target never ends up with two.
            var kept = new HashSet<Guid>(notification.KeptSourceAdmissionIds ?? []);
            var targetIsAdmitted = await _db.Admissions.AnyAsync(a => a.TenantId == notification.TenantId && a.PatientId == target &&
                                                                     (a.Status == AdmissionStatus.Admitted || a.Status == AdmissionStatus.DischargeOrdered), token);
            if (targetIsAdmitted)
            {
                var openOnSource = await _db.Admissions
                    .Where(a => a.TenantId == notification.TenantId && a.PatientId == source &&
                                (a.Status == AdmissionStatus.Admitted || a.Status == AdmissionStatus.DischargeOrdered))
                    .Select(a => a.Id).ToListAsync(token);
                foreach (var id in openOnSource.Where(id => !kept.Contains(id)))
                {
                    kept.Add(id);
                    if (notification.KeptSourceAdmissionIds is not null)
                        _logger.LogWarning("Patient merge {MergeId}: the target was admitted after the merge decision; admission {AdmissionId} stays on the source while its charges moved.", merge, id);
                }
            }

            if (kept.Count > 0)
                _logger.LogWarning("Patient merge {MergeId}: both patients have an open admission; the source's open admission was not moved.", merge);

            var keptIds = kept.ToArray();
            var admissionIds = await _db.Admissions
                .Where(a => a.TenantId == notification.TenantId && a.PatientId == source && !keptIds.Contains(a.Id))
                .Select(a => a.Id).ToArrayAsync(token);

            var requestIds = await _db.AdmissionRequests
                .Where(r => r.TenantId == notification.TenantId && r.PatientId == source && (r.AdmissionId == null || admissionIds.Contains(r.AdmissionId.Value)))
                .Select(r => r.Id).ToArrayAsync(token);

            await PatientRecordMoves.MoveAsync<AdmissionRequest>(_db, merge, source, target, "Id", requestIds, now, token);
            await PatientRecordMoves.MoveAsync<Admission>(_db, merge, source, target, "Id", admissionIds, now, token);
            await PatientRecordMoves.MoveAsync<AdmissionDeposit>(_db, merge, source, target, "AdmissionId", admissionIds, now, token);
            await PatientRecordMoves.MoveAsync<AdmissionDepositRefund>(_db, merge, source, target, "AdmissionId", admissionIds, now, token);
            await PatientRecordMoves.MoveAsync<VitalSignsRecord>(_db, merge, source, target, "AdmissionId", admissionIds, now, token);
            await PatientRecordMoves.MoveAsync<EarlyWarningAlert>(_db, merge, source, target, "AdmissionId", admissionIds, now, token);
            await PatientRecordMoves.MoveAsync<MedicationOrder>(_db, merge, source, target, "AdmissionId", admissionIds, now, token);
            await PatientRecordMoves.MoveAsync<MedicationAdministration>(_db, merge, source, target, "AdmissionId", admissionIds, now, token);
            await PatientRecordMoves.MoveAsync<MedicationSafetyFlag>(_db, merge, source, target, "AdmissionId", admissionIds, now, token);
            await PatientRecordMoves.MoveAsync<ClinicalNote>(_db, merge, source, target, "AdmissionId", admissionIds, now, token);
            await PatientRecordMoves.MoveAsync<HandoverEntry>(_db, merge, source, target, "AdmissionId", admissionIds, now, token);
            await PatientRecordMoves.MoveAsync<ProcedureRecord>(_db, merge, source, target, "AdmissionId", admissionIds, now, token);
            await PatientRecordMoves.MoveAsync<ConsumableUsage>(_db, merge, source, target, "AdmissionId", admissionIds, now, token);
            await PatientRecordMoves.MoveAsync<WardTask>(_db, merge, source, target, "AdmissionId", admissionIds, now, token);
        }, ct);

    public Task Handle(PatientMergeUndoneIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(PatientMergeHandlers),
            token => PatientRecordMoves.RevertAsync(_db, notification.MergeId, notification.SourcePatientId, notification.TargetPatientId, MovedTypes, DateTimeOffset.UtcNow, token), ct);
}
