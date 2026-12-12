using System.Security.Cryptography;
using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Services;

public enum ApprovalCodeCheck
{
    Accepted,
    Missing,
    Invalid,
    Locked
}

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

    public async Task<IssuedApprovalCode> IssueAsync(Payment payment, Guid tenantId, User issuer, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;

        // Only one live code per payment: issuing a new one revokes the previous ones.
        await _db.RefundApprovalCodes
            .Where(c => c.PaymentId == payment.Id && c.UsedAtUtc == null && c.RevokedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(c => c.RevokedAtUtc, now)
                .SetProperty(c => c.UpdatedAt, now), ct);

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var entity = RefundApprovalCode.Create(tenantId, payment.Id, _hasher.Hash(code), issuer.Id, now);
        _db.RefundApprovalCodes.Add(entity);
        _db.AuditLogs.Add(AuditLog.Create(
            issuer.Id,
            tenantId,
            ModuleNames.Core,
            nameof(RefundApprovalCode),
            entity.Id.ToString(),
            AuditActionType.IssueRefundApprovalCode,
            null,
            JsonSerializer.Serialize(new { PaymentId = payment.Id, IssuedByRole = issuer.Role.ToString(), entity.ExpiresAtUtc })));
        await _db.SaveChangesAsync(ct);

        return new IssuedApprovalCode(entity.Id, code, entity.ExpiresAtUtc);
    }

    public async Task<(ApprovalCodeCheck Result, Guid? CodeId)> ConsumeAsync(
        Payment payment,
        Guid tenantId,
        string? submittedCode,
        Guid actorUserId,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(submittedCode))
            return (ApprovalCodeCheck.Missing, null);

        var now = DateTimeOffset.UtcNow;
        var code = await _db.RefundApprovalCodes
            .AsNoTracking()
            .Where(c => c.PaymentId == payment.Id &&
                        c.TenantId == tenantId &&
                        c.UsedAtUtc == null &&
                        c.RevokedAtUtc == null &&
                        !c.IsDeleted)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (code is null)
            return await FailAsync(payment, tenantId, actorUserId, null, "NoActiveCode", ApprovalCodeCheck.Invalid);

        if (code.ExpiresAtUtc <= now)
            return await FailAsync(payment, tenantId, actorUserId, code, "Expired", ApprovalCodeCheck.Invalid);

        if (code.FailedAttempts >= RefundApprovalCode.MaxFailedAttempts)
            return await FailAsync(payment, tenantId, actorUserId, code, "AttemptLimitReached", ApprovalCodeCheck.Locked);

        var issuer = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == code.IssuedByUserId, ct);
        if (issuer is null || !IsAuthorizedIssuer(issuer, tenantId))
        {
            await _db.RefundApprovalCodes
                .Where(c => c.Id == code.Id && c.RevokedAtUtc == null)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(c => c.RevokedAtUtc, now)
                    .SetProperty(c => c.UpdatedAt, now), ct);
            return await FailAsync(payment, tenantId, actorUserId, code, "IssuerNotAuthorized", ApprovalCodeCheck.Invalid);
        }

        // Every verification first reserves one attempt atomically, so parallel guesses can never verify more than
        // MaxFailedAttempts times; a correct code gives its reserved attempt back when it is consumed.
        var reserved = await _db.RefundApprovalCodes
            .Where(c => c.Id == code.Id && c.FailedAttempts < RefundApprovalCode.MaxFailedAttempts)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(c => c.FailedAttempts, c => c.FailedAttempts + 1)
                .SetProperty(c => c.UpdatedAt, now), ct);
        if (reserved == 0)
            return await FailAsync(payment, tenantId, actorUserId, code, "AttemptLimitReached", ApprovalCodeCheck.Locked);

        if (!_hasher.Verify(submittedCode.Trim(), code.CodeHash))
            return await FailAsync(payment, tenantId, actorUserId, code, "WrongCode", ApprovalCodeCheck.Invalid);

        // Conditional claim: two concurrent requests with the same code cannot both consume it.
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
            return await FailAsync(payment, tenantId, actorUserId, code, "AlreadyUsed", ApprovalCodeCheck.Invalid);

        _db.AuditLogs.Add(AuditLog.Create(
            actorUserId,
            tenantId,
            ModuleNames.Core,
            nameof(RefundApprovalCode),
            code.Id.ToString(),
            AuditActionType.UseRefundApprovalCode,
            null,
            JsonSerializer.Serialize(new { PaymentId = payment.Id, IssuedByUserId = code.IssuedByUserId, UsedAtUtc = now })));
        await _db.SaveChangesAsync(ct);

        return (ApprovalCodeCheck.Accepted, code.Id);
    }

    // The submitted value is never written to the audit trail.
    private async Task<(ApprovalCodeCheck, Guid?)> FailAsync(
        Payment payment,
        Guid tenantId,
        Guid actorUserId,
        RefundApprovalCode? code,
        string failure,
        ApprovalCodeCheck result)
    {
        _db.AuditLogs.Add(AuditLog.Create(
            actorUserId,
            tenantId,
            ModuleNames.Core,
            nameof(RefundApprovalCode),
            code?.Id.ToString() ?? payment.Id.ToString(),
            AuditActionType.FailedRefundApprovalCode,
            null,
            JsonSerializer.Serialize(new
            {
                PaymentId = payment.Id,
                Failure = failure,
                FailedAttempts = code is null ? (int?)null : code.FailedAttempts + (failure == "WrongCode" ? 1 : 0)
            })));
        await _db.SaveChangesAsync(CancellationToken.None);
        return (result, null);
    }
}
