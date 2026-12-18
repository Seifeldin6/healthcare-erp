using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.HospitalBookings.Entities;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.HospitalBookings.Services;

// Single tenant guard for hospital data: a staff caller may only touch centers whose TenantId equals the caller's TenantId.
// A staff caller without a TenantId owns nothing and is denied, never treated as unscoped.
public sealed class HospitalAccessGuard
{
    private readonly ICurrentUserService _currentUser;
    private readonly HospitalBookingsDbContext _db;

    public HospitalAccessGuard(ICurrentUserService currentUser, HospitalBookingsDbContext db)
    {
        _currentUser = currentUser;
        _db = db;
    }

    public bool IsSuperAdmin => HasRole(Roles.SuperAdmin);

    public bool IsPatient => HasRole(Roles.Patient);

    public bool IsDoctor => HasRole(Roles.Doctor);

    public bool IsClinicalRole => HasRole(Roles.Doctor) || HasRole(Roles.Nurse);

    public bool IsTenantStaff =>
        HasRole(Roles.TenantAdmin) || HasRole(Roles.Reception) || HasRole(Roles.Doctor) || HasRole(Roles.Nurse);

    public Guid? StaffTenantId =>
        IsTenantStaff && _currentUser.TenantId is { } tenantId && tenantId != Guid.Empty ? tenantId : null;

    public bool HasStaffReadScope => IsSuperAdmin || StaffTenantId.HasValue;

    public IQueryable<Guid> CallerCenterIds()
    {
        var tenantId = StaffTenantId;
        return _db.HospitalCenters
            .AsNoTracking()
            .Where(h => tenantId != null && h.TenantId == tenantId && !h.IsDeleted)
            .Select(h => h.Id);
    }

    public IQueryable<HospitalBooking> ScopeBookingsForRead(IQueryable<HospitalBooking> query)
    {
        if (IsSuperAdmin)
            return query;

        var centerIds = CallerCenterIds();
        return query.Where(b => centerIds.Contains(b.HospitalCenterId));
    }

    public bool OwnsCenter(HospitalCenter center)
        => StaffTenantId is { } tenantId && center.TenantId == tenantId;

    public Task<bool> OwnsCenterAsync(Guid hospitalCenterId, CancellationToken ct)
    {
        var tenantId = StaffTenantId;
        if (tenantId is null)
            return Task.FromResult(false);

        return _db.HospitalCenters
            .AsNoTracking()
            .AnyAsync(h => h.Id == hospitalCenterId && h.TenantId == tenantId && !h.IsDeleted, ct);
    }

    public async Task<bool> CanReadCenterAsync(Guid hospitalCenterId, CancellationToken ct)
        => IsSuperAdmin || await OwnsCenterAsync(hospitalCenterId, ct);

    public static IResult Forbidden(HttpContext httpContext, string? message = null)
        => Results.Json(
            ErrorResponse.Forbidden(message ?? "You do not have permission to perform this action.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier),
            statusCode: StatusCodes.Status403Forbidden);

    public static IResult NotFound(HttpContext httpContext, string message, string code)
        => Results.NotFound(ErrorResponse.NotFound(message, code: code, traceId: httpContext.TraceIdentifier));

    private bool HasRole(string role) => string.Equals(_currentUser.Role, role, StringComparison.OrdinalIgnoreCase);
}
