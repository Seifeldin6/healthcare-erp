using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Http;

namespace Erp.Modules.Inpatient.Services;

// Single tenant guard of the Inpatient module: every row carries its TenantId and a staff caller reaches only rows of
// the own tenant. A staff caller without a tenant reaches nothing and is denied; another tenant's row answers 404 so its
// existence is not revealed. SuperAdmin has no inpatient route at all.
public sealed class InpatientAccessGuard
{
    private readonly ICurrentUserService _currentUser;

    public InpatientAccessGuard(ICurrentUserService currentUser)
    {
        _currentUser = currentUser;
    }

    public Guid? UserId => _currentUser.UserId;

    public Guid? DeviceId => _currentUser.DeviceId;

    public string Role => _currentUser.Role ?? SystemActor.UnknownRole;

    public bool IsTenantAdmin => HasRole(Roles.TenantAdmin);
    public bool IsReception => HasRole(Roles.Reception);
    public bool IsDoctor => HasRole(Roles.Doctor);
    public bool IsNurse => HasRole(Roles.Nurse);
    public bool IsDesk => IsTenantAdmin || IsReception;
    public bool IsClinician => IsDoctor || IsNurse;

    public Guid? PatientId => HasRole(Roles.Patient) ? _currentUser.PatientId : null;

    public Guid? StaffTenantId =>
        (IsTenantAdmin || IsReception || IsDoctor || IsNurse) &&
        _currentUser.TenantId is { } tenantId && tenantId != Guid.Empty
            ? tenantId
            : null;

    public bool Owns(Guid tenantId) => StaffTenantId is { } own && own == tenantId;

    public static IResult NoTenant(HttpContext httpContext)
        => Forbidden(httpContext, "Tenant context is missing for this account.");

    public static IResult Forbidden(HttpContext httpContext, string message)
        => Results.Json(
            ErrorResponse.Forbidden(message, code: "FORBIDDEN", traceId: httpContext.TraceIdentifier),
            statusCode: StatusCodes.Status403Forbidden);

    public static IResult NotFound(HttpContext httpContext, string message, string code)
        => Results.NotFound(ErrorResponse.NotFound(message, code: code, traceId: httpContext.TraceIdentifier));

    public static IResult Conflict(HttpContext httpContext, string message, string code)
        => Results.Conflict(ErrorResponse.Conflict(message, code: code, traceId: httpContext.TraceIdentifier));

    public static IResult BadRequest(HttpContext httpContext, string message, string code)
        => Results.BadRequest(ErrorResponse.BadRequest(message, code: code, traceId: httpContext.TraceIdentifier));

    private bool HasRole(string role) => string.Equals(_currentUser.Role, role, StringComparison.OrdinalIgnoreCase);
}
