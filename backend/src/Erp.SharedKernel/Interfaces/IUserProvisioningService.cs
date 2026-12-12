namespace Erp.SharedKernel.Interfaces;

// ConsultantCommissionPercent, when set, is stored as the account's first commission rate in the same transaction as the
// user (consultant provisioning requires one); SetByUserId and Reason are recorded with it.
public sealed record ProvisionUserRequest(
    Guid? TenantId,
    string Email,
    string PhoneNumber,
    string Password,
    string FullName,
    string Role,
    decimal? ConsultantCommissionPercent = null,
    Guid? SetByUserId = null,
    string? Reason = null);

public enum ProvisionUserFailure
{
    None,
    InvalidRequest,
    TenantNotFound,
    EmailAlreadyExists,
    PhoneAlreadyExists
}

// Callers branch on Failure; ErrorCode and ErrorMessage are the matching ErrorResponse code and text.
public sealed record ProvisionUserResult(
    bool Success,
    Guid? UserId,
    ProvisionUserFailure Failure,
    string? ErrorCode,
    string? ErrorMessage);

public interface IUserProvisioningService
{
    Task<ProvisionUserResult> ProvisionUserAsync(ProvisionUserRequest request, CancellationToken ct = default);
    Task CompensateDeleteUserAsync(Guid userId, CancellationToken ct = default);
}
