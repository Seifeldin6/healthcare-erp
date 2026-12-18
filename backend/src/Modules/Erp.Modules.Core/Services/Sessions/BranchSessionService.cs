using System.Linq.Expressions;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Observability;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Services.Sessions;

public sealed class SessionOptions
{
    public const string SectionName = "Sessions";

    // A session whose last request is older than this ends with the reason Expired.
    public int IdleEndMinutes { get; set; } = 720;
    public int SweepIntervalMinutes { get; set; } = 10;
    public bool BackgroundEnabled { get; set; } = true;
}

public sealed record SignInBranch(Guid? BranchId, string? BranchName, Guid? DeviceId, BranchSource Source, bool SelectionRequired);

// Starts, ends and describes sign-in sessions. Ending is always an atomic conditional update, so two requests that end the
// same session (logout and remote sign-out, for example) never both claim it.
public sealed class BranchSessionService
{
    private readonly CoreDbContext _db;
    private readonly SessionValidator _validator;
    private readonly IBranchDirectory _branches;

    public BranchSessionService(CoreDbContext db, SessionValidator validator, IBranchDirectory branches)
    {
        _db = db;
        _validator = validator;
        _branches = branches;
    }

    // Branch staff work in the tenant's branches: every tenant role except patients, consultants and the platform owner.
    public static bool IsTenantStaff(User user)
        => user.TenantId.HasValue && user.Role is UserRole.TenantAdmin or UserRole.Reception or UserRole.Doctor or UserRole.Nurse;

    public BranchSession Start(User user, Guid refreshTokenFamilyId, SignInBranch branch)
    {
        var session = BranchSession.Start(user.Id, user.TenantId, refreshTokenFamilyId, branch.BranchId, branch.DeviceId, branch.Source, DateTimeOffset.UtcNow);
        _db.BranchSessions.Add(session);
        return session;
    }

    // Decides the branch of a new sign-in: a registered device wins over any branch sent with it; an unregistered device
    // names a branch of the user's tenant; with neither, the sign-in still works and the client must select a branch.
    public async Task<(SignInBranch? Branch, IResult? Error)> ResolveAsync(User user, string? deviceKey, Guid? branchId, string traceId, CancellationToken ct)
    {
        var staff = IsTenantStaff(user);

        if (!string.IsNullOrWhiteSpace(deviceKey))
        {
            var hash = RegisteredDevice.HashKey(deviceKey.Trim());
            var device = await _db.RegisteredDevices.FirstOrDefaultAsync(d => d.DeviceKeyHash == hash, ct);
            if (device is null)
                return (null, Error(StatusCodes.Status401Unauthorized, "The device key is not valid.", "DEVICE_KEY_INVALID", traceId));
            if (device.Status == DeviceStatus.Revoked)
                return (null, Error(StatusCodes.Status403Forbidden, "This device was revoked by the administrator.", "DEVICE_REVOKED", traceId));
            if (!staff || device.TenantId != user.TenantId)
                return (null, Error(StatusCodes.Status403Forbidden, "This device is not registered for your organization.", "DEVICE_TENANT_MISMATCH", traceId));
            if (device.Kind != DeviceKind.Workstation)
                return (null, Error(StatusCodes.Status403Forbidden, "This device is a queue display; nobody signs in with its key.", "DEVICE_NOT_FOR_SIGN_IN", traceId));

            var deviceBranch = await ActiveBranchAsync(device.BranchId, device.TenantId, ct);
            if (deviceBranch is null)
                return (null, Error(StatusCodes.Status404NotFound, "The branch of this device is no longer available.", "BRANCH_NOT_FOUND", traceId));

            return (new SignInBranch(deviceBranch.Id, deviceBranch.Name, device.Id, BranchSource.RegisteredDevice, false), null);
        }

        if (!staff)
            return (new SignInBranch(null, null, null, BranchSource.None, false), null);

        if (branchId.HasValue)
        {
            var selected = await ActiveBranchAsync(branchId.Value, user.TenantId!.Value, ct);
            if (selected is null)
                return (null, Error(StatusCodes.Status404NotFound, "The branch could not be found.", "BRANCH_NOT_FOUND", traceId));

            return (new SignInBranch(selected.Id, selected.Name, null, BranchSource.UserSelected, false), null);
        }

        return (new SignInBranch(null, null, null, BranchSource.None, await HasActiveBranchAsync(user.TenantId!.Value, ct)), null);
    }

    // An active branch of the given tenant, or null when it does not exist, belongs to another tenant, or is inactive.
    public async Task<BranchInfo?> ActiveBranchAsync(Guid branchId, Guid tenantId, CancellationToken ct)
    {
        var branch = await _branches.GetBranchAsync(branchId, ct);
        return branch is { IsActive: true } && branch.TenantId == tenantId ? branch : null;
    }

    public async Task<bool> HasActiveBranchAsync(Guid tenantId, CancellationToken ct)
        => (await _branches.ListBranchesAsync(tenantId, ct)).Any(b => b.IsActive);

    public async Task<string?> BranchNameAsync(Guid? branchId, CancellationToken ct)
        => branchId.HasValue ? (await _branches.GetBranchAsync(branchId.Value, ct))?.Name : null;

    public Task InvalidateAsync(Guid sessionId, CancellationToken ct) => _validator.InvalidateSessionAsync(sessionId, ct);

    public Task<int> EndForUserAsync(Guid userId, SessionEndReason reason, bool revokeTokens, CancellationToken ct)
        => EndWhereAsync(s => s.UserId == userId, reason, revokeTokens, ct);

