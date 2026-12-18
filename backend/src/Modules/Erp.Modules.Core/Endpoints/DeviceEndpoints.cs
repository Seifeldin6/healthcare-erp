using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.Sessions;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Idempotency;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Legal;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Endpoints;

// Registered devices of a tenant. The TenantAdmin registers a device to one of the tenant's branches and receives its key
// once; staff who sign in with that key get the device's branch automatically. Only the key's hash is stored, and the key
// never appears in audit entries or logs.
public static class DeviceEndpoints
{
    public static IEndpointRouteBuilder MapDeviceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/tenant/devices").RequireAuthorization(Policies.TenantAdmin);

        // The responses carry a one-time secret, so they are never stored for idempotent replay.
        group.MapPost("/", RegisterDevice)
            .WithoutIdempotency()
            .RequireLegalAcceptance()
            .WithName("RegisterDevice")
            .WithSummary("Registers a device to a branch of the caller's tenant and returns its key once; only the key's hash is stored. kind Workstation (default) is used for staff sign-in; kind QueueDisplay reads only the branch's queue display feed (header X-Display-Key). Audited.")
            .WithErrorCodes("BRANCH_NOT_FOUND")
            .Produces<DeviceKeyResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapGet("/", ListDevices)
            .WithName("ListDevices")
            .WithSummary("The tenant's devices, newest first; filter by branchId, status and kind.")
            .Produces<PagedResult<DeviceResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        group.MapPatch("/{deviceId:guid}", UpdateDevice)
            .RequireLegalAcceptance()
            .WithName("UpdateDevice")
            .WithSummary("Renames a device or moves it to another branch of the tenant; audited. A revoked device cannot be changed.")
            .WithErrorCodes("DEVICE_NOT_FOUND", "BRANCH_NOT_FOUND", "DEVICE_REVOKED")
            .Produces<DeviceResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{deviceId:guid}/rotate-key", RotateKey)
            .WithoutIdempotency()
            .RequireLegalAcceptance()
            .WithName("RotateDeviceKey")
            .WithSummary("Issues a new key for the device and returns it once; the old key stops working at once. Audited.")
            .WithErrorCodes("DEVICE_NOT_FOUND", "DEVICE_REVOKED")
            .Produces<DeviceKeyResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{deviceId:guid}/revoke", RevokeDevice)
            .RequireLegalAcceptance()
            .WithName("RevokeDevice")
            .WithSummary("Revokes a device and ends its open sessions at once (refresh tokens revoked, hub connections closed); audited.")
            .WithErrorCodes("DEVICE_NOT_FOUND", "DEVICE_REVOKED")
            .Produces<DeviceResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> RegisterDevice(
        RegisterDeviceRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        BranchSessionService sessions,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (TenantOrForbidden(currentUser, httpContext) is not { } tenantId)
            return ForbiddenNoTenant(httpContext);

        var branch = await sessions.ActiveBranchAsync(request.BranchId, tenantId, ct);
        if (branch is null)
            return BranchNotFound(httpContext);

        var (device, rawKey) = RegisteredDevice.Register(tenantId, branch.Id, request.Name, currentUser.UserId!.Value, request.Kind ?? DeviceKind.Workstation);
        db.RegisteredDevices.Add(device);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId, tenantId, ModuleNames.Core, nameof(RegisteredDevice), device.Id.ToString(),
            AuditActionType.RegisterDevice, null, JsonSerializer.Serialize(new { device.Name, device.BranchId, device.KeyPrefix, Kind = device.Kind.ToString() })));
        await db.SaveChangesAsync(ct);

        return Results.Created($"/api/tenant/devices/{device.Id}", new DeviceKeyResponse(ToResponse(device, branch.Name), rawKey));
    }

    private static async Task<IResult> ListDevices(
        [AsParameters] OptionalPaging pagedRequest,
        Guid? branchId,
        DeviceStatus? status,
        DeviceKind? kind,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IBranchDirectory branches,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (TenantOrForbidden(currentUser, httpContext) is not { } tenantId)
            return ForbiddenNoTenant(httpContext);

        var query = db.RegisteredDevices.AsNoTracking().Where(d => d.TenantId == tenantId);
        if (branchId.HasValue)
            query = query.Where(d => d.BranchId == branchId.Value);
        if (status.HasValue)
            query = query.Where(d => d.Status == status.Value);
        if (kind.HasValue)
            query = query.Where(d => d.Kind == kind.Value);

        var page = await query
            .OrderByDescending(d => d.CreatedAt)
            .ThenBy(d => d.Id)
            .Select(d => new DeviceResponse(d.Id, d.Name, d.BranchId, null, d.KeyPrefix, d.Status.ToString(), d.RegisteredByUserId, d.CreatedAt, d.LastSeenAtUtc, d.RevokedAtUtc, d.RevokeReason, d.Kind.ToString()))
            .ToPagedResultAsync(pagedRequest, ct);

        var names = (await branches.ListBranchesAsync(tenantId, ct)).ToDictionary(b => b.Id, b => b.Name);
        return Results.Ok(PagedResult<DeviceResponse>.Create(
            page.Items.Select(d => d with { BranchName = names.GetValueOrDefault(d.BranchId) }).ToList(),
            page.TotalCount,
            page.PageNumber,
            page.PageSize));
    }

    private static async Task<IResult> UpdateDevice(
        Guid deviceId,
        UpdateDeviceRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        BranchSessionService sessions,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (TenantOrForbidden(currentUser, httpContext) is not { } tenantId)
            return ForbiddenNoTenant(httpContext);

        var device = await db.RegisteredDevices.FirstOrDefaultAsync(d => d.Id == deviceId && d.TenantId == tenantId, ct);
        if (device is null)
            return DeviceNotFound(httpContext);

        var oldJson = JsonSerializer.Serialize(new { device.Name, device.BranchId });
        var moved = false;
        if (request.BranchId.HasValue && request.BranchId.Value != device.BranchId)
        {
            if (await sessions.ActiveBranchAsync(request.BranchId.Value, tenantId, ct) is null)
                return BranchNotFound(httpContext);

            device.MoveTo(request.BranchId.Value);
            moved = true;
        }

        var renamed = !string.IsNullOrWhiteSpace(request.Name) && request.Name.Trim() != device.Name;
        if (renamed)
            device.Rename(request.Name!);

        if (moved || renamed)
        {
            db.AuditLogs.Add(AuditLog.Create(
                currentUser.UserId, tenantId, ModuleNames.Core, nameof(RegisteredDevice), device.Id.ToString(),
                moved ? AuditActionType.MoveDevice : AuditActionType.RenameDevice, oldJson, JsonSerializer.Serialize(new { device.Name, device.BranchId })));
            await db.SaveChangesAsync(ct);
        }

        return Results.Ok(ToResponse(device, await sessions.BranchNameAsync(device.BranchId, ct)));
    }

    private static async Task<IResult> RotateKey(
        Guid deviceId,
        ICurrentUserService currentUser,
        CoreDbContext db,
        BranchSessionService sessions,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (TenantOrForbidden(currentUser, httpContext) is not { } tenantId)
            return ForbiddenNoTenant(httpContext);

        var device = await db.RegisteredDevices.FirstOrDefaultAsync(d => d.Id == deviceId && d.TenantId == tenantId, ct);
        if (device is null)
            return DeviceNotFound(httpContext);

        var oldPrefix = device.KeyPrefix;
        var rawKey = device.RotateKey();
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId, tenantId, ModuleNames.Core, nameof(RegisteredDevice), device.Id.ToString(),
            AuditActionType.RotateDeviceKey, JsonSerializer.Serialize(new { KeyPrefix = oldPrefix }), JsonSerializer.Serialize(new { device.KeyPrefix })));
        await db.SaveChangesAsync(ct);

        return Results.Ok(new DeviceKeyResponse(ToResponse(device, await sessions.BranchNameAsync(device.BranchId, ct)), rawKey));
    }

    private static async Task<IResult> RevokeDevice(
        Guid deviceId,
        RevokeDeviceRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        BranchSessionService sessions,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (TenantOrForbidden(currentUser, httpContext) is not { } tenantId)
            return ForbiddenNoTenant(httpContext);

        var device = await db.RegisteredDevices.FirstOrDefaultAsync(d => d.Id == deviceId && d.TenantId == tenantId, ct);
        if (device is null)
            return DeviceNotFound(httpContext);

        device.Revoke(currentUser.UserId!.Value, request.Reason);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId, tenantId, ModuleNames.Core, nameof(RegisteredDevice), device.Id.ToString(),
            AuditActionType.RevokeDevice, JsonSerializer.Serialize(new { Status = nameof(DeviceStatus.Active) }), JsonSerializer.Serialize(new { Status = nameof(DeviceStatus.Revoked) }), request.Reason));
        await db.SaveChangesAsync(ct);

        // The revocation applies at once: the device's sessions end, their refresh tokens are revoked, and open hub
        // connections close.
        await sessions.EndForDeviceAsync(device.Id, SessionEndReason.DeviceRevoked, revokeTokens: true, ct);
        return Results.Ok(ToResponse(device, await sessions.BranchNameAsync(device.BranchId, ct)));
    }

    private static DeviceResponse ToResponse(RegisteredDevice d, string? branchName)
        => new(d.Id, d.Name, d.BranchId, branchName, d.KeyPrefix, d.Status.ToString(), d.RegisteredByUserId, d.CreatedAt, d.LastSeenAtUtc, d.RevokedAtUtc, d.RevokeReason, d.Kind.ToString());

    private static Guid? TenantOrForbidden(ICurrentUserService currentUser, HttpContext httpContext)
        => currentUser.TenantId is { } tenantId && tenantId != Guid.Empty && currentUser.UserId.HasValue ? tenantId : null;

    private static IResult ForbiddenNoTenant(HttpContext httpContext)
        => Results.Json(ErrorResponse.Forbidden("Tenant context is missing for this account.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

    private static IResult DeviceNotFound(HttpContext httpContext)
        => Results.NotFound(ErrorResponse.NotFound("The device could not be found.", code: "DEVICE_NOT_FOUND", traceId: httpContext.TraceIdentifier));

    private static IResult BranchNotFound(HttpContext httpContext)
        => Results.NotFound(ErrorResponse.NotFound("The branch could not be found.", code: "BRANCH_NOT_FOUND", traceId: httpContext.TraceIdentifier));

    // Kind defaults to Workstation; a QueueDisplay key only reads the waiting-room feed of its branch.
    public sealed record RegisterDeviceRequest(string Name, Guid BranchId, DeviceKind? Kind = null);

    public sealed record UpdateDeviceRequest(string? Name = null, Guid? BranchId = null);

    public sealed record RevokeDeviceRequest(string Reason);

    public sealed record DeviceResponse(
        Guid Id,
        string Name,
        Guid BranchId,
        string? BranchName,
        string KeyPrefix,
        string Status,
        Guid RegisteredByUserId,
        DateTimeOffset RegisteredAtUtc,
        DateTimeOffset? LastSeenAtUtc,
        DateTimeOffset? RevokedAtUtc,
        string? RevokeReason,
        string Kind = nameof(DeviceKind.Workstation));

    // DeviceKey is shown once, here; it cannot be read again.
    public sealed record DeviceKeyResponse(DeviceResponse Device, string DeviceKey);
}
