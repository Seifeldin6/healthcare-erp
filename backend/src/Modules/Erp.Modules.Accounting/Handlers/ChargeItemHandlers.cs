using Erp.Modules.Accounting.Data;
using Erp.Modules.Accounting.Entities;
using Erp.Modules.Accounting.Services;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Accounting.Handlers;

// The charge items store. Delivery is idempotent twice over: the inbox skips a redelivered event, and the item id (the
// event's ChargeItemId) is the primary key, so a second event for the same item adds nothing. A void that arrives before
// its item is kept and applied when the item arrives; the per-item advisory lock orders the two.
public sealed class ChargeableServiceRenderedHandler : INotificationHandler<ChargeableServiceRenderedIntegrationEvent>
{
    private readonly AccountingDbContext _db;

    public ChargeableServiceRenderedHandler(AccountingDbContext db)
    {
        _db = db;
    }

    public Task Handle(ChargeableServiceRenderedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(ChargeableServiceRenderedHandler), token => StoreAsync(notification, token), ct);

    private async Task StoreAsync(ChargeableServiceRenderedIntegrationEvent notification, CancellationToken ct)
    {
        var item = ChargeableServiceContract.Normalize(notification);
        await AccountingLocks.LockChargeItemAsync(_db, item.ChargeItemId, ct);

        if (await _db.ChargeItems.AnyAsync(c => c.Id == item.ChargeItemId, ct))
            return;

        var charge = ChargeItem.FromEvent(item, notification.EventId, DateTimeOffset.UtcNow);
        var earlierVoid = await _db.ChargeItemVoids.AsNoTracking().FirstOrDefaultAsync(v => v.ChargeItemId == item.ChargeItemId, ct);
        if (earlierVoid is not null && earlierVoid.TenantId == item.TenantId)
            charge.Void(earlierVoid.ReasonCode, earlierVoid.VoidedByUserId, earlierVoid.VoidedAtUtc);

        _db.ChargeItems.Add(charge);
    }
}

public sealed class ChargeableServiceVoidedHandler : INotificationHandler<ChargeableServiceVoidedIntegrationEvent>
{
    private readonly AccountingDbContext _db;

    public ChargeableServiceVoidedHandler(AccountingDbContext db)
    {
        _db = db;
    }

    public Task Handle(ChargeableServiceVoidedIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(ChargeableServiceVoidedHandler), token => VoidAsync(notification, token), ct);

    private async Task VoidAsync(ChargeableServiceVoidedIntegrationEvent notification, CancellationToken ct)
    {
        await AccountingLocks.LockChargeItemAsync(_db, notification.ChargeItemId, ct);

        if (!await _db.ChargeItemVoids.AnyAsync(v => v.ChargeItemId == notification.ChargeItemId, ct))
        {
            _db.ChargeItemVoids.Add(ChargeItemVoid.Create(
                notification.ChargeItemId,
                notification.TenantId,
                notification.SourceModule,
                notification.ReasonCode,
                notification.VoidedByUserId,
                notification.VoidedAtUtc,
                DateTimeOffset.UtcNow));
        }

        // A void names its tenant; it never touches another tenant's item.
        var charge = await _db.ChargeItems.FirstOrDefaultAsync(c => c.Id == notification.ChargeItemId && c.TenantId == notification.TenantId, ct);
        charge?.Void(notification.ReasonCode, notification.VoidedByUserId, notification.VoidedAtUtc);
    }
}
