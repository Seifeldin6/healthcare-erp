using System.Security.Cryptography;
using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Services;

public sealed record IssuedApprovalCode(Guid CodeId, string Code, DateTimeOffset ExpiresAtUtc);

public sealed class RefundApprovalCodeService
{
    private readonly CoreDbContext _db;
    private readonly IPasswordHasher _hasher;

    public RefundApprovalCodeService(CoreDbContext db, IPasswordHasher hasher)
    {
        _db = db;
        _hasher = hasher;
    }

    // TenantAdmin always qualifies; any other staff member needs the per-user grant and must still be active in the same tenant.
    public static bool IsAuthorizedIssuer(User user, Guid tenantId)
        => user.IsActive &&
           !user.IsDeleted &&
           user.TenantId == tenantId &&
           (user.Role == UserRole.TenantAdmin ||
            (user.CanIssueRefundApprovalCodes && user.Role is UserRole.Doctor or UserRole.Nurse));

    public async Task<IssuedApprovalCode> IssueAsync(Guid tenantId, RefundApprovalTarget target, User issuer, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;

        // Only one live code per target: issuing a new one revokes the previous ones, in the transaction that stores the
        // new code and its audit row.
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        await _db.RefundApprovalCodes
            .Where(c => c.TargetType == target.Type && c.TargetId == target.Id && c.UsedAtUtc == null && c.RevokedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(c => c.RevokedAtUtc, now)
                .SetProperty(c => c.UpdatedAt, now), ct);

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var entity = RefundApprovalCode.Create(tenantId, target.Type, target.Id, target.Amount, _hasher.Hash(code), issuer.Id, now);
        _db.RefundApprovalCodes.Add(entity);
        _db.AuditLogs.Add(AuditLog.Create(
            issuer.Id,
            tenantId,
            ModuleNames.Core,
            nameof(RefundApprovalCode),
            entity.Id.ToString(),
            AuditActionType.IssueRefundApprovalCode,
            null,
            JsonSerializer.Serialize(new { TargetType = target.Type, TargetId = target.Id, target.Amount, IssuedByRole = issuer.Role.ToString(), entity.ExpiresAtUtc })));
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new IssuedApprovalCode(entity.Id, code, entity.ExpiresAtUtc);
    }

    // Writes in the caller's open transaction: the caller commits it when the code is refused (so failed attempts, the
    // lockout counter and their audit rows persist), and commits or rolls it back together with its own refund claim when
    // the code is accepted, so a claim that fails leaves the code unused.
    public async Task<RefundApprovalCodeUse> UseInTransactionAsync(
        Guid tenantId,
        RefundApprovalTarget target,
        string? submittedCode,
        Guid actorUserId,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(submittedCode))
            return new RefundApprovalCodeUse(RefundApprovalCodeCheck.Missing, null);

        var now = DateTimeOffset.UtcNow;
        var code = await _db.RefundApprovalCodes
            .AsNoTracking()
            .Where(c => c.TargetType == target.Type &&
                        c.TargetId == target.Id &&
                        c.TenantId == tenantId &&
                        c.UsedAtUtc == null &&
                        c.RevokedAtUtc == null &&
                        !c.IsDeleted)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (code is null)
            return await FailAsync(target, tenantId, actorUserId, null, "NoActiveCode", RefundApprovalCodeCheck.Invalid, ct);

        if (code.ExpiresAtUtc <= now)
            return await FailAsync(target, tenantId, actorUserId, code, "Expired", RefundApprovalCodeCheck.Invalid, ct);

        if (code.FailedAttempts >= RefundApprovalCode.MaxFailedAttempts)
            return await FailAsync(target, tenantId, actorUserId, code, "AttemptLimitReached", RefundApprovalCodeCheck.Locked, ct);

        // A deposit refund code approves one exact amount.
        if (code.Amount is { } approvedAmount && approvedAmount != target.Amount)
            return await FailAsync(target, tenantId, actorUserId, code, "AmountMismatch", RefundApprovalCodeCheck.Invalid, ct);

