using Erp.SharedKernel.Entities;

namespace Erp.Modules.Inpatient.Entities;

// Reference data of the TenantAdmin. The stay price of a room type is the price list item of service type InpatientStay
// whose code is the room type code (Accounting foundation).
public class RoomType : BaseEntity
{
    public Guid TenantId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public decimal? ElectiveDepositAmount { get; private set; }
    public bool IsActive { get; private set; } = true;

    private RoomType() { }

    public static RoomType Create(Guid? id, Guid tenantId, string code, string name, decimal? electiveDepositAmount, string actor)
        => new()
        {
            Id = id ?? Guid.NewGuid(),
            TenantId = tenantId,
            Code = NormalizeCode(code),
            Name = name.Trim(),
            ElectiveDepositAmount = electiveDepositAmount,
            CreatedBy = actor,
            UpdatedBy = actor
        };

    public void Update(string name, decimal? electiveDepositAmount, bool isActive, string actor)
    {
        Name = name.Trim();
        ElectiveDepositAmount = electiveDepositAmount;
        IsActive = isActive;
        UpdatedBy = actor;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public static string NormalizeCode(string code) => code.Trim().ToUpperInvariant();
}

public class Ward : BaseEntity
{
    public Guid TenantId { get; private set; }
    public Guid BranchId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public WardType WardType { get; private set; }
    public GenderPolicy GenderPolicy { get; private set; }
    public bool IsActive { get; private set; } = true;

    private Ward() { }

    public static Ward Create(Guid? id, Guid tenantId, Guid branchId, string code, string name, WardType wardType, GenderPolicy genderPolicy, string actor)
        => new()
        {
            Id = id ?? Guid.NewGuid(),
            TenantId = tenantId,
            BranchId = branchId,
            Code = RoomType.NormalizeCode(code),
            Name = name.Trim(),
            WardType = wardType,
            GenderPolicy = genderPolicy,
            CreatedBy = actor,
            UpdatedBy = actor
        };

    public void Update(string name, WardType wardType, GenderPolicy genderPolicy, bool isActive, string actor)
    {
        Name = name.Trim();
        WardType = wardType;
        GenderPolicy = genderPolicy;
        IsActive = isActive;
        UpdatedBy = actor;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    // Gender is the patient's profile value ("Male" or "Female").
    public bool Admits(string patientGender)
        => GenderPolicy == GenderPolicy.Mixed || string.Equals(GenderPolicy.ToString(), patientGender, StringComparison.OrdinalIgnoreCase);
}

public class Room : BaseEntity
{
    public Guid TenantId { get; private set; }
    public Guid WardId { get; private set; }
    public Guid RoomTypeId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;

    private Room() { }

    public static Room Create(Guid? id, Guid tenantId, Guid wardId, Guid roomTypeId, string code, string actor)
        => new()
        {
            Id = id ?? Guid.NewGuid(),
            TenantId = tenantId,
            WardId = wardId,
            RoomTypeId = roomTypeId,
            Code = RoomType.NormalizeCode(code),
            CreatedBy = actor,
            UpdatedBy = actor
        };

    public void Update(Guid roomTypeId, bool isActive, string actor)
    {
        RoomTypeId = roomTypeId;
        IsActive = isActive;
        UpdatedBy = actor;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}

// One row per tenant, created on first write; without a row the defaults apply (census at local midnight, at least one
// charged day, no required deposit).
public class InpatientSettings
{
    public Guid TenantId { get; private set; }
    public TimeOnly CensusLocalTime { get; private set; } = TimeOnly.MinValue;
    public int MinimumChargedDays { get; private set; } = 1;
    public bool RequireElectiveDeposit { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }

    private InpatientSettings() { }

    public static InpatientSettings Defaults(Guid tenantId)
        => new() { TenantId = tenantId, UpdatedAtUtc = DateTimeOffset.UtcNow };

    public void Update(TimeOnly censusLocalTime, int minimumChargedDays, bool requireElectiveDeposit, Guid byUserId, DateTimeOffset now)
    {
        CensusLocalTime = censusLocalTime;
        MinimumChargedDays = minimumChargedDays;
        RequireElectiveDeposit = requireElectiveDeposit;
        UpdatedByUserId = byUserId;
        UpdatedAtUtc = now;
    }
}
