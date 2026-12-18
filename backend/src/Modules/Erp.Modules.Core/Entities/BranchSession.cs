using Erp.Modules.Core.Enums;
using Erp.SharedKernel.Entities;

namespace Erp.Modules.Core.Entities;

// One sign-in of a user, carried in the access token as the sid claim. There is one open session per refresh token
// family: logout ends it, refresh keeps it, and a branch switch ends it and opens a new one. Roles without branches
// (patients, consultants, SuperAdmin) have sessions without a branch.
public class BranchSession : BaseEntity
{
    public Guid UserId { get; private set; }
    public Guid? TenantId { get; private set; }
    public Guid? BranchId { get; private set; }
    public Guid? DeviceId { get; private set; }
    public BranchSource BranchSource { get; private set; }
    public Guid RefreshTokenFamilyId { get; private set; }
    public DateTimeOffset SignedInAtUtc { get; private set; }
    public DateTimeOffset LastSeenAtUtc { get; private set; }
    public DateTimeOffset? SignedOutAtUtc { get; private set; }
    public SessionEndReason? EndReason { get; private set; }

    private BranchSession() { }

    public bool IsOpen => SignedOutAtUtc is null;

    public static BranchSession Start(
        Guid userId,
        Guid? tenantId,
        Guid refreshTokenFamilyId,
        Guid? branchId,
        Guid? deviceId,
        BranchSource source,
        DateTimeOffset utcNow)
        => new()
        {
            UserId = userId,
            TenantId = tenantId,
            RefreshTokenFamilyId = refreshTokenFamilyId,
            BranchId = branchId,
            DeviceId = deviceId,
            BranchSource = source,
            SignedInAtUtc = utcNow,
            LastSeenAtUtc = utcNow
        };

    public void End(SessionEndReason reason, DateTimeOffset utcNow)
    {
        if (!IsOpen)
            return;

        SignedOutAtUtc = utcNow;
        EndReason = reason;
        UpdatedAt = utcNow;
    }

    public void Touch(DateTimeOffset utcNow)
    {
        if (!IsOpen)
            return;

        LastSeenAtUtc = utcNow;
        UpdatedAt = utcNow;
    }
}
