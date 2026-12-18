using Erp.Modules.Accounting.Data;
using Erp.Modules.Accounting.Entities;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Accounting.Handlers;

// Inpatient deposits and deposit refunds in the patient's account of the admission, read by the running bill. The
// deposit or refund id is the entry id, so a redelivered event (or a second event for the same id) adds nothing.
public sealed class PatientDepositHandlers :
    INotificationHandler<PatientDepositRecordedIntegrationEvent>,
    INotificationHandler<PatientDepositRefundedIntegrationEvent>
{
    private readonly AccountingDbContext _db;

    public PatientDepositHandlers(AccountingDbContext db)
    {
        _db = db;
    }

    public Task Handle(PatientDepositRecordedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(PatientDepositHandlers), async token =>
        {
            if (await _db.PatientAccountEntries.AnyAsync(e => e.Id == notification.DepositId, token))
                return;
            _db.PatientAccountEntries.Add(PatientAccountEntry.Create(
                notification.DepositId, notification.TenantId, notification.PatientId, EncounterTypes.Inpatient, notification.AdmissionId,
                AccountEntryType.Deposit, notification.Amount, notification.Currency, notification.Method, notification.ReceiptNumber,
                notification.ReceivedAtUtc, DateTimeOffset.UtcNow));
        }, ct);

    public Task Handle(PatientDepositRefundedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(PatientDepositHandlers), async token =>
        {
            if (await _db.PatientAccountEntries.AnyAsync(e => e.Id == notification.RefundId, token))
                return;
            _db.PatientAccountEntries.Add(PatientAccountEntry.Create(
                notification.RefundId, notification.TenantId, notification.PatientId, EncounterTypes.Inpatient, notification.AdmissionId,
                AccountEntryType.DepositRefund, notification.Amount, notification.Currency, notification.Method, null,
                notification.RefundedAtUtc, DateTimeOffset.UtcNow));
        }, ct);
}
