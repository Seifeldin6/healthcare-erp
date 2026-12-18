using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Services;

public sealed class UserProvisioningService : IUserProvisioningService
{
    private readonly CoreDbContext _db;
    private readonly IPasswordHasher _passwordHasher;

    public UserProvisioningService(CoreDbContext db, IPasswordHasher passwordHasher)
    {
        _db = db;
        _passwordHasher = passwordHasher;
    }

    public async Task<ProvisionUserResult> ProvisionUserAsync(ProvisionUserRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.PhoneNumber) ||
            string.IsNullOrWhiteSpace(request.Password) ||
            string.IsNullOrWhiteSpace(request.FullName))
        {
            return new ProvisionUserResult(false, null, ProvisionUserFailure.InvalidRequest, "VALIDATION_ERROR", "Email, phone number, password, and full name are required.");
        }

        if (!Enum.TryParse<UserRole>(request.Role, true, out var role))
            return new ProvisionUserResult(false, null, ProvisionUserFailure.InvalidRequest, "VALIDATION_ERROR", "Invalid user role.");

        var email = request.Email.Trim();
        var phone = request.PhoneNumber.Trim();

        if (request.TenantId.HasValue)
        {
            var tenantExists = await _db.Tenants
                .AsNoTracking()
                .AnyAsync(t => t.Id == request.TenantId.Value && !t.IsDeleted, ct);

            if (!tenantExists)
                return new ProvisionUserResult(false, null, ProvisionUserFailure.TenantNotFound, "TENANT_NOT_FOUND", "The specified tenant could not be found.");
        }

        if (await _db.Users.AsNoTracking().AnyAsync(u => u.NormalizedEmail == User.NormalizeEmail(email), ct))
            return new ProvisionUserResult(false, null, ProvisionUserFailure.EmailAlreadyExists, "EMAIL_ALREADY_EXISTS", "This email address is already registered.");

        if (await _db.Users.AsNoTracking().AnyAsync(u => u.PhoneNumber == phone, ct))
            return new ProvisionUserResult(false, null, ProvisionUserFailure.PhoneAlreadyExists, "PHONE_ALREADY_EXISTS", "This phone number is already registered.");

        var passwordHash = _passwordHasher.Hash(request.Password);
        var user = User.Create(request.TenantId, email, phone, passwordHash, request.FullName.Trim(), role);

        _db.Users.Add(user);

        // The consultant's first commission rate is written and audited with the account itself.
        if (request.ConsultantCommissionPercent is { } percent)
        {
            var now = DateTimeOffset.UtcNow;
            var reason = string.IsNullOrWhiteSpace(request.Reason) ? "Initial commission rate" : request.Reason.Trim();
            var rate = ConsultantCommissionRate.Create(user.Id, percent, now, request.SetByUserId, reason, now);
            _db.ConsultantCommissionRates.Add(rate);
            _db.AuditLogs.Add(AuditLog.Create(
                request.SetByUserId,
                request.TenantId,
                ModuleNames.Core,
                nameof(ConsultantCommissionRate),
                rate.Id.ToString(),
                AuditActionType.ChangeCommissionRate,
                null,
                JsonSerializer.Serialize(new { ConsultantUserId = user.Id, rate.Percent, rate.EffectiveFromUtc }),
                reason));
        }

        await _db.SaveChangesAsync(ct);

        return new ProvisionUserResult(true, user.Id, ProvisionUserFailure.None, null, null);
    }

    public async Task CompensateDeleteUserAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return;

        _db.Users.Remove(user);
        await _db.SaveChangesAsync(ct);
    }
}
