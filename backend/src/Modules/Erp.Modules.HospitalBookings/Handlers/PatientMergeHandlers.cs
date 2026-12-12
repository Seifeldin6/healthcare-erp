using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Entities;
using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Patients;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.HospitalBookings.Handlers;

// Applies a patient merge decided in Core to this module: the source patient's bookings, visits and visit prescriptions
// at the merging tenant's centers move to the target patient. Every moved row is recorded, so an undo moves exactly those
// rows back (rows created for the target after the merge stay with the target). Records at other tenants never move.
public sealed class PatientMergeHandlers :
    INotificationHandler<PatientsMergedIntegrationEvent>,
    INotificationHandler<PatientMergeUndoneIntegrationEvent>
{
    public const string BookingEntity = "Booking";
    public const string VisitEntity = "ClinicalVisit";
    public const string PrescriptionEntity = "VisitPrescription";

    private readonly HospitalBookingsDbContext _db;

    public PatientMergeHandlers(HospitalBookingsDbContext db)
    {
        _db = db;
    }

    public Task Handle(PatientsMergedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(PatientMergeHandlers), async token =>
        {
            var now = DateTimeOffset.UtcNow;
            var centers = _db.HospitalCenters.IgnoreQueryFilters().Where(h => h.TenantId == notification.TenantId).Select(h => h.Id);
            var source = notification.SourcePatientId;
            var target = notification.TargetPatientId;

            // A merge retried after the TenantAdmin undid it finds the undo's marker and moves nothing.
            await PatientRecordMoves.LockMergeAsync(_db, notification.MergeId, token);
            if (await IsUndoneAsync(notification.MergeId, token))
                return;

            var bookingIds = await _db.Bookings.IgnoreQueryFilters()
                .Where(b => b.PatientId == source && centers.Contains(b.HospitalCenterId))
                .Select(b => b.Id).ToListAsync(token);
            var visitIds = await _db.ClinicalVisits.IgnoreQueryFilters()
                .Where(v => v.PatientId == source && centers.Contains(v.HospitalCenterId))
                .Select(v => v.Id).ToListAsync(token);
            var prescriptionIds = await _db.VisitPrescriptions.IgnoreQueryFilters()
                .Where(p => p.PatientId == source && visitIds.Contains(p.ClinicalVisitId))
                .Select(p => p.Id).ToListAsync(token);

            await _db.Bookings.IgnoreQueryFilters().Where(b => bookingIds.Contains(b.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.PatientId, target).SetProperty(b => b.UpdatedAt, now), token);
            await _db.ClinicalVisits.IgnoreQueryFilters().Where(v => visitIds.Contains(v.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.PatientId, target).SetProperty(v => v.UpdatedAt, now), token);
            await _db.VisitPrescriptions.IgnoreQueryFilters().Where(p => prescriptionIds.Contains(p.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.PatientId, target).SetProperty(p => p.UpdatedAt, now), token);

            foreach (var id in bookingIds)
            {
                _db.PatientMergeMoves.Add(PatientMergeMove.Record(notification.MergeId, BookingEntity, id, source, target, now));
                _db.BookingHistories.Add(BookingHistory.Create(id, BookingHistoryAction.PatientMerged, notification.MergedByUserId, "PatientMerge",
                    notes: $"Patient record merged (merge {notification.MergeId}); the booking moved to the surviving patient."));
            }

            foreach (var id in visitIds)
                _db.PatientMergeMoves.Add(PatientMergeMove.Record(notification.MergeId, VisitEntity, id, source, target, now));
            foreach (var id in prescriptionIds)
                _db.PatientMergeMoves.Add(PatientMergeMove.Record(notification.MergeId, PrescriptionEntity, id, source, target, now));
        }, ct);

    public Task Handle(PatientMergeUndoneIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(PatientMergeHandlers), async token =>
        {
            var now = DateTimeOffset.UtcNow;
            await PatientRecordMoves.LockMergeAsync(_db, notification.MergeId, token);
            if (!await IsUndoneAsync(notification.MergeId, token))
            {
                var marker = PatientMergeMove.Record(notification.MergeId, PatientRecordMoves.MergeUndoneMarker, notification.MergeId,
                    notification.SourcePatientId, notification.TargetPatientId, now);
                marker.Revert(now);
                _db.PatientMergeMoves.Add(marker);
            }

            var moves = await _db.PatientMergeMoves.Where(m => m.MergeId == notification.MergeId && m.RevertedAtUtc == null).ToListAsync(token);
            if (moves.Count == 0)
                return;

            List<Guid> Ids(string type) => moves.Where(m => m.EntityType == type).Select(m => m.EntityId).ToList();
            var bookingIds = Ids(BookingEntity);
            var visitIds = Ids(VisitEntity);
            var prescriptionIds = Ids(PrescriptionEntity);
            var source = notification.SourcePatientId;
            var target = notification.TargetPatientId;

            await _db.Bookings.IgnoreQueryFilters().Where(b => bookingIds.Contains(b.Id) && b.PatientId == target)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.PatientId, source).SetProperty(b => b.UpdatedAt, now), token);
            await _db.ClinicalVisits.IgnoreQueryFilters().Where(v => visitIds.Contains(v.Id) && v.PatientId == target)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.PatientId, source).SetProperty(v => v.UpdatedAt, now), token);
            await _db.VisitPrescriptions.IgnoreQueryFilters().Where(p => prescriptionIds.Contains(p.Id) && p.PatientId == target)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.PatientId, source).SetProperty(p => p.UpdatedAt, now), token);

            foreach (var move in moves)
                move.Revert(now);
            foreach (var id in bookingIds)
            {
                _db.BookingHistories.Add(BookingHistory.Create(id, BookingHistoryAction.PatientMergeUndone, notification.UndoneByUserId, "PatientMerge",
                    notes: $"Patient merge {notification.MergeId} undone; the booking moved back to the original patient record."));
            }
        }, ct);

    private Task<bool> IsUndoneAsync(Guid mergeId, CancellationToken ct)
        => _db.PatientMergeMoves.AnyAsync(m => m.MergeId == mergeId && m.EntityType == PatientRecordMoves.MergeUndoneMarker, ct);
}
