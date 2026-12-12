using Erp.Modules.Core.Data;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Services;

// The refund approval codes other modules use for desk refunds. Each use runs in its own Core transaction, which commits
// whether the code is accepted or refused (failed attempts and their audit rows always persist).
public sealed class RefundApprovalCodes : IRefundApprovalCodes
{
    private readonly CoreDbContext _db;
    private readonly RefundApprovalCodeService _codes;

    public RefundApprovalCodes(CoreDbContext db, RefundApprovalCodeService codes)
    {
        _db = db;
        _codes = codes;
    }

    public async Task<RefundApprovalCodeIssueStatus> CheckIssuerAsync(Guid tenantId, Guid issuerUserId, CancellationToken ct = default)
        => (await ResolveIssuerAsync(tenantId, issuerUserId, ct)).Status;

    public async Task<RefundApprovalCodeIssue> IssueAsync(Guid tenantId, RefundApprovalTarget target, Guid issuerUserId, CancellationToken ct = default)
    {
        var (status, issuer) = await ResolveIssuerAsync(tenantId, issuerUserId, ct);
        if (status != RefundApprovalCodeIssueStatus.Issued)
            return new RefundApprovalCodeIssue(status);

        var issued = await _codes.IssueAsync(tenantId, target, issuer!, ct);
        return new RefundApprovalCodeIssue(RefundApprovalCodeIssueStatus.Issued, issued.CodeId, issued.Code, issued.ExpiresAtUtc);
    }

    private async Task<(RefundApprovalCodeIssueStatus Status, Entities.User? Issuer)> ResolveIssuerAsync(Guid tenantId, Guid issuerUserId, CancellationToken ct)
    {
        var issuer = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == issuerUserId, ct);
        if (issuer is null || !RefundApprovalCodeService.IsAuthorizedIssuer(issuer, tenantId))
            return (RefundApprovalCodeIssueStatus.IssuerNotAuthorized, null);

        var mode = await _db.Tenants.AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => t.RefundApprovalMode)
            .FirstOrDefaultAsync(ct);
        return mode == RefundApprovalMode.ReceptionWithApprovalCode
            ? (RefundApprovalCodeIssueStatus.Issued, issuer)
            : (RefundApprovalCodeIssueStatus.NotEnabled, null);
    }

    public async Task<RefundApprovalCodeUse> UseAsync(Guid tenantId, RefundApprovalTarget target, string? submittedCode, Guid actorUserId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(submittedCode))
            return new RefundApprovalCodeUse(RefundApprovalCodeCheck.Missing, null);

        // A disconnect must not leave a failed attempt unrecorded or a used code without its audit row.
        await using var tx = await _db.Database.BeginTransactionAsync(CancellationToken.None);
        var use = await _codes.UseInTransactionAsync(tenantId, target, submittedCode, actorUserId, CancellationToken.None);
        await tx.CommitAsync(CancellationToken.None);
        _db.ChangeTracker.Clear();
        return use;
    }

    public Task RestoreAsync(Guid codeId, Guid actorUserId, CancellationToken ct = default)
        => _codes.RestoreAsync(codeId, actorUserId, CancellationToken.None);
}
