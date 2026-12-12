namespace Erp.SharedKernel.Interfaces;

// A waiting-room screen registered by the TenantAdmin as a QueueDisplay device (Core). Its key is sent in the
// X-Display-Key header and is accepted only by the queue display feed of its own branch: it is not a bearer token, so every
// other endpoint and hub answers 401 to it.
public sealed record QueueDisplayCredential(Guid DeviceId, Guid TenantId, Guid BranchId);

public interface IQueueDisplayDeviceAuthenticator
{
    public const string HeaderName = "X-Display-Key";

    // Null for an unknown key, a revoked device, a workstation key, or a device of a deactivated tenant.
    Task<QueueDisplayCredential?> AuthenticateAsync(string? rawKey, CancellationToken ct = default);
}
