using System.Text.Json;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Erp.Modules.Core.Endpoints;

// Per-tenant approval of cross-tenant history (owner decision M-02): the patient, or a guardian for a dependent, decides in
// the app which tenants' clinicians may see records from other tenants. Only the patient's own session grants or revokes;
// staff have no route here, so a desk cannot approve on the patient's behalf.
public static class HistoryAccessEndpoints
{
    public static IEndpointRouteBuilder MapHistoryAccessEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/core/patients/me/history-access").RequireAuthorization(Policies.PatientOnly);

        group.MapGet("/", List)
            .WithName("GetMyHistoryAccessApprovals")
            .WithSummary("Tenants approved (and formerly approved) to see records from other tenants; dependentPatientId for a linked child.")
            .WithErrorCodes("INVALID_PATIENT_IDENTITY", "DEPENDENT_NOT_LINKED")
            .Produces<List<HistoryAccessApprovalResponse>>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden);

        group.MapPost("/", Grant)
            .WithName("GrantHistoryAccessToTenant")
            .WithSummary("Approves one tenant (by tenantId, or by the hospitalCenterId shown on a booking) to see the patient's records from other tenants, while history-sharing consent is active. Idempotent.")
            .WithErrorCodes("INVALID_PATIENT_IDENTITY", "DEPENDENT_NOT_LINKED", "TENANT_NOT_FOUND", "VALIDATION_ERROR")
            .Produces<HistoryAccessApprovalResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{tenantId:guid}/revoke", Revoke)
            .WithName("RevokeHistoryAccessFromTenant")
            .WithSummary("Revokes the tenant's approval; the tenant's clinicians see only its own records from the next read.")
            .WithErrorCodes("INVALID_PATIENT_IDENTITY", "DEPENDENT_NOT_LINKED", "HISTORY_ACCESS_NOT_FOUND")
            .Produces<HistoryAccessApprovalResponse>(StatusCodes.Status200OK)
            .Produces<ErrorResponse>(StatusCodes.Status403Forbidden)
            .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> List(
        Guid? dependentPatientId, ICurrentUserService currentUser, IPatientGuardianshipReader guardians, CoreDbContext db, HttpContext http, CancellationToken ct)
    {
        var (error, patientId) = await ResolvePatientAsync(dependentPatientId, currentUser, guardians, http, ct);
        if (error is not null)
            return error;

        var rows = await (
                from a in db.PatientTenantHistoryApprovals.AsNoTracking()
                where a.PatientId == patientId
                join t in db.Tenants.AsNoTracking() on a.TenantId equals t.Id
                orderby a.GrantedAtUtc descending, a.Id
                select new HistoryAccessApprovalResponse(a.Id, a.TenantId, t.Name, a.Source, a.GrantedAtUtc, a.RevokedAtUtc, a.RevokedAtUtc == null))
            .ToListAsync(ct);
        return Results.Ok(rows);
    }

    private static async Task<IResult> Grant(
        GrantHistoryAccessRequest request, ICurrentUserService currentUser, IPatientGuardianshipReader guardians, IBranchDirectory branches,
        CoreDbContext db, HttpContext http, CancellationToken ct)
    {
        var (error, patientId) = await ResolvePatientAsync(request.DependentPatientId, currentUser, guardians, http, ct);
        if (error is not null)
            return error;

        var tenantId = request.TenantId;
        if (tenantId is null && request.HospitalCenterId is { } centerId)
            tenantId = (await branches.GetBranchAsync(centerId, ct))?.TenantId;
        var tenant = tenantId is { } id
            ? await db.Tenants.AsNoTracking().Where(t => t.Id == id).Select(t => new { t.Id, t.Name }).FirstOrDefaultAsync(ct)
            : null;
        if (tenant is null)
            return Results.NotFound(ErrorResponse.NotFound("The hospital or clinic could not be found.", code: "TENANT_NOT_FOUND", traceId: http.TraceIdentifier));

        var existing = await db.PatientTenantHistoryApprovals.AsNoTracking()
            .FirstOrDefaultAsync(a => a.PatientId == patientId && a.TenantId == tenant.Id && a.RevokedAtUtc == null, ct);
        if (existing is not null)
            return Results.Ok(ToResponse(existing, tenant.Name));

        var now = DateTimeOffset.UtcNow;
        var approval = PatientTenantHistoryApproval.GrantInApp(patientId, tenant.Id, currentUser.UserId!.Value, now);
        db.PatientTenantHistoryApprovals.Add(approval);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId, tenant.Id, ModuleNames.Core, nameof(PatientTenantHistoryApproval), approval.Id.ToString(),
            AuditActionType.GrantTenantHistoryAccess, null,
            JsonSerializer.Serialize(new { PatientId = patientId, TenantId = tenant.Id, ByGuardian = request.DependentPatientId.HasValue }), null));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // A concurrent grant won; the approval exists either way.
            db.ChangeTracker.Clear();
            var winner = await db.PatientTenantHistoryApprovals.AsNoTracking()
                .FirstAsync(a => a.PatientId == patientId && a.TenantId == tenant.Id && a.RevokedAtUtc == null, ct);
            return Results.Ok(ToResponse(winner, tenant.Name));
        }

        return Results.Ok(ToResponse(approval, tenant.Name));
    }

    private static async Task<IResult> Revoke(
        Guid tenantId, Guid? dependentPatientId, ICurrentUserService currentUser, IPatientGuardianshipReader guardians,
        CoreDbContext db, HttpContext http, CancellationToken ct)
    {
        var (error, patientId) = await ResolvePatientAsync(dependentPatientId, currentUser, guardians, http, ct);
        if (error is not null)
            return error;

        var approval = await db.PatientTenantHistoryApprovals
            .FirstOrDefaultAsync(a => a.PatientId == patientId && a.TenantId == tenantId && a.RevokedAtUtc == null, ct);
        if (approval is null)
            return Results.NotFound(ErrorResponse.NotFound("No active approval exists for this hospital or clinic.", code: "HISTORY_ACCESS_NOT_FOUND", traceId: http.TraceIdentifier));

        approval.Revoke(currentUser.UserId!.Value, DateTimeOffset.UtcNow);
        db.AuditLogs.Add(AuditLog.Create(
            currentUser.UserId, tenantId, ModuleNames.Core, nameof(PatientTenantHistoryApproval), approval.Id.ToString(),
            AuditActionType.RevokeTenantHistoryAccess, null,
            JsonSerializer.Serialize(new { PatientId = patientId, TenantId = tenantId, approval.Source, ByGuardian = dependentPatientId.HasValue }), null));
        await db.SaveChangesAsync(ct);

        var tenantName = await db.Tenants.AsNoTracking().Where(t => t.Id == tenantId).Select(t => t.Name).FirstOrDefaultAsync(ct) ?? string.Empty;
        return Results.Ok(ToResponse(approval, tenantName));
    }

    // The signed-in patient, or a dependent the caller has an open family link to.
    private static async Task<(IResult? Error, Guid PatientId)> ResolvePatientAsync(
        Guid? dependentPatientId, ICurrentUserService currentUser, IPatientGuardianshipReader guardians, HttpContext http, CancellationToken ct)
    {
        if (currentUser.PatientId is not { } self || currentUser.UserId is null)
            return (Results.BadRequest(ErrorResponse.BadRequest("Unable to determine patient identity.", code: "INVALID_PATIENT_IDENTITY", traceId: http.TraceIdentifier)), Guid.Empty);
        if (dependentPatientId is not { } dependent || dependent == self)
            return (null, self);
        if (!await guardians.IsGuardianOfAsync(self, dependent, ct))
        {
            return (Results.Json(ErrorResponse.Forbidden("You have no open family link to this patient.", code: "DEPENDENT_NOT_LINKED", traceId: http.TraceIdentifier),
                statusCode: StatusCodes.Status403Forbidden), Guid.Empty);
        }

        return (null, dependent);
    }

    private static HistoryAccessApprovalResponse ToResponse(PatientTenantHistoryApproval a, string tenantName)
        => new(a.Id, a.TenantId, tenantName, a.Source, a.GrantedAtUtc, a.RevokedAtUtc, a.RevokedAtUtc == null);

    public sealed record GrantHistoryAccessRequest(Guid? TenantId = null, Guid? HospitalCenterId = null, Guid? DependentPatientId = null);

    public sealed record HistoryAccessApprovalResponse(
        Guid Id, Guid TenantId, string TenantName, string Source, DateTimeOffset GrantedAtUtc, DateTimeOffset? RevokedAtUtc, bool IsActive);
}