        var issuer = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == code.IssuedByUserId, ct);
        if (issuer is null || !IsAuthorizedIssuer(issuer, tenantId))
        {
            await _db.RefundApprovalCodes
                .Where(c => c.Id == code.Id && c.RevokedAtUtc == null)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(c => c.RevokedAtUtc, now)
                    .SetProperty(c => c.UpdatedAt, now), ct);
            return await FailAsync(target, tenantId, actorUserId, code, "IssuerNotAuthorized", RefundApprovalCodeCheck.Invalid, ct);
        }

        // Every verification first reserves one attempt atomically, so parallel guesses can never verify more than
        // MaxFailedAttempts times; a correct code gives its reserved attempt back when it is used. The reservation locks
        // the code row until the caller's transaction ends.
        var reserved = await _db.RefundApprovalCodes
            .Where(c => c.Id == code.Id && c.FailedAttempts < RefundApprovalCode.MaxFailedAttempts)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(c => c.FailedAttempts, c => c.FailedAttempts + 1)
                .SetProperty(c => c.UpdatedAt, now), ct);
        if (reserved == 0)
            return await FailAsync(target, tenantId, actorUserId, code, "AttemptLimitReached", RefundApprovalCodeCheck.Locked, ct);

        if (!_hasher.Verify(submittedCode.Trim(), code.CodeHash))
            return await FailAsync(target, tenantId, actorUserId, code, "WrongCode", RefundApprovalCodeCheck.Invalid, ct);

        // Conditional claim: two concurrent requests with the same code cannot both use it.
        var claimed = await _db.RefundApprovalCodes
            .Where(c => c.Id == code.Id &&
                        c.UsedAtUtc == null &&
                        c.RevokedAtUtc == null &&
                        c.ExpiresAtUtc > now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(c => c.UsedAtUtc, now)
                .SetProperty(c => c.UsedByUserId, actorUserId)
                .SetProperty(c => c.FailedAttempts, c => c.FailedAttempts - 1)
                .SetProperty(c => c.UpdatedAt, now), ct);

        if (claimed == 0)
            return await FailAsync(target, tenantId, actorUserId, code, "AlreadyUsed", RefundApprovalCodeCheck.Invalid, ct);

        _db.AuditLogs.Add(AuditLog.Create(
            actorUserId,
            tenantId,
            ModuleNames.Core,
            nameof(RefundApprovalCode),
            code.Id.ToString(),
            AuditActionType.UseRefundApprovalCode,
            null,
            JsonSerializer.Serialize(new { TargetType = target.Type, TargetId = target.Id, target.Amount, code.IssuedByUserId, UsedAtUtc = now })));
        await _db.SaveChangesAsync(ct);

        return new RefundApprovalCodeUse(RefundApprovalCodeCheck.Accepted, code.Id);
    }

    // Gives a used code back after the refund it approved could not be committed; the code keeps its original expiry.
    public async Task RestoreAsync(Guid codeId, Guid actorUserId, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var code = await _db.RefundApprovalCodes.AsNoTracking()
            .Where(c => c.Id == codeId)
            .Select(c => new { c.TenantId, c.TargetType, c.TargetId })
            .FirstOrDefaultAsync(ct);
        if (code is null)
            return;

        // The restore and its audit row commit together.
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        var restored = await _db.RefundApprovalCodes
            .Where(c => c.Id == codeId && c.UsedAtUtc != null && c.RevokedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(c => c.UsedAtUtc, (DateTimeOffset?)null)
                .SetProperty(c => c.UsedByUserId, (Guid?)null)
                .SetProperty(c => c.UpdatedAt, now), ct);
        if (restored == 0)
            return;

        _db.AuditLogs.Add(AuditLog.Create(
            actorUserId,
            code.TenantId,
            ModuleNames.Core,
            nameof(RefundApprovalCode),
            codeId.ToString(),
            AuditActionType.RestoreRefundApprovalCode,
            null,
            JsonSerializer.Serialize(new { code.TargetType, code.TargetId, RestoredAtUtc = now }),
            "The refund approved with this code was not recorded."));
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    // The submitted value is never written to the audit trail.
    private async Task<RefundApprovalCodeUse> FailAsync(
        RefundApprovalTarget target,
        Guid tenantId,
        Guid actorUserId,
        RefundApprovalCode? code,
        string failure,
        RefundApprovalCodeCheck result,
        CancellationToken ct)
    {
        _db.AuditLogs.Add(AuditLog.Create(
            actorUserId,
            tenantId,
            ModuleNames.Core,
            nameof(RefundApprovalCode),
            code?.Id.ToString() ?? target.Id.ToString(),
            AuditActionType.FailedRefundApprovalCode,
            null,
            JsonSerializer.Serialize(new
            {
                TargetType = target.Type,
                TargetId = target.Id,
                Failure = failure,
                FailedAttempts = code is null ? (int?)null : code.FailedAttempts + (failure == "WrongCode" ? 1 : 0)
            })));
        await _db.SaveChangesAsync(ct);
        return new RefundApprovalCodeUse(result, null);
    }
}
