namespace Erp.SharedKernel.Interfaces;

public interface ICurrentUserService
{
    Guid? UserId { get; }
    Guid? TenantId { get; }
    Guid? PatientId { get; }
    string? Role { get; }
    bool IsAuthenticated { get; }

    // Branch of the sign-in session (null until a staff member selects one, and for roles without branches).
    Guid? BranchId { get; }

    Guid? SessionId { get; }

    // Registered device the session was started from; null on unregistered devices.
    Guid? DeviceId { get; }
}
