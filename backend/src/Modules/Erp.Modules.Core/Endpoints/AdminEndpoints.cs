using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Endpoints;

public static class AdminEndpoints
{
    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin")
            .RequireAuthorization("SuperAdmin");

        group.MapPost("/superadmins", CreateSuperAdmin)
            .WithName("CreateSuperAdmin")
            .Produces<AdminUserResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/superadmins", GetSuperAdmins)
            .WithName("GetSuperAdmins")
            .Produces<PagedResult<AdminUserResponse>>(StatusCodes.Status200OK);

        group.MapPatch("/superadmins/{userId:guid}/status", UpdateSuperAdminStatus)
            .WithName("UpdateSuperAdminStatus")
            .Produces<AdminUserResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/tenants", CreateTenant)
            .WithName("CreateTenant")
            .Produces<TenantProvisionedResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/tenants", GetTenants)
            .WithName("GetTenants")
            .Produces<PagedResult<TenantResponse>>(StatusCodes.Status200OK);

        group.MapPatch("/tenants/{tenantId:guid}/subscription", UpdateTenantSubscription)
            .WithName("UpdateTenantSubscription")
            .Produces<TenantResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/users", CreateStaffUser)
            .WithName("AdminCreateUser")
            .Produces<AdminUserResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPatch("/users/{userId:guid}/status", UpdateUserStatus)
            .WithName("AdminUpdateUserStatus")
            .Produces<AdminUserResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/dashboard", GetDashboard)
            .WithName("GetAdminDashboard")
            .Produces<DashboardResponse>(StatusCodes.Status200OK);

