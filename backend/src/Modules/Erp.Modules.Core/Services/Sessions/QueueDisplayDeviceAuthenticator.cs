using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Services.Sessions;

public sealed class QueueDisplayDeviceAuthenticator : IQueueDisplayDeviceAuthenticator
{
    private readonly CoreDbContext _db;

    public QueueDisplayDeviceAuthenticator(CoreDbContext db)
    {
        _db = db;
    }

    public async Task<QueueDisplayCredential?> AuthenticateAsync(string? rawKey, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(rawKey) || rawKey.Length > 200)
            return null;

        var hash = RegisteredDevice.HashKey(rawKey.Trim());
        var device = await (from d in _db.RegisteredDevices.AsNoTracking()
                            join t in _db.Tenants.AsNoTracking() on d.TenantId equals t.Id
                            where d.DeviceKeyHash == hash && d.Kind == DeviceKind.QueueDisplay && d.Status == DeviceStatus.Active && t.IsActive
                            select new { d.Id, d.TenantId, d.BranchId })
            .FirstOrDefaultAsync(ct);
        if (device is null)
            return null;

        // Last seen is recorded at most once a minute, although the screen polls every few seconds.
        var now = DateTimeOffset.UtcNow;
        var staleBefore = now.AddMinutes(-1);
        await _db.RegisteredDevices
            .Where(d => d.Id == device.Id && (d.LastSeenAtUtc == null || d.LastSeenAtUtc < staleBefore))
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.LastSeenAtUtc, now), ct);

        return new QueueDisplayCredential(device.Id, device.TenantId, device.BranchId);
    }
}
