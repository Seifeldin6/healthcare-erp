using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Http;

namespace Erp.Modules.Accounting.Services;

// Single tenant guard of the Accounting module: every row carries its TenantId, and a staff caller reaches only rows of
// the own tenant. A staff caller without a tenant reaches nothing and is denied; another tenant's row answers 404.
public sealed class AccountingAccessGuard
{
    private readonly ICurrentUserService _currentUser;

    public AccountingAccessGuard(ICurrentUserService currentUser)
    {
        _currentUser = currentUser;
    }

    public Guid? UserId => _currentUser.UserId;

    public bool IsPatient => HasRole(Roles.Patient);

    public Guid? PatientId => IsPatient ? _currentUser.PatientId : null;

    public bool IsDesk => HasRole(Roles.TenantAdmin) || HasRole(Roles.Reception);

    public Guid? StaffTenantId =>
        (HasRole(Roles.TenantAdmin) || HasRole(Roles.Reception) || HasRole(Roles.Doctor) || HasRole(Roles.Nurse)) &&
        _currentUser.TenantId is { } tenantId && tenantId != Guid.Empty
            ? tenantId
            : null;

    public static IResult NoTenant(HttpContext httpContext)
        => Results.Json(
            ErrorResponse.Forbidden("Tenant context is missing for this account.", code: "FORBIDDEN", traceId: httpContext.TraceIdentifier),
            statusCode: StatusCodes.Status403Forbidden);

    public static IResult NotFound(HttpContext httpContext, string message, string code)
        => Results.NotFound(ErrorResponse.NotFound(message, code: code, traceId: httpContext.TraceIdentifier));

    private bool HasRole(string role) => string.Equals(_currentUser.Role, role, StringComparison.OrdinalIgnoreCase);
}
