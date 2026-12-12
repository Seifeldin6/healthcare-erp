using System.Text.Json;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Responses;
using Microsoft.AspNetCore.Http;

namespace Erp.Modules.HospitalBookings.Services;

// The patient a patient-app request acts for: the caller's own patient record, or a dependent (a child) the caller is the
// desk-verified guardian of (Core family links). Every action and read a guardian performs for a dependent is audited.
public sealed class PatientActor
{
    public const string NotLinkedCode = "DEPENDENT_NOT_LINKED";

    private readonly ICurrentUserService _currentUser;
    private readonly IPatientGuardianshipReader _guardianships;
    private readonly IAuditLogService _audit;

    public PatientActor(ICurrentUserService currentUser, IPatientGuardianshipReader guardianships, IAuditLogService audit)
    {
        _currentUser = currentUser;
        _guardianships = guardianships;
        _audit = audit;
    }

    // Null when the caller is not a patient, or names a dependent they are not the guardian of. The answer is the same
    // whether or not the dependent id exists, so a stranger cannot probe patient ids.
    public async Task<Guid?> ResolveAsync(Guid? dependentPatientId, CancellationToken ct)
    {
        if (_currentUser.PatientId is not { } own)
            return null;
        if (dependentPatientId is not { } dependent || dependent == own)
            return own;
        return await _guardianships.IsGuardianOfAsync(own, dependent, ct) ? dependent : null;
    }

    public async Task<bool> CanActForAsync(Guid patientId, CancellationToken ct)
        => _currentUser.PatientId is { } own &&
           (own == patientId || await _guardianships.IsGuardianOfAsync(own, patientId, ct));

    public Task AuditIfDependentAsync(Guid patientId, Guid? tenantId, string action, string entityName, string entityId, object? details, CancellationToken ct)
    {
        if (_currentUser.PatientId is not { } own || own == patientId)
            return Task.CompletedTask;

        return _audit.LogAsync(
            _currentUser.UserId,
            tenantId,
            ModuleNames.HospitalBookings,
            entityName,
            entityId,
            action,
            null,
            JsonSerializer.Serialize(new { GuardianPatientId = own, DependentPatientId = patientId, Details = details }),
            null,
            ct);
    }

    public static IResult NotLinked(HttpContext httpContext)
        => Results.Json(
            ErrorResponse.Forbidden("You can act only for yourself or a dependent linked to your account at a front desk.", code: NotLinkedCode, traceId: httpContext.TraceIdentifier),
            statusCode: StatusCodes.Status403Forbidden);
}

public static class DependentAuditActions
{
    public const string ActForDependent = "ActForDependent";
    public const string ReadDependentRecord = "ReadDependentRecord";
}