        return app;
    }

    private static async Task<IResult> CreateSuperAdmin(
        CreateSuperAdminRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IPasswordHasher passwordHasher,
        HttpContext httpContext,
        CancellationToken ct)
    {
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

        var user = User.Create(
            null,
            email,
            phone,
            passwordHasher.Hash(request.Password),
            request.FullName.Trim(),
            UserRole.SuperAdmin);

        db.Users.Add(user);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            null,
            "Core",
            "User",
            user.Id.ToString(),
            AuditActionType.CreateSuperAdmin,
            null,
            JsonSerializer.Serialize(new { user.Email, user.FullName, Role = user.Role.ToString() }),
            request.Reason));

        await db.SaveChangesAsync(ct);

        return Results.Created($"/api/admin/superadmins/{user.Id}", MapUser(user));
    }

    private static async Task<IResult> GetSuperAdmins(
        [AsParameters] PagedRequest pagedRequest,
        CoreDbContext db,
        CancellationToken ct)
    {
        var result = await db.Users
            .AsNoTracking()
            .Where(u => !u.IsDeleted && u.Role == UserRole.SuperAdmin)
            .OrderByDescending(u => u.CreatedAtUtc)
            .Select(u => new AdminUserResponse(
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

    private static async Task<IResult> UpdateSuperAdminStatus(
        Guid userId,
        UpdateAccountStatusRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var user = await db.Users
            .FirstOrDefaultAsync(u => u.Id == userId && u.Role == UserRole.SuperAdmin && !u.IsDeleted, ct);

        if (user is null)
            return Results.NotFound(ErrorResponse.NotFound("SuperAdmin account could not be found.", code: "USER_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var guardError = await CheckSuperAdminDeactivationGuardsAsync(user, request.IsActive, currentUser, db, httpContext, ct);
        if (guardError is not null)
            return guardError;

        var oldJson = JsonSerializer.Serialize(new { user.IsActive });
        user.SetActive(request.IsActive);

        if (!request.IsActive)
            await RevokeActiveRefreshTokensAsync(db, user.Id, ct);

        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            null,
            "Core",
            "User",
            user.Id.ToString(),
            AuditActionType.UpdateSuperAdminStatus,
            oldJson,
            JsonSerializer.Serialize(new { user.IsActive }),
            request.Reason));

        await db.SaveChangesAsync(ct);

        return Results.Ok(MapUser(user));
    }

    private static async Task<IResult> CreateTenant(
        CreateTenantRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IPasswordHasher passwordHasher,
        IPublisher publisher,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name) ||
            string.IsNullOrWhiteSpace(request.AdminEmail) ||
            string.IsNullOrWhiteSpace(request.AdminPhoneNumber) ||
            string.IsNullOrWhiteSpace(request.AdminPassword) ||
            string.IsNullOrWhiteSpace(request.AdminFullName))
        {
            return Results.BadRequest(ErrorResponse.BadRequest(
                "Tenant name and initial TenantAdmin email, phone number, password, and full name are required.",
                code: "VALIDATION_ERROR",
                traceId: httpContext.TraceIdentifier));
        }

        var adminEmail = request.AdminEmail.Trim();
        var adminPhone = request.AdminPhoneNumber.Trim();

        if (await db.Users.AsNoTracking().AnyAsync(u => u.Email == adminEmail, ct))
            return Results.Conflict(ErrorResponse.Conflict("This email address is already registered.", code: "EMAIL_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));

        if (await db.Users.AsNoTracking().AnyAsync(u => u.PhoneNumber == adminPhone, ct))
            return Results.Conflict(ErrorResponse.Conflict("This phone number is already registered.", code: "PHONE_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));

        var modulesJson = string.IsNullOrWhiteSpace(request.EnabledModulesJson)
            ? "[\"Core\", \"HospitalBookings\"]"
            : request.EnabledModulesJson;

        var tenant = Tenant.Create(
            request.Name.Trim(),
            request.TenantType,
            request.SubscriptionPlan,
            modulesJson,
            request.SubscriptionExpiresAtUtc,
            request.SubscriptionStatus);

        var adminUser = User.Create(
            tenant.Id,
            adminEmail,
            adminPhone,
            passwordHasher.Hash(request.AdminPassword),
            request.AdminFullName.Trim(),
            UserRole.TenantAdmin);

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        db.Tenants.Add(tenant);
        db.Users.Add(adminUser);

        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            tenant.Id,
            "Core",
            "Tenant",
            tenant.Id.ToString(),
            AuditActionType.CreateTenant,
            null,
            JsonSerializer.Serialize(new
            {
                tenant.Name,
                TenantType = tenant.TenantType.ToString(),
                SubscriptionPlan = tenant.SubscriptionPlan.ToString(),
                SubscriptionStatus = tenant.SubscriptionStatus.ToString(),
                tenant.SubscriptionExpiresAtUtc
            }),
            request.Reason));

        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            tenant.Id,
            "Core",
            "User",
            adminUser.Id.ToString(),
            AuditActionType.CreateUser,
            null,
            JsonSerializer.Serialize(new { adminUser.Email, Role = adminUser.Role.ToString(), adminUser.TenantId }),
            request.Reason));

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        // Publish only after the tenant transaction commits so downstream handlers never observe uncommitted tenants.
        if (tenant.TenantType is TenantType.Hospital or TenantType.Clinic)
        {
            await publisher.Publish(new TenantProvisionedIntegrationEvent(
                tenant.Id,
                tenant.Name,
                tenant.TenantType.ToString(),
                DateTimeOffset.UtcNow), ct);
        }

        return Results.Created(
            $"/api/admin/tenants/{tenant.Id}",
            new TenantProvisionedResponse(MapTenant(tenant), MapUser(adminUser)));
    }

    private static async Task<IResult> GetTenants(
        [AsParameters] PagedRequest pagedRequest,
        SubscriptionStatus? subscriptionStatus,
        TenantType? tenantType,
        CoreDbContext db,
        CancellationToken ct)
    {
        var query = db.Tenants
            .AsNoTracking()
            .Where(t => !t.IsDeleted);

        if (subscriptionStatus.HasValue)
            query = query.Where(t => t.SubscriptionStatus == subscriptionStatus.Value);

        if (tenantType.HasValue)
            query = query.Where(t => t.TenantType == tenantType.Value);

        var result = await query
            .OrderByDescending(t => t.CreatedAtUtc)
            .Select(t => new TenantResponse(
                t.Id,
                t.Name,
                t.TenantType.ToString(),
                t.SubscriptionPlan.ToString(),
                t.SubscriptionStatus.ToString(),
                t.SubscriptionExpiresAtUtc,
                t.IsActive,
                t.CreatedAtUtc))
            .ToPagedResultAsync(pagedRequest, ct);

        return Results.Ok(result);
    }

    private static async Task<IResult> UpdateTenantSubscription(
        Guid tenantId,
        UpdateTenantSubscriptionRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IPublisher publisher,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
            return Results.BadRequest(ErrorResponse.BadRequest("A reason is required for subscription updates.", code: "VALIDATION_ERROR", traceId: httpContext.TraceIdentifier));

        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId && !t.IsDeleted, ct);
        if (tenant is null)
            return Results.NotFound(ErrorResponse.NotFound("Tenant could not be found.", code: "TENANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var oldJson = JsonSerializer.Serialize(new
        {
            SubscriptionPlan = tenant.SubscriptionPlan.ToString(),
            SubscriptionStatus = tenant.SubscriptionStatus.ToString(),
            tenant.SubscriptionExpiresAtUtc
        });

        tenant.UpdateSubscription(request.SubscriptionStatus, request.SubscriptionPlan, request.SubscriptionExpiresAtUtc);

        var newJson = JsonSerializer.Serialize(new
        {
            SubscriptionPlan = tenant.SubscriptionPlan.ToString(),
            SubscriptionStatus = tenant.SubscriptionStatus.ToString(),
            tenant.SubscriptionExpiresAtUtc
        });

        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            tenant.Id,
            "Core",
            "Tenant",
            tenant.Id.ToString(),
            AuditActionType.UpdateTenantSubscription,
            oldJson,
            newJson,
            request.Reason.Trim()));

        await db.SaveChangesAsync(ct);

        var tenantAdminIds = await db.Users
            .AsNoTracking()
            .Where(u => u.TenantId == tenant.Id && u.Role == UserRole.TenantAdmin && u.IsActive && !u.IsDeleted)
            .Select(u => u.Id)
            .ToListAsync(ct);

        foreach (var adminUserId in tenantAdminIds)
        {
            await publisher.Publish(
                new SubscriptionStatusChangedIntegrationEvent(
                    adminUserId,
                    "Tenant",
                    tenant.Id,
                    tenant.SubscriptionStatus.ToString(),
                    tenant.SubscriptionExpiresAtUtc,
                    request.Reason.Trim(),
                    DateTimeOffset.UtcNow),
                ct);
        }

        return Results.Ok(MapTenant(tenant));
    }

    private static async Task<IResult> GetDashboard(
        CoreDbContext db,
        IConsultantMetricsReader consultantMetricsReader,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var soonCutoff = now.AddDays(30);

        var tenantGrouped = await db.Tenants
            .AsNoTracking()
            .Where(t => !t.IsDeleted)
            .GroupBy(t => t.SubscriptionStatus)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var tenantsExpiringSoon = await db.Tenants
            .AsNoTracking()
            .CountAsync(
                t => !t.IsDeleted
                     && t.SubscriptionStatus == SubscriptionStatus.Active
                     && t.SubscriptionExpiresAtUtc != null
                     && t.SubscriptionExpiresAtUtc <= soonCutoff,
                ct);

        var tenantCounts = tenantGrouped.ToDictionary(x => x.Status, x => x.Count);
        var tenantMetrics = new TenantDashboardMetrics(
            Total: tenantCounts.Values.Sum(),
            Active: tenantCounts.GetValueOrDefault(SubscriptionStatus.Active),
            Pending: tenantCounts.GetValueOrDefault(SubscriptionStatus.Pending),
            Suspended: tenantCounts.GetValueOrDefault(SubscriptionStatus.Suspended),
            Expired: tenantCounts.GetValueOrDefault(SubscriptionStatus.Expired),
            ExpiringWithin30Days: tenantsExpiringSoon);

        var consultantMetrics = await consultantMetricsReader.GetSubscriptionMetricsAsync(ct);

        var userGrouped = await db.Users
            .AsNoTracking()
            .Where(u => u.IsActive && !u.IsDeleted)
            .GroupBy(u => u.Role)
            .Select(g => new { Role = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var roleCounts = userGrouped.ToDictionary(x => x.Role, x => x.Count);
        var userMetrics = new UserRoleMetrics(
            TotalActive: roleCounts.Values.Sum(),
            SuperAdmins: roleCounts.GetValueOrDefault(UserRole.SuperAdmin),
            TenantAdmins: roleCounts.GetValueOrDefault(UserRole.TenantAdmin),
            Doctors: roleCounts.GetValueOrDefault(UserRole.Doctor),
            Receptionists: roleCounts.GetValueOrDefault(UserRole.Reception),
            Nurses: roleCounts.GetValueOrDefault(UserRole.Nurse),
            Consultants: roleCounts.GetValueOrDefault(UserRole.Consultant),
            Patients: roleCounts.GetValueOrDefault(UserRole.Patient));

        return Results.Ok(new DashboardResponse(tenantMetrics, consultantMetrics, userMetrics, now));
    }

    private static async Task<IResult> CreateStaffUser(
        CreateStaffUserRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IPasswordHasher passwordHasher,
        HttpContext httpContext,
        CancellationToken ct)
    {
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

        if (request.Role is not (UserRole.TenantAdmin or UserRole.Doctor or UserRole.Reception or UserRole.Nurse))
        {
            return Results.BadRequest(ErrorResponse.BadRequest(
                "Role must be TenantAdmin, Doctor, Reception, or Nurse.",
                code: "VALIDATION_ERROR",
                traceId: httpContext.TraceIdentifier));
        }

        if (request.TenantId == Guid.Empty ||
            !await db.Tenants.AsNoTracking().AnyAsync(t => t.Id == request.TenantId && !t.IsDeleted, ct))
        {
            return Results.NotFound(ErrorResponse.NotFound("Tenant could not be found.", code: "TENANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));
        }

        var email = request.Email.Trim();
        var phone = request.PhoneNumber.Trim();

        if (await db.Users.AsNoTracking().AnyAsync(u => u.Email == email, ct))
            return Results.Conflict(ErrorResponse.Conflict("This email address is already registered.", code: "EMAIL_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));

        if (await db.Users.AsNoTracking().AnyAsync(u => u.PhoneNumber == phone, ct))
            return Results.Conflict(ErrorResponse.Conflict("This phone number is already registered.", code: "PHONE_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));

        var user = User.Create(
            request.TenantId,
            email,
            phone,
            passwordHasher.Hash(request.Password),
            request.FullName.Trim(),
            request.Role);

        db.Users.Add(user);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            request.TenantId,
            "Core",
            "User",
            user.Id.ToString(),
            AuditActionType.CreateUser,
            null,
            JsonSerializer.Serialize(new { user.Email, Role = user.Role.ToString(), user.TenantId }),
            request.Reason));

        await db.SaveChangesAsync(ct);

        return Results.Created($"/api/admin/users/{user.Id}", MapUser(user));
    }

    private static async Task<IResult> UpdateUserStatus(
        Guid userId,
        UpdateAccountStatusRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId && !u.IsDeleted, ct);
        if (user is null)
            return Results.NotFound(ErrorResponse.NotFound("User account could not be found.", code: "USER_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (user.Role == UserRole.SuperAdmin)
        {
            var guardError = await CheckSuperAdminDeactivationGuardsAsync(user, request.IsActive, currentUser, db, httpContext, ct);
            if (guardError is not null)
                return guardError;
        }

        var oldJson = JsonSerializer.Serialize(new { user.IsActive });
        user.SetActive(request.IsActive);

        if (!request.IsActive)
            await RevokeActiveRefreshTokensAsync(db, user.Id, ct);

        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            user.TenantId,
            "Core",
            "User",
            user.Id.ToString(),
            AuditActionType.UpdateUserStatus,
            oldJson,
            JsonSerializer.Serialize(new { user.IsActive }),
            request.Reason));

        await db.SaveChangesAsync(ct);

        return Results.Ok(MapUser(user));
    }

    private static async Task<IResult?> CheckSuperAdminDeactivationGuardsAsync(
        User targetUser,
        bool targetIsActive,
        ICurrentUserService currentUser,
        CoreDbContext db,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (targetIsActive)
            return null;

        if (currentUser.UserId.HasValue && targetUser.Id == currentUser.UserId.Value)
            return Results.Conflict(ErrorResponse.Conflict("You cannot deactivate your own SuperAdmin account.", code: "CANNOT_DEACTIVATE_SELF", traceId: httpContext.TraceIdentifier));

        if (targetUser.IsActive)
        {
            var otherActiveCount = await db.Users
                .AsNoTracking()
                .CountAsync(u => !u.IsDeleted && u.Role == UserRole.SuperAdmin && u.IsActive && u.Id != targetUser.Id, ct);

            if (otherActiveCount == 0)
                return Results.Conflict(ErrorResponse.Conflict("Cannot deactivate the last remaining active SuperAdmin account.", code: "LAST_SUPERADMIN_PROTECTED", traceId: httpContext.TraceIdentifier));
        }

        return null;
    }

    private static async Task RevokeActiveRefreshTokensAsync(CoreDbContext db, Guid userId, CancellationToken ct)
    {
        var activeTokens = await db.RefreshTokens
            .Where(rt => rt.UserId == userId && rt.RevokedAtUtc == null)
            .ToListAsync(ct);

        foreach (var token in activeTokens)
            token.Revoke();
    }

    private static AdminUserResponse MapUser(User u) => new(
        u.Id,
        u.TenantId,
        u.Email,
        u.PhoneNumber,
        u.FullName,
        u.Role.ToString(),
        u.IsActive,
        u.CreatedAtUtc);

    private static TenantResponse MapTenant(Tenant t) => new(
        t.Id,
        t.Name,
        t.TenantType.ToString(),
        t.SubscriptionPlan.ToString(),
        t.SubscriptionStatus.ToString(),
        t.SubscriptionExpiresAtUtc,
        t.IsActive,
        t.CreatedAtUtc);

    public sealed record CreateSuperAdminRequest(
        string Email,
        string PhoneNumber,
        string Password,
        string FullName,
        string? Reason = null);

    public sealed record UpdateAccountStatusRequest(
        bool IsActive,
        string? Reason = null);

    public sealed record AdminUserResponse(
        Guid Id,
        Guid? TenantId,
        string Email,
        string PhoneNumber,
        string FullName,
        string Role,
        bool IsActive,
        DateTime CreatedAtUtc);

    public sealed record CreateTenantRequest(
        string Name,
        TenantType TenantType,
        SubscriptionPlan SubscriptionPlan,
        string AdminEmail,
        string AdminPhoneNumber,
        string AdminPassword,
        string AdminFullName,
        SubscriptionStatus SubscriptionStatus = SubscriptionStatus.Active,
        DateTimeOffset? SubscriptionExpiresAtUtc = null,
        string? EnabledModulesJson = null,
        string? Reason = null);

    public sealed record UpdateTenantSubscriptionRequest(
        SubscriptionStatus SubscriptionStatus,
        SubscriptionPlan? SubscriptionPlan = null,
        DateTimeOffset? SubscriptionExpiresAtUtc = null,
        string Reason = "");

    public sealed record TenantResponse(
        Guid Id,
        string Name,
        string TenantType,
        string SubscriptionPlan,
        string SubscriptionStatus,
        DateTimeOffset? SubscriptionExpiresAtUtc,
        bool IsActive,
        DateTime CreatedAtUtc);

    public sealed record TenantProvisionedResponse(
        TenantResponse Tenant,
        AdminUserResponse AdminUser);

    public sealed record CreateStaffUserRequest(
        Guid TenantId,
        string Email,
        string PhoneNumber,
        string Password,
        string FullName,
        UserRole Role,
        string? Reason = null);

    public sealed record TenantDashboardMetrics(
        int Total,
        int Active,
        int Pending,
        int Suspended,
        int Expired,
        int ExpiringWithin30Days);

    public sealed record UserRoleMetrics(
        int TotalActive,
        int SuperAdmins,
        int TenantAdmins,
        int Doctors,
        int Receptionists,
        int Nurses,
        int Consultants,
        int Patients);

    public sealed record DashboardResponse(
        TenantDashboardMetrics Tenants,
        ConsultantSubscriptionMetrics Consultants,
        UserRoleMetrics ActiveUsers,
        DateTimeOffset GeneratedAtUtc);
}
