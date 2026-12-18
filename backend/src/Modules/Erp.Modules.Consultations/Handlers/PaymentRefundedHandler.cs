using Erp.Modules.Consultations.Data;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Consultations.Handlers;

public sealed class PaymentRefundedHandler : INotificationHandler<PaymentRefundedIntegrationEvent>
{
    private readonly ConsultationsDbContext _db;

    public PaymentRefundedHandler(ConsultationsDbContext db)
    {
        _db = db;
    }

    public Task Handle(PaymentRefundedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(PaymentRefundedHandler), token => HandlePaymentRefundedIntegrationEventAsync(notification, token), ct);

    private async Task HandlePaymentRefundedIntegrationEventAsync(PaymentRefundedIntegrationEvent notification, CancellationToken ct)
    {
        if (!string.Equals(notification.ReferenceModule, ModuleNames.Consultations, StringComparison.OrdinalIgnoreCase))
            return;

        // Idempotent: a replayed event leaves the first recorded refund untouched.
        await _db.Consultations
            .Where(c => c.Id == notification.ReferenceEntityId && !c.IsDeleted && c.RefundedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(c => c.RefundedAtUtc, notification.RefundedAtUtc)
                .SetProperty(c => c.RefundReferenceId, notification.RefundReferenceId)
                .SetProperty(c => c.UpdatedAt, DateTimeOffset.UtcNow), ct);
    }
}
