using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services;
using Erp.Modules.Core.Services.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Erp.Modules.Core.Endpoints;

public static class AdminEndpoints
{
    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin")
            .RequireAuthorization(Policies.SuperAdmin);

        group.MapPost("/superadmins", CreateSuperAdmin)
            .WithName("CreateSuperAdmin")
            .WithErrorCodes("EMAIL_ALREADY_EXISTS", "PHONE_ALREADY_EXISTS")
            .Produces<AdminUserResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/superadmins", GetSuperAdmins)
            .WithName("GetSuperAdmins")
            .Produces<PagedResult<AdminUserResponse>>(StatusCodes.Status200OK);

        group.MapPatch("/superadmins/{userId:guid}/status", UpdateSuperAdminStatus)
            .WithName("UpdateSuperAdminStatus")
            .WithErrorCodes("USER_NOT_FOUND", "CANNOT_DEACTIVATE_SELF", "LAST_SUPERADMIN_PROTECTED")
            .Produces<AdminUserResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/tenants", CreateTenant)
            .WithName("CreateTenant")
            .WithErrorCodes("EMAIL_ALREADY_EXISTS", "PHONE_ALREADY_EXISTS", "PLAN_NOT_FOUND")
            .Produces<TenantProvisionedResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapGet("/tenants", GetTenants)
            .WithName("GetTenants")
            .Produces<PagedResult<TenantResponse>>(StatusCodes.Status200OK);

        group.MapPost("/tenants/{tenantId:guid}/provision", ReprovisionTenant)
            .WithName("AdminReprovisionTenant")
            .WithErrorCodes("TENANT_NOT_FOUND", "TENANT_NOT_PROVISIONABLE")
            .Produces<TenantReprovisionResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPatch("/tenants/{tenantId:guid}/status", UpdateTenantStatus)
            .WithName("AdminUpdateTenantStatus")
            .WithErrorCodes("TENANT_NOT_FOUND")
            .Produces<TenantResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPatch("/tenants/{tenantId:guid}/subscription", UpdateTenantSubscription)
            .WithName("UpdateTenantSubscription")
            .WithErrorCodes("TENANT_NOT_FOUND", "PLAN_NOT_FOUND")
            .Produces<TenantResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPost("/users", CreateStaffUser)
            .WithName("AdminCreateUser")
            .WithErrorCodes("TENANT_NOT_FOUND", "EMAIL_ALREADY_EXISTS", "PHONE_ALREADY_EXISTS")
            .Produces<AdminUserResponse>(StatusCodes.Status201Created)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
            .Produces<ErrorResponse>(StatusCodes.Status409Conflict);

        group.MapPatch("/users/{userId:guid}/status", UpdateUserStatus)
            .WithName("AdminUpdateUserStatus")
            .WithErrorCodes("USER_NOT_FOUND", "CANNOT_DEACTIVATE_SELF", "LAST_SUPERADMIN_PROTECTED")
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
        var email = request.Email.Trim();
        var phone = request.PhoneNumber.Trim();

