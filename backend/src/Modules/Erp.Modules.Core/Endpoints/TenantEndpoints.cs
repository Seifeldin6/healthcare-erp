using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Endpoints;

public static class TenantEndpoints
{
    public static IEndpointRouteBuilder MapTenantEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/tenant/staff")
            .RequireAuthorization("TenantAdmin");

        group.MapPost("/", CreateStaff)
            .WithName("TenantCreateStaff")
            .Produces<TenantStaffResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/", GetStaff)
            .WithName("TenantGetStaff")
            .Produces<PagedResult<TenantStaffResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        group.MapPatch("/{userId:guid}/status", UpdateStaffStatus)
            .WithName("TenantUpdateStaffStatus")
            .Produces<TenantStaffResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> CreateStaff(
        CreateTenantStaffRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IPasswordHasher passwordHasher,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.TenantId.HasValue || currentUser.TenantId.Value == Guid.Empty)
            return Results.Json(ErrorResponse.Forbidden("Tenant context is missing for this account.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        if (request.Role is not (UserRole.Doctor or UserRole.Reception or UserRole.Nurse))
            return Results.Json(ErrorResponse.Forbidden("Tenant admins can only provision Doctor, Reception, or Nurse accounts.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        if (string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.PhoneNumber) ||
            string.IsNullOrWhiteSpace(request.Password) ||
            string.IsNullOrWhiteSpace(request.FullName))
        {
            return Results.BadRequest(ErrorResponse.BadRequest(
                "Email, phone number, password, and full name are required.",
                code: "VALIDATION_ERROR",
                traceId: httpContext.TraceIdentifier));
        }

        var email = request.Email.Trim();
        var phone = request.PhoneNumber.Trim();

        if (await db.Users.AsNoTracking().AnyAsync(u => u.Email == email, ct))
            return Results.Conflict(ErrorResponse.Conflict("This email address is already registered.", code: "EMAIL_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));

        if (await db.Users.AsNoTracking().AnyAsync(u => u.PhoneNumber == phone, ct))
            return Results.Conflict(ErrorResponse.Conflict("This phone number is already registered.", code: "PHONE_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));

        var tenantId = currentUser.TenantId.Value;
        var user = User.Create(
            tenantId,
            email,
            phone,
            passwordHasher.Hash(request.Password),
            request.FullName.Trim(),
            request.Role);

        db.Users.Add(user);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            tenantId,
            "Core",
            "User",
            user.Id.ToString(),
            AuditActionType.CreateUser,
            null,
            JsonSerializer.Serialize(new { user.Email, Role = user.Role.ToString(), user.TenantId }),
            request.Reason));

        await db.SaveChangesAsync(ct);

        return Results.Created($"/api/tenant/staff/{user.Id}", MapStaff(user));
    }

    private static async Task<IResult> GetStaff(
        [AsParameters] PagedRequest pagedRequest,
        UserRole? role,
        bool? isActive,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.TenantId.HasValue || currentUser.TenantId.Value == Guid.Empty)
            return Results.Json(ErrorResponse.Forbidden("Tenant context is missing for this account.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        var tenantId = currentUser.TenantId.Value;

        var query = db.Users
            .AsNoTracking()
            .Where(u => !u.IsDeleted &&
                        u.TenantId == tenantId &&
                        (u.Role == UserRole.Doctor || u.Role == UserRole.Reception || u.Role == UserRole.Nurse));

        if (role.HasValue)
            query = query.Where(u => u.Role == role.Value);

        if (isActive.HasValue)
            query = query.Where(u => u.IsActive == isActive.Value);

        var result = await query
            .OrderByDescending(u => u.CreatedAtUtc)
            .Select(u => new TenantStaffResponse(
                u.Id,
                u.TenantId,
                u.Email,
                u.PhoneNumber,
                u.FullName,
                u.Role.ToString(),
                u.IsActive,
                u.CreatedAtUtc))
            .ToPagedResultAsync(pagedRequest, ct);

        return Results.Ok(result);
    }

    private static async Task<IResult> UpdateStaffStatus(
        Guid userId,
        UpdateTenantStaffStatusRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (!currentUser.TenantId.HasValue || currentUser.TenantId.Value == Guid.Empty)
            return Results.Json(ErrorResponse.Forbidden("Tenant context is missing for this account.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId && !u.IsDeleted, ct);
        if (user is null)
            return Results.NotFound(ErrorResponse.NotFound("Staff user could not be found.", code: "USER_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        // Strict tenant isolation and role guard against cross-tenant or privileged account tampering.
        if (user.TenantId != currentUser.TenantId.Value ||
            user.Role is not (UserRole.Doctor or UserRole.Reception or UserRole.Nurse))
        {
            return Results.Json(ErrorResponse.Forbidden("You do not have permission to modify this user.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);
        }

        var oldJson = JsonSerializer.Serialize(new { user.IsActive });
        user.SetActive(request.IsActive);

        if (!request.IsActive)
        {
            var activeTokens = await db.RefreshTokens
                .Where(rt => rt.UserId == user.Id && rt.RevokedAtUtc == null)
                .ToListAsync(ct);

            foreach (var token in activeTokens)
                token.Revoke();
        }

        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            currentUser.TenantId.Value,
            "Core",
            "User",
            user.Id.ToString(),
            AuditActionType.UpdateUserStatus,
            oldJson,
            JsonSerializer.Serialize(new { user.IsActive }),
            request.Reason));

        await db.SaveChangesAsync(ct);

        return Results.Ok(MapStaff(user));
    }

    private static TenantStaffResponse MapStaff(User u) => new(
        u.Id,
        u.TenantId,
        u.Email,
        u.PhoneNumber,
        u.FullName,
        u.Role.ToString(),
        u.IsActive,
        u.CreatedAtUtc);

    public sealed record CreateTenantStaffRequest(
        string Email,
        string PhoneNumber,
        string Password,
        string FullName,
        UserRole Role,
        string? Reason = null);

    public sealed record UpdateTenantStaffStatusRequest(
        bool IsActive,
        string? Reason = null);

    public sealed record TenantStaffResponse(
        Guid Id,
        Guid? TenantId,
        string Email,
        string PhoneNumber,
        string FullName,
        string Role,
        bool IsActive,
        DateTime CreatedAtUtc);
}
