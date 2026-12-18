using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services;
using Erp.Modules.Core.Services.Sessions;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Legal;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Endpoints;

// Sign-in sessions: every user lists and remotely signs out their own sessions; the TenantAdmin does the same for the
// tenant's staff (audited) and reads the per-branch staff activity report.
public static class SessionEndpoints
{
    public const int MaxReportDays = 366;

    public static IEndpointRouteBuilder MapSessionEndpoints(this IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/api/core/me/sessions").RequireAuthorization();

        me.MapGet("/", ListMySessions)
            .WithName("ListMySessions")
            .WithSummary("The caller's sessions, newest first; open sessions only unless includeEnded is true.")
            .Produces<PagedResult<SessionResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized);

        me.MapPost("/{sessionId:guid}/sign-out", SignOutMySession)
            .WithName("SignOutMySession")
            .WithSummary("Signs one of the caller's own sessions out: its refresh tokens are revoked and its hub connections close. Signing out an ended session changes nothing.")
            .WithErrorCodes("SESSION_NOT_FOUND")
            .Produces<SessionResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status401Unauthorized)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        var tenant = app.MapGroup("/api/tenant").RequireAuthorization(Policies.TenantAdmin);

        tenant.MapGet("/staff/{userId:guid}/sessions", ListStaffSessions)
            .WithName("TenantListStaffSessions")
            .WithSummary("Sessions of one staff member of the caller's tenant, newest first; open sessions only unless includeEnded is true.")
            .WithErrorCodes("USER_NOT_FOUND")
            .Produces<PagedResult<SessionResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        tenant.MapPost("/staff/{userId:guid}/sessions/{sessionId:guid}/sign-out", SignOutStaffSession)
            .RequireLegalAcceptance()
            .WithName("TenantSignOutStaffSession")
            .WithSummary("Signs a staff member's session out remotely (refresh tokens revoked, hub connections closed); audited.")
            .WithErrorCodes("USER_NOT_FOUND", "SESSION_NOT_FOUND")
            .Produces<SessionResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        tenant.MapGet("/reports/branch-activity", GetBranchActivity)
            .WithName("TenantBranchActivityReport")
            .WithSummary("Per branch and staff member: sessions, first sign-in, last sign-out and signed-in time clipped to the range. Sessions without a branch appear under no branch.")
            .WithErrorCodes("INVALID_DATE_RANGE", "BRANCH_NOT_FOUND")
            .Produces<BranchActivityResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> ListMySessions(
        [AsParameters] OptionalPaging pagedRequest,
        bool? includeEnded,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IBranchDirectory branches,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return Unauthorized(httpContext);

        return Results.Ok(await PageAsync(db, branches, userId, currentUser.TenantId, currentUser.SessionId, includeEnded == true, pagedRequest, ct));
    }

    private static async Task<IResult> SignOutMySession(
        Guid sessionId,
        ICurrentUserService currentUser,
        CoreDbContext db,
        BranchSessionService sessions,
        IBranchDirectory branches,
        NotificationDispatcher notifications,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.UserId is not { } userId)
            return Unauthorized(httpContext);

        if (!await db.BranchSessions.AsNoTracking().AnyAsync(s => s.Id == sessionId && s.UserId == userId, ct))
            return SessionNotFound(httpContext);

        var reason = currentUser.SessionId == sessionId ? SessionEndReason.SignOut : SessionEndReason.RemoteSignOut;
        var ended = await sessions.EndAsync(sessionId, reason, revokeTokens: true, ct);
        if (ended > 0 && reason == SessionEndReason.RemoteSignOut)
            await NotifySignedOutRemotelyAsync(notifications, userId, sessionId, byTenantAdmin: false, ct);
        return Results.Ok(await LoadAsync(db, branches, sessionId, currentUser.SessionId, currentUser.TenantId, ct));
    }

    // A security notice to the session's owner; it names who ended the session (the owner from another session, or the
    // TenantAdmin), never the device key.
    private static Task NotifySignedOutRemotelyAsync(NotificationDispatcher notifications, Guid ownerUserId, Guid sessionId, bool byTenantAdmin, CancellationToken ct)
        => notifications.DispatchAsync(
            ownerUserId,
            Services.Notifications.NotificationTypeCatalog.SessionSignedOutRemotely,
            "Session Signed Out",
            byTenantAdmin
                ? "Your administrator signed out one of your sessions. Sign in again on that device if you still need it."
                : "One of your sessions was signed out from another device. If this was not you, change your password.",
            JsonSerializer.Serialize(new { sessionId, signedOutBy = byTenantAdmin ? Roles.TenantAdmin : "Self" }),
            ct);

    private static async Task<IResult> ListStaffSessions(
        Guid userId,
        [AsParameters] OptionalPaging pagedRequest,
        bool? includeEnded,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IBranchDirectory branches,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.TenantId is not { } tenantId || tenantId == Guid.Empty)
            return ForbiddenNoTenant(httpContext);

        if (!await IsTenantStaffAsync(db, userId, tenantId, ct))
            return UserNotFound(httpContext);

        return Results.Ok(await PageAsync(db, branches, userId, tenantId, null, includeEnded == true, pagedRequest, ct));
    }

    private static async Task<IResult> SignOutStaffSession(
        Guid userId,
        Guid sessionId,
        ICurrentUserService currentUser,
        CoreDbContext db,
        BranchSessionService sessions,
        IBranchDirectory branches,
        NotificationDispatcher notifications,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.TenantId is not { } tenantId || tenantId == Guid.Empty)
            return ForbiddenNoTenant(httpContext);

        if (!await IsTenantStaffAsync(db, userId, tenantId, ct))
            return UserNotFound(httpContext);

        var target = await db.BranchSessions.AsNoTracking()
            .Where(s => s.Id == sessionId && s.UserId == userId)
            .Select(s => new { s.SignedOutAtUtc, s.BranchId })
            .FirstOrDefaultAsync(ct);
        if (target is null)
            return SessionNotFound(httpContext);

        // The session end, its audit entry and the owner's notice commit together; the notice is pushed, and the session
        // cache and hub connections are invalidated, only after the commit, because their revalidation reads committed
        // data on another connection.
        await AfterCommit.DeferPushesAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var ended = await sessions.EndWithoutInvalidationAsync(sessionId, SessionEndReason.RemoteSignOut, revokeTokens: true, ct);
            if (ended > 0)
            {
                db.AuditLogs.Add(AuditLog.Create(
                    currentUser.UserId, tenantId, ModuleNames.Core, nameof(BranchSession), sessionId.ToString(),
                    AuditActionType.SignOutStaffSession,
                    JsonSerializer.Serialize(new { userId, target.BranchId, Open = true }),
                    JsonSerializer.Serialize(new { Open = false, EndReason = nameof(SessionEndReason.RemoteSignOut) })));
                await NotifySignedOutRemotelyAsync(notifications, userId, sessionId, byTenantAdmin: userId != currentUser.UserId, ct);
                await db.SaveChangesAsync(ct);
            }

            await tx.CommitAsync(ct);
        });

        await sessions.InvalidateAsync(sessionId, CancellationToken.None);
        return Results.Ok(await LoadAsync(db, branches, sessionId, null, tenantId, ct));
    }

    // Branch staff of the tenant, TenantAdmin included; patients and platform users never match.
    private static Task<bool> IsTenantStaffAsync(CoreDbContext db, Guid userId, Guid tenantId, CancellationToken ct)
        => db.Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.TenantId == tenantId &&
                                                 (u.Role == UserRole.TenantAdmin || u.Role == UserRole.Reception || u.Role == UserRole.Doctor || u.Role == UserRole.Nurse), ct);

    private static async Task<PagedResult<SessionResponse>> PageAsync(
        CoreDbContext db,
        IBranchDirectory branches,
        Guid userId,
        Guid? tenantId,
        Guid? currentSessionId,
        bool includeEnded,
        PagedRequest pagedRequest,
        CancellationToken ct)
    {
        var query = db.BranchSessions.AsNoTracking().Where(s => s.UserId == userId);
        if (!includeEnded)
            query = query.Where(s => s.SignedOutAtUtc == null);

        var page = await query
            .OrderByDescending(s => s.SignedInAtUtc)
            .ThenBy(s => s.Id)
            .Select(s => new SessionResponse(
                s.Id,
                s.BranchId,
                null,
                s.DeviceId,
                db.RegisteredDevices.Where(d => d.Id == s.DeviceId).Select(d => d.Name).FirstOrDefault(),
                s.BranchSource.ToString(),
                s.SignedInAtUtc,
                s.LastSeenAtUtc,
                s.SignedOutAtUtc,
                s.EndReason == null ? null : s.EndReason.ToString(),
                s.SignedOutAtUtc == null,
                s.Id == currentSessionId))
            .ToPagedResultAsync(pagedRequest, ct);

        var names = await BranchNamesAsync(branches, tenantId, ct);
        return PagedResult<SessionResponse>.Create(
            page.Items.Select(s => s with { BranchName = s.BranchId.HasValue ? names.GetValueOrDefault(s.BranchId.Value) : null }).ToList(),
            page.TotalCount,
            page.PageNumber,
            page.PageSize);
    }

    private static async Task<SessionResponse> LoadAsync(
        CoreDbContext db,
        IBranchDirectory branches,
        Guid sessionId,
        Guid? currentSessionId,
        Guid? tenantId,
        CancellationToken ct)
    {
        var session = await db.BranchSessions.AsNoTracking()
            .Where(s => s.Id == sessionId)
            .Select(s => new SessionResponse(
                s.Id,
                s.BranchId,
                null,
                s.DeviceId,
                db.RegisteredDevices.Where(d => d.Id == s.DeviceId).Select(d => d.Name).FirstOrDefault(),
                s.BranchSource.ToString(),
                s.SignedInAtUtc,
                s.LastSeenAtUtc,
                s.SignedOutAtUtc,
                s.EndReason == null ? null : s.EndReason.ToString(),
                s.SignedOutAtUtc == null,
                s.Id == currentSessionId))
            .SingleAsync(ct);

        var names = await BranchNamesAsync(branches, tenantId, ct);
        return session with { BranchName = session.BranchId.HasValue ? names.GetValueOrDefault(session.BranchId.Value) : null };
    }

    private static async Task<Dictionary<Guid, string>> BranchNamesAsync(IBranchDirectory branches, Guid? tenantId, CancellationToken ct)
        => tenantId.HasValue
            ? (await branches.ListBranchesAsync(tenantId.Value, ct)).ToDictionary(b => b.Id, b => b.Name)
            : new Dictionary<Guid, string>();

    private static async Task<IResult> GetBranchActivity(
        [AsParameters] OptionalPaging pagedRequest,
        DateTimeOffset? from,
        DateTimeOffset? to,
        Guid? branchId,
        ICurrentUserService currentUser,
        CoreDbContext db,
        IBranchDirectory branches,
        HttpContext httpContext,
        CancellationToken ct)
    {
        if (currentUser.TenantId is not { } tenantId || tenantId == Guid.Empty)
            return ForbiddenNoTenant(httpContext);

        if (from is null || to is null || to <= from || (to.Value - from.Value).TotalDays > MaxReportDays)
        {
            return Results.BadRequest(ErrorResponse.BadRequest(
                $"from and to are required, to must be after from, and the range is at most {MaxReportDays} days.",
                code: "INVALID_DATE_RANGE",
                traceId: httpContext.TraceIdentifier));
        }

        // A branch of another tenant looks like a branch that does not exist.
        if (branchId.HasValue && (await branches.GetBranchAsync(branchId.Value, ct))?.TenantId != tenantId)
            return BranchNotFound(httpContext);

        var start = from.Value.ToUniversalTime();
        var end = to.Value.ToUniversalTime();
        var now = DateTimeOffset.UtcNow;

        // One grouped query: each session counts only the part of it that falls inside the range, and an open session
        // counts up to now.
        var sql = """
            SELECT s."BranchId" AS "BranchId",
                   s."UserId" AS "UserId",
                   u."FullName" AS "FullName",
                   u."Role" AS "Role",
                   COUNT(*)::int AS "Sessions",
                   MIN(s."SignedInAtUtc") AS "FirstSignInAtUtc",
                   MAX(s."SignedOutAtUtc") AS "LastSignOutAtUtc",
                   COALESCE(SUM(GREATEST(EXTRACT(EPOCH FROM (LEAST(COALESCE(s."SignedOutAtUtc", {3}), {2}) - GREATEST(s."SignedInAtUtc", {1}))), 0)), 0)::bigint AS "SignedInSeconds",
                   (COUNT(*) FILTER (WHERE s."SignedOutAtUtc" IS NULL))::int AS "OpenSessions"
            FROM core.branch_sessions s
            JOIN core.users u ON u."Id" = s."UserId"
            WHERE s."TenantId" = {0} AND s."SignedInAtUtc" < {2} AND COALESCE(s."SignedOutAtUtc", {3}) > {1}
            """;
        var parameters = new List<object> { tenantId, start, end, now };
        if (branchId.HasValue)
        {
            sql += "\n  AND s.\"BranchId\" = {4}";
            parameters.Add(branchId.Value);
        }

        sql += "\nGROUP BY s.\"BranchId\", s.\"UserId\", u.\"FullName\", u.\"Role\"";

        var page = await db.Database.SqlQueryRaw<BranchActivityRow>(sql, parameters.ToArray())
            .OrderBy(r => r.BranchId)
            .ThenBy(r => r.FullName)
            .ThenBy(r => r.UserId)
            .ToPagedResultAsync(pagedRequest, ct);

        var names = (await branches.ListBranchesAsync(tenantId, ct)).ToDictionary(b => b.Id, b => b.Name);
        var rows = page.Items
            .Select(r => new BranchActivityItem(
                r.BranchId,
                r.BranchId.HasValue ? names.GetValueOrDefault(r.BranchId.Value) : null,
                r.UserId,
                r.FullName,
                r.Role,
                r.Sessions,
                r.OpenSessions,
                r.FirstSignInAtUtc,
                r.LastSignOutAtUtc,
                r.SignedInSeconds))
            .ToList();

        return Results.Ok(new BranchActivityResponse(
            start,
            end,
            PagedResult<BranchActivityItem>.Create(rows, page.TotalCount, page.PageNumber, page.PageSize)));
    }

    private static IResult Unauthorized(HttpContext httpContext)
        => Results.Json(ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status401Unauthorized);

    private static IResult ForbiddenNoTenant(HttpContext httpContext)
        => Results.Json(ErrorResponse.Forbidden("Tenant context is missing for this account.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier), statusCode: StatusCodes.Status403Forbidden);

    private static IResult SessionNotFound(HttpContext httpContext)
        => Results.NotFound(ErrorResponse.NotFound("The session could not be found.", code: "SESSION_NOT_FOUND", traceId: httpContext.TraceIdentifier));

    private static IResult UserNotFound(HttpContext httpContext)
        => Results.NotFound(ErrorResponse.NotFound("Staff user could not be found.", code: "USER_NOT_FOUND", traceId: httpContext.TraceIdentifier));

    private static IResult BranchNotFound(HttpContext httpContext)
        => Results.NotFound(ErrorResponse.NotFound("The branch could not be found.", code: "BRANCH_NOT_FOUND", traceId: httpContext.TraceIdentifier));

    public sealed record SessionResponse(
        Guid Id,
        Guid? BranchId,
        string? BranchName,
        Guid? DeviceId,
        string? DeviceName,
        string BranchSource,
        DateTimeOffset SignedInAtUtc,
        DateTimeOffset LastSeenAtUtc,
        DateTimeOffset? SignedOutAtUtc,
        string? EndReason,
        bool IsOpen,
        bool IsCurrent);

    public sealed class BranchActivityRow
    {
        public Guid? BranchId { get; set; }
        public Guid UserId { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public int Sessions { get; set; }
        public DateTimeOffset FirstSignInAtUtc { get; set; }
        public DateTimeOffset? LastSignOutAtUtc { get; set; }
        public long SignedInSeconds { get; set; }
        public int OpenSessions { get; set; }
    }

    public sealed record BranchActivityItem(
        Guid? BranchId,
        string? BranchName,
        Guid UserId,
        string FullName,
        string Role,
        int Sessions,
        int OpenSessions,
        DateTimeOffset FirstSignInAtUtc,
        DateTimeOffset? LastSignOutAtUtc,
        long SignedInSeconds);

    public sealed record BranchActivityResponse(DateTimeOffset FromUtc, DateTimeOffset ToUtc, PagedResult<BranchActivityItem> Rows);
}
