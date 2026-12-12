using Erp.Modules.Core.Data;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Services;

public sealed class RefundApprovalPolicyReader : IRefundApprovalPolicyReader
{
    private readonly CoreDbContext _db;

    public RefundApprovalPolicyReader(CoreDbContext db)
    {
        _db = db;
    }

    public Task<bool> CanReceptionRefundWithoutApprovalAsync(Guid tenantId, CancellationToken ct = default)
        => _db.Tenants
            .AsNoTracking()
            .AnyAsync(t => t.Id == tenantId && t.RefundApprovalMode == RefundApprovalMode.ReceptionAllowed, ct);
}
