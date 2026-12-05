using Erp.Modules.HospitalBookings.Enums;
using Erp.SharedKernel.Entities;

namespace Erp.Modules.HospitalBookings.Entities;

public class HospitalCenter : BaseEntity
{
    public Guid? TenantId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public HospitalCenterType CenterType { get; private set; } = HospitalCenterType.Hospital;
    public string? Address { get; private set; }
    public string? Phone { get; private set; }
    public bool AllowReceptionRescheduleOrSwap { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTimeOffset CreatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    private HospitalCenter() { }

    public static HospitalCenter Create(
        Guid? tenantId,
        string name,
        HospitalCenterType centerType,
        string? address,
        string? phone,
        bool allowReceptionRescheduleOrSwap = false)
    {
        return new HospitalCenter
        {
            TenantId = tenantId,
            Name = name,
            CenterType = centerType,
            Address = address,
            Phone = phone,
            AllowReceptionRescheduleOrSwap = allowReceptionRescheduleOrSwap
        };
    }

    public static HospitalCenter Create(
        Guid id,
        Guid? tenantId,
        string name,
        HospitalCenterType centerType,
        string? address,
        string? phone,
        bool allowReceptionRescheduleOrSwap = false)
    {
        var center = Create(tenantId, name, centerType, address, phone, allowReceptionRescheduleOrSwap);
        center.Id = id;
        return center;
    }

    public void SetReceptionPermission(bool allowed) => AllowReceptionRescheduleOrSwap = allowed;

    public void SetActive(bool isActive) => IsActive = isActive;
}
