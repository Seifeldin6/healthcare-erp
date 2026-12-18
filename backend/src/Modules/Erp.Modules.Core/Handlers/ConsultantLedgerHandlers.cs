using Erp.Modules.Core.Data;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.Payouts;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Handlers;

// A completed consultation starts the payout hold of its earnings (Payouts:HoldDays). A consultation without a paid
// payment has nothing to release, and the handler completes.
public sealed class ConsultantLedgerHandlers : INotificationHandler<ConsultationCompletedIntegrationEvent>
{
    private readonly CoreDbContext _db;
    private readonly PayoutOptions _options;

    public ConsultantLedgerHandlers(CoreDbContext db, IOptions<PayoutOptions> options)
    {
        _db = db;
        _options = options.Value;
    }

    public Task Handle(ConsultationCompletedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(ConsultantLedgerHandlers), token => ScheduleAsync(notification, token), ct);

    private async Task ScheduleAsync(ConsultationCompletedIntegrationEvent notification, CancellationToken ct)
    {
        var paymentId = await _db.Payments.AsNoTracking()
            .Where(p => p.ReferenceModule == ModuleNames.Consultations &&
                        p.ReferenceEntityId == notification.ConsultationId &&
                        p.Status != PaymentStatus.Failed &&
                        !p.IsDeleted)
            .Select(p => (Guid?)p.Id)
            .FirstOrDefaultAsync(ct);
        if (paymentId is null)
            return;

        await ConsultantLedger.ScheduleReleaseAsync(_db, paymentId.Value, notification.CompletedAtUtc.AddDays(_options.HoldDays), DateTimeOffset.UtcNow, ct);
    }
}
