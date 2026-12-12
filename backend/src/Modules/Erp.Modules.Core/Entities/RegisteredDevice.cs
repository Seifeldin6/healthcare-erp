using System.Security.Cryptography;
using System.Text;
using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Entities;
using Erp.SharedKernel.Exceptions;

namespace Erp.Modules.Core.Entities;

// A staff workstation or tablet, or a waiting-room queue display, the TenantAdmin registered to a branch. The device key is
// a secret: only its SHA-256 hash is stored, and the raw key is returned once, at registration or rotation.
public class RegisteredDevice : BaseEntity
{
    public const string KeyPrefixMarker = "erpdev_";
    public const int DisplayPrefixLength = 12;

    public Guid TenantId { get; private set; }
    public Guid BranchId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string DeviceKeyHash { get; private set; } = string.Empty;
    public string KeyPrefix { get; private set; } = string.Empty;
    public DeviceStatus Status { get; private set; } = DeviceStatus.Active;
    public DeviceKind Kind { get; private set; } = DeviceKind.Workstation;
    public Guid RegisteredByUserId { get; private set; }
    public DateTimeOffset? LastSeenAtUtc { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }
    public Guid? RevokedByUserId { get; private set; }
    public string? RevokeReason { get; private set; }

    private RegisteredDevice() { }

    public static (RegisteredDevice Device, string RawKey) Register(
        Guid tenantId, Guid branchId, string name, Guid registeredByUserId, DeviceKind kind = DeviceKind.Workstation)
    {
        var device = new RegisteredDevice
        {
            TenantId = tenantId,
            BranchId = branchId,
            Name = name.Trim(),
            Kind = kind,
            RegisteredByUserId = registeredByUserId
        };
        return (device, device.RotateKey());
    }

    public static string HashKey(string rawKey) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawKey)));

    // Returns the new raw key; the previous key stops working at once.
    public string RotateKey()
    {
        EnsureActive();
        var rawKey = KeyPrefixMarker + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        DeviceKeyHash = HashKey(rawKey);
        KeyPrefix = rawKey[..DisplayPrefixLength];
        UpdatedAt = DateTimeOffset.UtcNow;
        return rawKey;
    }

    public void Rename(string name)
    {
        EnsureActive();
        Name = name.Trim();
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void MoveTo(Guid branchId)
    {
        EnsureActive();
        BranchId = branchId;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Revoke(Guid byUserId, string reason)
    {
        EnsureActive();
        Status = DeviceStatus.Revoked;
        RevokedAtUtc = DateTimeOffset.UtcNow;
        RevokedByUserId = byUserId;
        RevokeReason = reason.Trim();
        UpdatedAt = RevokedAtUtc.Value;
    }

    private void EnsureActive()
    {
        if (Status != DeviceStatus.Active)
            throw new DomainException("DEVICE_REVOKED", "The device is revoked and can no longer be changed.", 403);
    }
}