        if (await db.Users.AsNoTracking().AnyAsync(u => u.NormalizedEmail == User.NormalizeEmail(email), ct))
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
            ModuleNames.Core,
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
        SessionValidator sessionValidator,
        HttpContext httpContext,
        CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockSuperAdminStatusChangesAsync(db, ct);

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
            ModuleNames.Core,
            "User",
            user.Id.ToString(),
            AuditActionType.UpdateSuperAdminStatus,
            oldJson,
            JsonSerializer.Serialize(new { user.IsActive }),
            request.Reason));

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await sessionValidator.InvalidateUserAsync(user.Id, ct);

        return Results.Ok(MapUser(user));
    }

    // All SuperAdmin status changes take one transaction-scoped lock, so the "at least one active SuperAdmin" check
    // and the update cannot interleave when two SuperAdmins deactivate each other at the same time.
    private static Task LockSuperAdminStatusChangesAsync(CoreDbContext db, CancellationToken ct)
        => db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7419261873451)", ct);

    // Compatibility adapter: the old subscription fields become the tenant's plan and initial module rows (Active without
    // an expiry stays open-ended, as before, and is listed as legacy). Later changes go through the billing routes.
    private static async Task<IResult> CreateTenant(
        CreateTenantRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IPasswordHasher passwordHasher,
        IIntegrationEventDispatcher events,
        IOptions<BillingOptions> billing,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var adminEmail = request.AdminEmail.Trim();
        var adminPhone = request.AdminPhoneNumber.Trim();

        if (await db.Users.AsNoTracking().AnyAsync(u => u.NormalizedEmail == User.NormalizeEmail(adminEmail), ct))
            return Results.Conflict(ErrorResponse.Conflict("This email address is already registered.", code: "EMAIL_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));

        if (await db.Users.AsNoTracking().AnyAsync(u => u.PhoneNumber == adminPhone, ct))
            return Results.Conflict(ErrorResponse.Conflict("This phone number is already registered.", code: "PHONE_ALREADY_EXISTS", traceId: httpContext.TraceIdentifier));

        var plan = await FindPlanAsync(db, request.SubscriptionPlan, ct);
        if (plan is null)
            return Results.NotFound(ErrorResponse.NotFound("The plan could not be found.", code: "PLAN_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var now = DateTimeOffset.UtcNow;
        var tenant = Tenant.Create(request.Name.Trim(), request.TenantType);
        var subscription = TenantSubscription.Create(tenant.Id, plan.Id, now);
        foreach (var module in TenantModules.SellableOrDefault(request.EnabledModulesJson))
            subscription.AddPendingModule(module, now);
        subscription.ApplyLegacyStatus(request.SubscriptionStatus, request.SubscriptionExpiresAtUtc, now, billing.Value.GraceDays);

        var adminUser = User.Create(
            tenant.Id,
            adminEmail,
            adminPhone,
            passwordHasher.Hash(request.AdminPassword),
            request.AdminFullName.Trim(),
            UserRole.TenantAdmin);

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        db.Tenants.Add(tenant);
        db.TenantSubscriptions.Add(subscription);
        db.Users.Add(adminUser);

        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            tenant.Id,
            ModuleNames.Core,
            "Tenant",
            tenant.Id.ToString(),
            AuditActionType.CreateTenant,
            null,
            JsonSerializer.Serialize(new
            {
                tenant.Name,
                TenantType = tenant.TenantType.ToString(),
                Plan = plan.Code,
                SubscriptionStatus = subscription.SummaryStatus(now, billing.Value.GraceDays),
                Modules = subscription.Snapshot()
            }),
            request.Reason));

        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            tenant.Id,
            ModuleNames.Core,
            "User",
            adminUser.Id.ToString(),
            AuditActionType.CreateUser,
            null,
            JsonSerializer.Serialize(new { adminUser.Email, Role = adminUser.Role.ToString(), adminUser.TenantId }),
            request.Reason));

        // Stored with the tenant in one transaction: the center is provisioned even if delivery fails and is retried.
        if (IsProvisionable(tenant.TenantType))
            db.AddIntegrationEvent(new TenantProvisionedIntegrationEvent(tenant.Id, tenant.Name, tenant.TenantType, DateTimeOffset.UtcNow));

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await events.FlushPendingAsync(ct);

        return Results.Created(
            $"/api/admin/tenants/{tenant.Id}",
            new TenantProvisionedResponse(MapTenant(tenant, subscription, plan, now, billing.Value.GraceDays), MapUser(adminUser)));
    }

    // The old plan names are the codes of the three seeded plans; if the platform owner removed one, the default plan
    // is used.
    private static async Task<TenantPlan?> FindPlanAsync(CoreDbContext db, SubscriptionPlan plan, CancellationToken ct)
    {
        var code = plan.ToString();
        return await db.TenantPlans.AsNoTracking().FirstOrDefaultAsync(p => p.Code == code, ct)
               ?? await db.TenantPlans.AsNoTracking().FirstOrDefaultAsync(p => p.IsDefault, ct);
    }

    private static async Task<IResult> GetTenants(
        [AsParameters] PagedRequest pagedRequest,
        SubscriptionStatus? subscriptionStatus,
        TenantType? tenantType,
        CoreDbContext db,
        IOptions<BillingOptions> billing,
        CancellationToken ct)
    {
        var rows =
            from t in db.Tenants.AsNoTracking()
            join s in TenantSubscriptionQueries.Summaries(db, DateTimeOffset.UtcNow, billing.Value.GraceDays) on t.Id equals s.TenantId
            where !t.IsDeleted
            select new { Tenant = t, Summary = s };

        if (subscriptionStatus.HasValue)
        {
            var status = subscriptionStatus.Value.ToString();
            rows = rows.Where(x => x.Summary.Status == status);
        }

        if (tenantType.HasValue)
            rows = rows.Where(x => x.Tenant.TenantType == tenantType.Value);

        var result = await rows
            .OrderByDescending(x => x.Tenant.CreatedAtUtc)
            .Select(x => new TenantResponse(
                x.Tenant.Id,
                x.Tenant.Name,
                x.Tenant.TenantType.ToString(),
                x.Summary.PlanCode,
                x.Summary.Status,
                x.Summary.ExpiresAtUtc,
                x.Tenant.IsActive,
                x.Tenant.CreatedAtUtc))
            .ToPagedResultAsync(pagedRequest, ct);

        return Results.Ok(result);
    }

    // Re-sends the provisioning event for a tenant whose center is missing. Safe to repeat: the HospitalBookings handler
    // creates a center only when the tenant has none, under a per-tenant lock.
    private static async Task<IResult> ReprovisionTenant(
        Guid tenantId,
        ReprovisionTenantRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IIntegrationEventDispatcher events,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        if (tenant is null)
            return Results.NotFound(ErrorResponse.NotFound("Tenant could not be found.", code: "TENANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (!IsProvisionable(tenant.TenantType))
            return Results.Conflict(ErrorResponse.Conflict("Only hospital and clinic tenants are provisioned with a center.", code: "TENANT_NOT_PROVISIONABLE", traceId: httpContext.TraceIdentifier));

        var provisioned = new TenantProvisionedIntegrationEvent(tenant.Id, tenant.Name, tenant.TenantType, DateTimeOffset.UtcNow);
        db.AddIntegrationEvent(provisioned);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            tenant.Id,
            ModuleNames.Core,
            nameof(Tenant),
            tenant.Id.ToString(),
            AuditActionType.ReprovisionTenant,
            null,
            JsonSerializer.Serialize(new { provisioned.EventId }),
            request.Reason.Trim()));
        await db.SaveChangesAsync(ct);
        await events.FlushPendingAsync(ct);

        return Results.Ok(new TenantReprovisionResponse(tenant.Id, provisioned.EventId));
    }

    private static bool IsProvisionable(TenantType tenantType) => tenantType is TenantType.Hospital or TenantType.Clinic;

    // Deactivation ends every session of the tenant's users on their next request; a subscription change does not.
    private static async Task<IResult> UpdateTenantStatus(
        Guid tenantId,
        UpdateTenantStatusRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        SessionValidator sessionValidator,
        BillingCache billingCache,
        IOptions<BillingOptions> billing,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        if (tenant is null)
            return Results.NotFound(ErrorResponse.NotFound("Tenant could not be found.", code: "TENANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var oldJson = JsonSerializer.Serialize(new { tenant.IsActive });
        tenant.SetActive(request.IsActive);

        if (!request.IsActive)
        {
            var now = DateTimeOffset.UtcNow;
            var tenantUserIds = db.Users.Where(u => u.TenantId == tenant.Id).Select(u => u.Id);
            await db.RefreshTokens
                .Where(rt => tenantUserIds.Contains(rt.UserId) && rt.RevokedAtUtc == null)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(rt => rt.RevokedAtUtc, now)
                    .SetProperty(rt => rt.UpdatedAt, now), ct);
        }

        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            tenant.Id,
            ModuleNames.Core,
            nameof(Tenant),
            tenant.Id.ToString(),
            AuditActionType.UpdateTenantStatus,
            oldJson,
            JsonSerializer.Serialize(new { tenant.IsActive }),
            request.Reason.Trim()));

        await db.SaveChangesAsync(ct);
        await sessionValidator.InvalidateTenantAsync(tenant.Id, ct);
        billingCache.EvictTenant(tenant.Id);

        return Results.Ok(await MapTenantAsync(db, tenant, billing.Value.GraceDays, ct));
    }

    // Deprecated adapter for the old manual subscription: a status maps to resume, pending, suspend or expire, a plan to
    // a plan change, and an expiry to an audited manual PaidThroughUtc for every module. New clients use the billing routes.
    private static async Task<IResult> UpdateTenantSubscription(
        Guid tenantId,
        UpdateTenantSubscriptionRequest request,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IIntegrationEventDispatcher events,
        BillingCache billingCache,
        IOptions<BillingOptions> billing,
        HttpContext httpContext,
        CancellationToken ct)
    {
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId && !t.IsDeleted, ct);
        var subscription = tenant is null ? null : await TenantSubscriptionQueries.LoadTrackedAsync(db, tenantId, ct);
        if (tenant is null || subscription is null)
            return Results.NotFound(ErrorResponse.NotFound("Tenant could not be found.", code: "TENANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        var now = DateTimeOffset.UtcNow;
        var graceDays = billing.Value.GraceDays;
        var oldJson = JsonSerializer.Serialize(new
        {
            subscription.PlanId,
            SubscriptionStatus = subscription.SummaryStatus(now, graceDays),
            Modules = subscription.Snapshot()
        });

        if (request.SubscriptionPlan.HasValue)
        {
            var plan = await FindPlanAsync(db, request.SubscriptionPlan.Value, ct);
            if (plan is null)
                return Results.NotFound(ErrorResponse.NotFound("The plan could not be found.", code: "PLAN_NOT_FOUND", traceId: httpContext.TraceIdentifier));
            subscription.ChangePlan(plan.Id, now);
        }

        subscription.ApplyLegacyStatus(request.SubscriptionStatus, request.SubscriptionExpiresAtUtc, now, graceDays);

        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId,
            tenant.Id,
            ModuleNames.Core,
            "Tenant",
            tenant.Id.ToString(),
            AuditActionType.UpdateTenantSubscription,
            oldJson,
            JsonSerializer.Serialize(new
            {
                subscription.PlanId,
                SubscriptionStatus = subscription.SummaryStatus(now, graceDays),
                Modules = subscription.Snapshot()
            }),
            request.Reason.Trim()));

        db.AddIntegrationEvent(new TenantModulesChangedIntegrationEvent(
            tenant.Id, TenantModuleChangeKinds.ManualAdjustment, subscription.Snapshot(), request.Reason.Trim(), now));

        await db.SaveChangesAsync(ct);
        billingCache.EvictTenant(tenant.Id);
        await events.FlushPendingAsync(ct);

        return Results.Ok(await MapTenantAsync(db, tenant, graceDays, ct));
    }

    private static async Task<IResult> GetDashboard(
        CoreDbContext db,
        IConsultantMetricsReader consultantMetricsReader,
        IOptions<BillingOptions> billing,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var soonCutoff = now.AddDays(30);

        var summaries =
            from t in db.Tenants.AsNoTracking()
            join s in TenantSubscriptionQueries.Summaries(db, now, billing.Value.GraceDays) on t.Id equals s.TenantId
            where !t.IsDeleted
            select s;

        var tenantGrouped = await summaries
            .GroupBy(s => s.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var activeStatus = nameof(SubscriptionStatus.Active);
        var tenantsExpiringSoon = await summaries.CountAsync(
            s => s.Status == activeStatus && s.ExpiresAtUtc != null && s.ExpiresAtUtc <= soonCutoff,
            ct);

        var tenantCounts = tenantGrouped.ToDictionary(x => x.Status, x => x.Count);
        var tenantMetrics = new TenantDashboardMetrics(
            Total: tenantCounts.Values.Sum(),
            Active: tenantCounts.GetValueOrDefault(nameof(SubscriptionStatus.Active)),
            Pending: tenantCounts.GetValueOrDefault(nameof(SubscriptionStatus.Pending)),
            Suspended: tenantCounts.GetValueOrDefault(nameof(SubscriptionStatus.Suspended)),
            Expired: tenantCounts.GetValueOrDefault(nameof(SubscriptionStatus.Expired)),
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
        if (request.TenantId == Guid.Empty ||
            !await db.Tenants.AsNoTracking().AnyAsync(t => t.Id == request.TenantId && !t.IsDeleted, ct))
        {
            return Results.NotFound(ErrorResponse.NotFound("Tenant could not be found.", code: "TENANT_NOT_FOUND", traceId: httpContext.TraceIdentifier));
        }

        var email = request.Email.Trim();
        var phone = request.PhoneNumber.Trim();

        if (await db.Users.AsNoTracking().AnyAsync(u => u.NormalizedEmail == User.NormalizeEmail(email), ct))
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
            ModuleNames.Core,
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
        SessionValidator sessionValidator,
        HttpContext httpContext,
        CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId && !u.IsDeleted, ct);
        if (user is null)
            return Results.NotFound(ErrorResponse.NotFound("User account could not be found.", code: "USER_NOT_FOUND", traceId: httpContext.TraceIdentifier));

        if (user.Role == UserRole.SuperAdmin)
        {
            await LockSuperAdminStatusChangesAsync(db, ct);
            await db.Entry(user).ReloadAsync(ct);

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
            ModuleNames.Core,
            "User",
            user.Id.ToString(),
            AuditActionType.UpdateUserStatus,
            oldJson,
            JsonSerializer.Serialize(new { user.IsActive }),
            request.Reason));

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await sessionValidator.InvalidateUserAsync(user.Id, ct);

        // The platform owner may suspend a patient account but never receives the patient's personal data.
        var response = MapUser(user);
        if (user.Role == UserRole.Patient)
            response = response with { Email = null, PhoneNumber = null, FullName = null };
        return Results.Ok(response);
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

    // subscriptionPlan, subscriptionStatus and subscriptionExpiresAtUtc are computed from the subscription (plan code,
    // summary status, earliest end of an active module) so existing clients keep working.
    private static TenantResponse MapTenant(Tenant t, TenantSubscription subscription, TenantPlan plan, DateTimeOffset now, int graceDays) => new(
        t.Id,
        t.Name,
        t.TenantType.ToString(),
        plan.Code,
        subscription.SummaryStatus(now, graceDays),
        subscription.EarliestPaidThroughUtc(),
        t.IsActive,
        t.CreatedAtUtc);

    private static async Task<TenantResponse> MapTenantAsync(CoreDbContext db, Tenant tenant, int graceDays, CancellationToken ct)
    {
        var subscription = await db.TenantSubscriptions.AsNoTracking().Include(s => s.Modules).FirstAsync(s => s.TenantId == tenant.Id, ct);
        var plan = await db.TenantPlans.AsNoTracking().FirstAsync(p => p.Id == subscription.PlanId, ct);
        return MapTenant(tenant, subscription, plan, DateTimeOffset.UtcNow, graceDays);
    }

    public sealed record CreateSuperAdminRequest(
        string Email,
        string PhoneNumber,
        string Password,
        string FullName,
        string? Reason = null);

    public sealed record UpdateAccountStatusRequest(
        bool IsActive,
        string? Reason = null);

    // Email, PhoneNumber and FullName are null when the account is a patient's.
    public sealed record AdminUserResponse(
        Guid Id,
        Guid? TenantId,
        string? Email,
        string? PhoneNumber,
        string? FullName,
        string Role,
        bool IsActive,
        DateTimeOffset CreatedAtUtc);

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

    public sealed record ReprovisionTenantRequest(string Reason = "");

    public sealed record TenantReprovisionResponse(Guid TenantId, Guid EventId);

    public sealed record UpdateTenantStatusRequest(
        bool IsActive,
        string Reason = "");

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
        DateTimeOffset CreatedAtUtc);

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
