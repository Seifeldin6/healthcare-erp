namespace Erp.SharedKernel.Interfaces;

public sealed record ProvisionUserRequest(
    Guid? TenantId,
    string Email,
    string PhoneNumber,
    string Password,
    string FullName,
    string Role);

public sealed record ProvisionUserResult(
    bool Success,
    Guid? UserId,
    string? ErrorCode,
    string? ErrorMessage);

public interface IUserProvisioningService
{
    Task<ProvisionUserResult> ProvisionUserAsync(ProvisionUserRequest request, CancellationToken ct = default);
    Task CompensateDeleteUserAsync(Guid userId, CancellationToken ct = default);
}