    public Task<int> EndForDeviceAsync(Guid deviceId, SessionEndReason reason, bool revokeTokens, CancellationToken ct)
        => EndWhereAsync(s => s.DeviceId == deviceId, reason, revokeTokens, ct);

    public Task<int> EndForFamilyAsync(Guid familyId, SessionEndReason reason, CancellationToken ct)
        => EndWhereAsync(s => s.RefreshTokenFamilyId == familyId, reason, revokeTokens: false, ct);

    public Task<int> EndAsync(Guid sessionId, SessionEndReason reason, bool revokeTokens, CancellationToken ct)
        => EndWhereAsync(s => s.Id == sessionId, reason, revokeTokens, ct);

    // For a caller that ends the session inside its own transaction: the session cache and hub revalidation read
    // committed data on another connection, so the caller calls InvalidateAsync only after its commit.
    public Task<int> EndWithoutInvalidationAsync(Guid sessionId, SessionEndReason reason, bool revokeTokens, CancellationToken ct)
        => EndWhereAsync(s => s.Id == sessionId, reason, revokeTokens, ct, invalidate: false);

    private async Task<int> EndWhereAsync(Expression<Func<BranchSession, bool>> filter, SessionEndReason reason, bool revokeTokens, CancellationToken ct, bool invalidate = true)
    {
        var open = await _db.BranchSessions.AsNoTracking()
            .Where(filter)
            .Where(s => s.SignedOutAtUtc == null)
            .Select(s => new { s.Id, s.RefreshTokenFamilyId })
            .ToListAsync(ct);
        if (open.Count == 0)
            return 0;

        var now = DateTimeOffset.UtcNow;
        var ids = open.Select(s => s.Id).ToList();
        var ended = await _db.BranchSessions
            .Where(s => ids.Contains(s.Id) && s.SignedOutAtUtc == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(s => s.SignedOutAtUtc, now)
                .SetProperty(s => s.EndReason, reason)
                .SetProperty(s => s.UpdatedAt, now), ct);

        if (revokeTokens)
        {
            var families = open.Select(s => s.RefreshTokenFamilyId).Distinct().ToList();
            await _db.RefreshTokens
                .Where(rt => families.Contains(rt.FamilyId) && rt.RevokedAtUtc == null)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(rt => rt.RevokedAtUtc, now)
                    .SetProperty(rt => rt.UpdatedAt, now), ct);
        }

        if (invalidate)
        {
            foreach (var id in ids)
                await _validator.InvalidateSessionAsync(id, ct);
        }

        return ended;
    }

    private static IResult Error(int status, string message, string code, string traceId)
        => Results.Json(new ErrorResponse(false, status, code, message, null, traceId), statusCode: status);
}

// Ends sessions idle for Sessions:IdleEndMinutes, recording the last request time as the sign-out time. The refresh
// token stays valid, so a returning user resumes with a new session (the refresh endpoint starts it).
public sealed class BranchSessionSweeper
{
    private readonly CoreDbContext _db;
    private readonly SessionValidator _validator;
    private readonly SessionOptions _options;
    private readonly ILogger<BranchSessionSweeper> _logger;

    public BranchSessionSweeper(CoreDbContext db, SessionValidator validator, IOptions<SessionOptions> options, ILogger<BranchSessionSweeper> logger)
    {
        _db = db;
        _validator = validator;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<int> SweepAsync(DateTimeOffset utcNow, CancellationToken ct)
    {
        var cutoff = utcNow.AddMinutes(-Math.Max(1, _options.IdleEndMinutes));
        var idle = await _db.BranchSessions.AsNoTracking()
            .Where(s => s.SignedOutAtUtc == null && s.LastSeenAtUtc < cutoff)
            .Select(s => s.Id)
            .Take(1000)
            .ToListAsync(ct);
        if (idle.Count == 0)
            return 0;

        var ended = await _db.BranchSessions
            .Where(s => idle.Contains(s.Id) && s.SignedOutAtUtc == null && s.LastSeenAtUtc < cutoff)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(s => s.SignedOutAtUtc, s => s.LastSeenAtUtc)
                .SetProperty(s => s.EndReason, SessionEndReason.Expired)
                .SetProperty(s => s.UpdatedAt, utcNow), ct);

        // The sessions already ended in the database; a cache that cannot be cleared for one of them is logged and never
        // stops the others (the cached state expires on its own).
        foreach (var id in idle)
        {
            try
            {
                await _validator.InvalidateSessionAsync(id, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "The cached state of ended session {SessionId} could not be cleared.", id);
            }
        }

        return ended;
    }
}

public sealed class BranchSessionSweepService : BackgroundService
{
    private readonly IServiceProvider _services;
    private readonly SessionOptions _options;
    private readonly ILogger<BranchSessionSweepService> _logger;

    public BranchSessionSweepService(IServiceProvider services, IOptions<SessionOptions> options, ILogger<BranchSessionSweepService> logger)
    {
        _services = services;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.BackgroundEnabled)
            return;

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Clamp(_options.SweepIntervalMinutes, 1, 120)));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                var ended = await ErpTelemetry.RunJobAsync("idle-session-sweep", async ct =>
                {
                    using var scope = _services.CreateScope();
                    return await scope.ServiceProvider.GetRequiredService<BranchSessionSweeper>().SweepAsync(DateTimeOffset.UtcNow, ct);
                }, stoppingToken);
                if (ended > 0)
                    _logger.LogInformation("Ended {Count} idle sessions.", ended);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Idle session sweep failed.");
            }
        }
    }
}
